using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Persistent host coordinator. A safe-area transfer locks the whole roster,
// saves the exact inventories, then loads the other scene. It never uses the
// expedition ticket, floor, encounter or dungeon completion pipeline.
public sealed class SafeLocationTravel : MonoBehaviour
{
    private sealed class Participant
    {
        public ulong clientId;
        public PlayerCharacter character;
        public bool requested;
        public bool saved;
        public ulong revision;
        public int capacity;
        public FixedString128Bytes hash;
    }

    private static SafeLocationTravel active;
    private static ulong nextToken;
    public static bool IsLoading => active != null;

    private NetworkManager manager;
    private PortalReadySystem sourceReady;
    private readonly List<Participant> party = new List<Participant>();
    private readonly List<ulong> ids = new List<ulong>();
    private string source;
    private string destination;
    private ulong token;
    private float deadline;
    private bool loading;
    private bool arrived;
    private bool closing;
    private string saveFailure;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        active = null;
        nextToken = 0;
    }

    internal static bool TryStart(PortalReadySystem ready, string from, string to, out string reason)
    {
        reason = "Safe travel is unavailable.";
        NetworkManager nm = NetworkManager.Singleton;
        if (active != null || nm == null || !nm.IsHost || !nm.IsListening ||
            nm.ShutdownInProgress || nm.SceneManager == null ||
            DungeonPortal.EntryInProgress || HubReturnPortal.ReturnInProgress ||
            ExpeditionTravel.IsLoading ||
            (SessionManager.Instance != null && SessionManager.Instance.IsLeaving) ||
            ready == null || !ready.IsServer || !ready.IsSpawned ||
            SceneManager.GetActiveScene().name != from ||
            !ExpeditionScenes.TryGetSafeDestination(from, out string expected) || expected != to)
            return false;

        if (!ExpeditionScenes.IsInBuild(to))
        {
            reason = "Add " + to + " to Build Profiles exactly once.";
            return false;
        }

        if (!ready.AreAllPlayersStillReady() || nm.ConnectedClientsList.Count == 0)
        {
            reason = "All players must be ready at the same city portal.";
            return false;
        }

        var roster = new List<Participant>();
        var participantIds = new List<ulong>();
        foreach (var client in nm.ConnectedClientsList)
        {
            PlayerCharacter character = client.PlayerObject != null
                ? client.PlayerObject.GetComponent<PlayerCharacter>() : null;
            if (character == null || !character.CanChangeQuestsServer ||
                character.GetServerCharacter() == null || character.GetServerCharacter().isInDungeon)
            {
                reason = "A player is not available in a safe area.";
                return false;
            }
            roster.Add(new Participant { clientId = client.ClientId, character = character });
            participantIds.Add(client.ClientId);
        }

        if (!InventoryTransitionManager.LockParty(participantIds))
        {
            reason = "Could not lock every inventory.";
            return false;
        }

        GameObject obj = null;
        SafeLocationTravel monitor = null;
        try
        {
            obj = new GameObject("SafeLocationTravelMonitor");
            DontDestroyOnLoad(obj);
            monitor = obj.AddComponent<SafeLocationTravel>();
            monitor.manager = nm;
            monitor.sourceReady = ready;
            monitor.source = from;
            monitor.destination = to;
            monitor.party.AddRange(roster);
            monitor.ids.AddRange(participantIds);
            monitor.deadline = Time.realtimeSinceStartup + 40f;
            unchecked { nextToken++; }
            if (nextToken == 0) nextToken = 1;
            monitor.token = nextToken;
            active = monitor;
            nm.SceneManager.OnLoadEventCompleted += monitor.OnLoadCompleted;
            nm.OnServerStopped += monitor.OnServerStopped;
            Debug.Log("[CityTravel] Preparing exact saves: " + from + " -> " + to);
            reason = null;
            return true;
        }
        catch (System.Exception exception)
        {
            if (monitor != null) monitor.Close();
            else if (obj != null) Destroy(obj);
            InventoryTransitionManager.UnlockParty(participantIds);
            reason = "Could not initialize travel: " + exception.Message;
            return false;
        }
    }

    internal static void ReceiveSave(PlayerCharacter character, ulong token, bool saved,
        ulong revision, int capacity, FixedString128Bytes hash)
    {
        SafeLocationTravel travel = active;
        if (travel == null || travel.closing || travel.loading || token != travel.token ||
            character == null || !character.IsServer)
            return;
        foreach (Participant member in travel.party)
        {
            if (member.character != character || member.clientId != character.OwnerClientId ||
                !member.requested || member.saved)
                continue;
            if (!saved || revision != member.revision || capacity != member.capacity ||
                !hash.Equals(member.hash) ||
                !character.MatchesSafeTravelSnapshot(revision, capacity, hash))
            {
                travel.saveFailure = "A player could not confirm their safe save.";
                return;
            }
            member.saved = true;
            return;
        }
    }

    private bool RosterAndLocksValid()
    {
        if (manager == null || manager.ConnectedClientsList.Count != party.Count)
            return false;
        foreach (Participant member in party)
        {
            if (!manager.ConnectedClients.TryGetValue(member.clientId, out var client) ||
                client.PlayerObject == null || !client.PlayerObject.IsSpawned ||
                member.character == null || client.PlayerObject != member.character.NetworkObject ||
                !InventoryTransitionManager.IsPlayerLocked(member.clientId))
                return false;
            PlayerStats stats = client.PlayerObject.GetComponent<PlayerStats>();
            if (stats == null || !stats.IsInitialized.Value || !stats.IsAlive)
                return false;
        }
        return true;
    }

    private void Update()
    {
        if (closing)
            return;
        if (manager == null || !manager.IsListening || manager.ShutdownInProgress)
        {
            Close();
            return;
        }

        if (!RosterAndLocksValid() || Time.realtimeSinceStartup >= deadline)
        {
            Fail("Party, inventory lock or transfer deadline changed.");
            return;
        }

        if (loading)
        {
            if (!arrived || SceneManager.GetActiveScene().name != destination)
                return;
            // Do not release until every participant still has its saved inventory.
            foreach (Participant member in party)
                if (!member.character.MatchesSafeTravelSnapshot(member.revision, member.capacity, member.hash))
                {
                    Fail("Inventory changed during safe scene loading.");
                    return;
                }
            InventoryTransitionManager.UnlockParty(ids);
            Debug.Log("[CityTravel] Arrived: " + destination);
            Close();
            return;
        }

        if (SceneManager.GetActiveScene().name != source || sourceReady == null ||
            !sourceReady.AreAllPlayersStillReady())
        {
            Fail("A player left the portal or the source scene changed.");
            return;
        }
        if (saveFailure != null)
        {
            Fail(saveFailure);
            return;
        }

        bool allSaved = true;
        foreach (Participant member in party)
        {
            if (!member.requested && member.character.TryGetSafeTravelSnapshot(
                    out member.revision, out member.capacity, out member.hash))
            {
                // Set flag BEFORE RPC: a host-owner response can be synchronous.
                member.requested = true;
                member.character.RequestSafeTravelSave(token, source,
                    member.revision, member.capacity, member.hash);
            }
            if (saveFailure != null)
            {
                Fail(saveFailure);
                return;
            }
            if (!member.saved)
                allSaved = false;
        }

        if (!allSaved)
            return;
        foreach (Participant member in party)
            if (!member.character.MatchesSafeTravelSnapshot(member.revision, member.capacity, member.hash))
            {
                Fail("Saved inventory no longer matches.");
                return;
            }

        loading = true;
        deadline = Time.realtimeSinceStartup + 90f;
        try
        {
            SceneEventProgressStatus result = manager.SceneManager.LoadScene(destination, LoadSceneMode.Single);
            if (result != SceneEventProgressStatus.Started)
            {
                loading = false;
                Fail("Scene load rejected: " + result);
            }
            else
                Debug.Log("[CityTravel] Loading " + destination);
        }
        catch (System.Exception exception)
        {
            // Unknown outcome: all participants already completed a safe save.
            Fail("Scene load outcome uncertain: " + exception.Message);
        }
    }

    private void OnLoadCompleted(string scene, LoadSceneMode mode, List<ulong> completed, List<ulong> timedOut)
    {
        if (closing || !loading || scene != destination || mode != LoadSceneMode.Single)
            return;
        foreach (ulong id in ids)
            if (!completed.Contains(id) || timedOut.Contains(id))
            {
                Fail("A participant did not complete scene loading.");
                return;
            }
        arrived = true;
    }

    private void OnServerStopped(bool wasHost) => Close();

    private void Fail(string reason)
    {
        if (closing)
            return;
        Debug.LogWarning("[CityTravel] " + reason);
        if (!loading)
        {
            // A rejected or cancelled preflight never started scene loading.
            foreach (Participant member in party)
                if (member.requested && member.character != null && member.character.IsSpawned)
                    member.character.CancelSafeTravelSave(token);
            InventoryTransitionManager.UnlockParty(ids);
            if (sourceReady != null && sourceReady.IsSpawned)
            {
                sourceReady.ResetReadyState();
                sourceReady.SetQuestBlockReason(reason);
            }
            Close();
            return;
        }
        NetworkManager nm = manager;
        Close();
        // Keep inventories locked if the scene outcome is uncertain.
        // The preflight save preserves the safe source state.
        if (nm != null && nm.IsListening && !nm.ShutdownInProgress)
            nm.Shutdown();
    }

    private void Close()
    {
        if (closing)
            return;
        closing = true;
        if (manager != null)
        {
            if (manager.SceneManager != null)
                manager.SceneManager.OnLoadEventCompleted -= OnLoadCompleted;
            manager.OnServerStopped -= OnServerStopped;
        }
        if (active == this)
            active = null;
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (!closing) Fail("Safe travel monitor was destroyed.");
    }
}
