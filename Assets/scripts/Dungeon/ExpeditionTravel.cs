using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Persistent server-side monitor for dungeon-to-dungeon scene transitions.
// The HUB return deliberately uses the existing confirmed-save protocol.
public sealed class ExpeditionTravel : MonoBehaviour
{
    private static ExpeditionTravel active;
    public static bool IsLoading => active != null;
    private NetworkManager manager;
    private string destination;
    private ExpeditionSessionState expected;
    private HashSet<ulong> participants;
    private bool sceneLoaded;
    private bool closing;
    private float deadline;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => active = null;

    // Returns false only when a load was definitely not started.
    // Unknown outcome shuts the session down without unlocking dungeon inventory.
    internal static bool TryStart(string scene, ExpeditionSessionState state,
        IEnumerable<ulong> party, out string reason)
    {
        reason = "Invalid expedition transition.";
        var nm = NetworkManager.Singleton;
        if (active != null || nm == null || !nm.IsHost || !nm.IsListening ||
            nm.SceneManager == null || !ExpeditionScenes.IsDungeon(scene) ||
            !ExpeditionScenes.IsDungeon() || !ExpeditionScenes.IsInBuild(scene) ||
            !state.IsValid || party == null)
            return false;

        var ids = new HashSet<ulong>(party);
        if (ids.Count == 0 || !InventoryTransitionManager.IsPartyLocked(ids)) return false;

        var obj = new GameObject("ExpeditionTravelMonitor");
        DontDestroyOnLoad(obj);
        var monitor = obj.AddComponent<ExpeditionTravel>();
        monitor.manager = nm;
        monitor.destination = scene;
        monitor.expected = state;
        monitor.participants = ids;
        monitor.deadline = Time.realtimeSinceStartup + 90f;
        active = monitor;
        nm.SceneManager.OnLoadEventCompleted += monitor.OnLoadCompleted;
        nm.OnServerStopped += monitor.OnServerStopped;

        try
        {
            SceneEventProgressStatus result = nm.SceneManager.LoadScene(scene, LoadSceneMode.Single);
            if (result != SceneEventProgressStatus.Started)
            {
                monitor.Close();
                reason = "Scene load rejected: " + result;
                return false;
            }
        }
        catch (System.Exception exception)
        {
            monitor.Fail("Scene load outcome uncertain: " + exception.Message);
            reason = null;
            return true;
        }

        Debug.Log("[ExpeditionTravel] Loading " + scene + " | " + state);
        reason = null;
        return true;
    }

    private void OnLoadCompleted(string scene, LoadSceneMode mode,
        List<ulong> completed, List<ulong> timedOut)
    {
        if (closing || scene != destination || mode != LoadSceneMode.Single) return;
        foreach (ulong id in participants)
        {
            if (!completed.Contains(id) || timedOut.Contains(id))
            {
                Fail("A participant did not complete scene loading.");
                return;
            }
        }
        sceneLoaded = true;
    }

    private bool SameState(ExpeditionSessionState actual) =>
        actual.IsValid && actual.runId == expected.runId && actual.floorId == expected.floorId &&
        actual.profileId == expected.profileId && actual.tier == expected.tier &&
        actual.mode == expected.mode && actual.depth == expected.depth &&
        actual.startingTier == expected.startingTier && actual.depthStreak == expected.depthStreak &&
        actual.timeOfDay == expected.timeOfDay && actual.weatherIndex == expected.weatherIndex;

    private void Update()
    {
        if (closing) return;
        if (manager == null || !manager.IsListening || manager.ShutdownInProgress)
        {
            Close();
            return;
        }
        if (Time.realtimeSinceStartup >= deadline)
        {
            Fail("Destination generation/loading timed out.");
            return;
        }
        if (manager.ConnectedClientsList.Count != participants.Count)
        {
            Fail("Party changed while loading.");
            return;
        }
        foreach (ulong id in participants)
            if (!manager.ConnectedClients.ContainsKey(id))
            {
                Fail("A participant disconnected while loading.");
                return;
            }
        if (!sceneLoaded || SceneManager.GetActiveScene().name != destination) return;

        EncounterMapGenerator encounter = null;
        if (destination == ExpeditionScenes.Encounter)
        {
            encounter = EncounterMapGenerator.Instance;
            if (encounter == null || !encounter.GenerationComplete || !encounter.PortalsReady) return;
            if (!SameState(encounter.CurrentExpedition))
            {
                Fail("Encounter session mismatch.");
                return;
            }
        }
        else
        {
            RoomManager rooms = RoomManager.Instance;
            if (rooms == null || !rooms.GenerationComplete || rooms.gameObject.scene.name != destination)
                return;
            if (!SameState(rooms.CurrentExpedition))
            {
                Fail("Dungeon session mismatch.");
                return;
            }
        }

        foreach (ulong id in participants)
        {
            var player = manager.ConnectedClients[id].PlayerObject;
            if (player == null || !player.IsSpawned) return;
            var stats = player.GetComponent<PlayerStats>();
            if (stats == null || !stats.IsInitialized.Value || !stats.IsAlive ||
                !InventoryTransitionManager.IsPlayerLocked(id))
            {
                Fail("Player state/lock was lost during transfer.");
                return;
            }
        }

        // Completion is counted once for the WHOLE party, only after scene
        // loading and encounter generation succeeded. A failed disk write can
        // be retried later with the same stable floor ID.
        if (encounter != null) encounter.ConfirmPartyArrival();

        InventoryTransitionManager.UnlockParty(participants);
        Debug.Log("[ExpeditionTravel] Arrived: " + expected);
        Close();
    }

    private void OnServerStopped(bool wasHost) => Close();

    private void Fail(string reason)
    {
        if (closing) return;
        Debug.LogError("[ExpeditionTravel] " + reason + " Ending session; dungeon save markers stay intact.");
        var nm = manager;
        Close();
        if (nm != null && nm.IsListening && !nm.ShutdownInProgress)
            nm.Shutdown();
    }

    private void Close()
    {
        if (closing) return;
        closing = true;
        if (manager != null)
        {
            if (manager.SceneManager != null)
                manager.SceneManager.OnLoadEventCompleted -= OnLoadCompleted;
            manager.OnServerStopped -= OnServerStopped;
        }
        if (active == this)
        {
            active = null;
            ExpeditionEncounterTransfer.Cancel();
            ExpeditionSession.CancelPending();
            if (QuestManager.Instance != null) QuestManager.Instance.ClearPreparedExpedition();
        }
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        // Handles externally destroyed monitor / shutdown.
        if (!closing) Close();
    }
}
