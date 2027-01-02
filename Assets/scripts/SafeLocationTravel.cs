using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Host-authoritative individual transfers within two simultaneously loaded safe scenes.
// The existing dungeon pipeline still performs team-wide single scene loads.
public sealed class SafeLocationTravel : MonoBehaviour
{
    private sealed class Transfer
    {
        public ulong clientId;
        public ulong token;
        public PlayerCharacter character;
        public CityPortal source;
        public CityPortal destination;
        public Vector3 arrival;
        public float deadline;
        public bool saveRequested, saved, warpSent, warpConfirmed;
        public ulong revision;
        public int capacity;
        public FixedString128Bytes hash;
        public string failure;
    }

    private static readonly Dictionary<ulong, Transfer> transfers = new();
    private static SafeLocationTravel instance;
    private static ulong nextToken;
    private static bool citySceneLoading;
    public static bool IsLoading => citySceneLoading || transfers.Count != 0;
    public static bool IsPlayerTraveling(ulong clientId) => transfers.ContainsKey(clientId);
    internal static void SetCitySceneLoading(bool value) => citySceneLoading = value;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        transfers.Clear();
        instance = null;
        nextToken = 0;
        citySceneLoading = false;
    }

    // Safe location is a synchronized property of the player, not the server's active scene.
    public static Scene SceneForPlayer(PlayerCharacter player)
    {
        Scene active = SceneManager.GetActiveScene();
        if (active.name != ExpeditionScenes.Hub || player == null || !player.IsSpawned)
            return active;
        if (player.SafeAreaLocation.Value == 1)
            return SceneManager.GetSceneByName(ExpeditionScenes.City);
        return active;
    }

    public static Scene GetLocalGameplayScene()
    {
        var player = NetworkManager.Singleton?.LocalClient?.PlayerObject;
        return SceneForPlayer(player != null ? player.GetComponent<PlayerCharacter>() : null);
    }

    public static bool IsWorldSceneLoaded(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return false;
        Scene active = SceneManager.GetActiveScene();
        return scene == active || (active.name == ExpeditionScenes.Hub && scene.name == ExpeditionScenes.City);
    }

    public static bool IsPlayerInScene(NetworkObject player, Scene target)
    {
        if (player == null || !player.IsSpawned) return false;
        var character = player.GetComponent<PlayerCharacter>();
        return character != null && SceneForPlayer(character) == target;
    }

    internal static bool TryStart(CityPortal source, ulong id, out string reason)
    {
        reason = "Travel unavailable.";
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsHost || !nm.IsListening || nm.ShutdownInProgress ||
            citySceneLoading || DungeonPortal.EntryInProgress || HubReturnPortal.ReturnInProgress ||
            ExpeditionTravel.IsLoading || (SessionManager.Instance != null && SessionManager.Instance.IsLeaving) ||
            SceneManager.GetActiveScene().name != ExpeditionScenes.Hub || source == null ||
            transfers.ContainsKey(id) || !CityPortal.BothLocationsReady() || !source.CanClientTravel(id) ||
            !ExpeditionScenes.TryGetSafeDestination(source.Location, out string destinationName) ||
            !nm.ConnectedClients.TryGetValue(id, out var client) || client.PlayerObject == null)
            return false;

        var player = client.PlayerObject;
        var character = player.GetComponent<PlayerCharacter>();
        var destination = CityPortal.FindForScene(destinationName);
        if (character == null || !character.CanChangeQuestsServer ||
            character.GetServerCharacter() == null || character.GetServerCharacter().isInDungeon ||
            !IsPlayerInScene(player, source.gameObject.scene) ||
            destination == null || destination.ArrivalPoint == null)
            return false;

        Vector3 arrival = destination.ArrivalPoint.position;
        if (!Finite(arrival.x) || !Finite(arrival.y) || !Finite(arrival.z) ||
            Vector2.Distance(source.transform.position, arrival) < 1000f)
        {
            reason = "Invalid destination spawn.";
            return false;
        }
        if (!InventoryTransitionManager.LockParty(new[]{ id }))
        {
            reason = "Inventory is busy.";
            return false;
        }
        try
        {
            if (instance == null)
            {
                var obj = new GameObject("IndividualCityTravelMonitor");
                DontDestroyOnLoad(obj);
                instance = obj.AddComponent<SafeLocationTravel>();
            }
            unchecked { nextToken++; }
            if (nextToken == 0) nextToken = 1;
            transfers.Add(id, new Transfer
            {
                clientId = id, token = nextToken, character = character, source = source,
                destination = destination, arrival = arrival, deadline = Time.realtimeSinceStartup + 25f
            });
            reason = null;
            Debug.Log("[CityTravel] Individual preflight " + id + ": " + source.Location + " -> " + destinationName);
            return true;
        }
        catch (System.Exception e)
        {
            InventoryTransitionManager.UnlockPlayer(id);
            reason = "Could not start travel: " + e.Message;
            return false;
        }
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    internal static void ReceiveSave(PlayerCharacter character, ulong token, bool saved,
        ulong revision, int capacity, FixedString128Bytes hash)
    {
        if (character == null || !character.IsServer ||
            !transfers.TryGetValue(character.OwnerClientId, out var t) || t.character != character ||
            t.token != token || !t.saveRequested || t.saved || t.warpSent) return;
        if (!saved || revision != t.revision || capacity != t.capacity || !hash.Equals(t.hash) ||
            !character.MatchesSafeTravelSnapshot(revision, capacity, hash))
        {
            t.failure = "Safe save could not be confirmed.";
            return;
        }
        t.saved = true;
    }

    internal static void ReceiveWarp(PlayerCharacter character, ulong token, bool accepted)
    {
        if (character == null || !character.IsServer ||
            !transfers.TryGetValue(character.OwnerClientId, out var t) || t.character != character ||
            t.token != token || !t.warpSent || t.warpConfirmed) return;
        if (!accepted) t.failure = "Destination unavailable on the owner.";
        else t.warpConfirmed = true;
    }

    private void Update()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening || nm.ShutdownInProgress)
        {
            transfers.Clear();
            instance = null;
            Destroy(gameObject);
            return;
        }
        // Separate, independently locked travelers; concurrent RPCs can modify the collection.
        foreach (var t in new List<Transfer>(transfers.Values))
            if (transfers.ContainsKey(t.clientId)) Tick(nm, t);
        if (transfers.Count == 0)
        {
            instance = null;
            Destroy(gameObject);
        }
    }

    private static void Tick(NetworkManager nm, Transfer t)
    {
        if (!nm.ConnectedClients.TryGetValue(t.clientId, out var client) ||
            client.PlayerObject == null || t.character == null || !t.character.IsSpawned ||
            client.PlayerObject != t.character.NetworkObject)
        {
            transfers.Remove(t.clientId);
            return; // Disconnected player object owns no surviving lock.
        }

        var stats = t.character.GetComponent<PlayerStats>();
        if (t.failure != null || Time.realtimeSinceStartup >= t.deadline ||
            stats == null || !stats.IsInitialized.Value || !stats.IsAlive ||
            !InventoryTransitionManager.IsPlayerLocked(t.clientId) ||
            SceneManager.GetActiveScene().name != ExpeditionScenes.Hub ||
            t.source == null || t.destination == null)
        {
            Fail(nm, t, t.failure ?? "Travel cancelled, expired or changed.");
            return;
        }

        if (t.warpSent)
        {
            // Owner RPC acknowledgement is necessary, but not sufficient. Wait until
            // the owner's NetworkTransform has actually reached the server's arrival.
            float distance = Vector2.Distance(t.character.transform.position, t.arrival);
            if (!t.warpConfirmed || !Finite(distance) || distance > 4f) return;
            if (!t.character.MatchesSafeTravelSnapshot(t.revision, t.capacity, t.hash))
            {
                Fail(nm, t, "Inventory changed during travel.");
                return;
            }
            t.character.SafeAreaLocation.Value = t.destination.IsHub ? (byte)0 : (byte)1;
            transfers.Remove(t.clientId);
            InventoryTransitionManager.UnlockPlayer(t.clientId);
            t.character.FinishIndividualTravel(t.token, true, "");
            Debug.Log("[CityTravel] Arrived: player " + t.clientId + " -> " + t.destination.Location);
            return;
        }

        // The player can cancel by walking away while saving.
        if (!t.source.CanClientTravel(t.clientId) ||
            !IsPlayerInScene(t.character.NetworkObject, t.source.gameObject.scene))
        {
            Fail(nm, t, "You left the portal.");
            return;
        }

        if (!t.saveRequested && t.character.TryGetSafeTravelSnapshot(out t.revision, out t.capacity, out t.hash))
        {
            t.saveRequested = true;
            t.character.RequestSafeTravelSave(t.token, t.source.Location, t.revision, t.capacity, t.hash);
        }
        if (!t.saved) return;
        if (!t.character.MatchesSafeTravelSnapshot(t.revision, t.capacity, t.hash))
        {
            Fail(nm, t, "Saved inventory no longer matches.");
            return;
        }

        t.warpSent = true;
        t.deadline = Time.realtimeSinceStartup + 15f;
        t.character.RequestIndividualWarp(t.token, t.source.Location, t.destination.Location, t.arrival);
    }

    private static void Fail(NetworkManager nm, Transfer t, string reason)
    {
        transfers.Remove(t.clientId);
        Debug.LogWarning("[CityTravel] Player " + t.clientId + ": " + reason);
        if (!t.warpSent)
        {
            if (t.character != null && t.character.IsSpawned)
                t.character.CancelSafeTravelSave(t.token);
            InventoryTransitionManager.UnlockPlayer(t.clientId);
            if (t.character != null && t.character.IsSpawned)
                t.character.FinishIndividualTravel(t.token, false, reason);
            return;
        }

        // Unknown post-warp outcome: exact source save already exists. Never unlock
        // or guess a location. Disconnect only that client; host failure ends session.
        if (nm == null || !nm.IsListening || nm.ShutdownInProgress) return;
        if (t.clientId == Unity.Netcode.NetworkManager.ServerClientId) nm.Shutdown();
        else nm.DisconnectClient(t.clientId);
    }

    private void OnDestroy()
    {
        if (instance != this) return;
        instance = null;
        var nm = NetworkManager.Singleton;
        if (nm != null && nm.IsServer && nm.IsListening && !nm.ShutdownInProgress)
            foreach (var t in new List<Transfer>(transfers.Values))
                Fail(nm, t, "Travel monitor ended.");
        transfers.Clear();
    }
}
