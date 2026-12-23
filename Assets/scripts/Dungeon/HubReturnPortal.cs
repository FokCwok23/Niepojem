using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;
using Unity.Collections;

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(PortalReadySystem))]
public class HubReturnPortal : NetworkBehaviour
{
    [Header("Scene Settings")]
    [SerializeField] private string hubScene = "MapaHUB";

    [Header("Synchronization Settings")]
    [SerializeField, Min(1f)]
    private float synchronizationTimeout = 30f;

    public static bool ReturnInProgress { get; private set; }

    private PortalReadySystem readySystem;

    private enum ReturnPhase
    {
        Idle,
        Synchronizing,
        Loading
    }

    private struct InventorySnapshot
    {
        public ulong revision;
        public int capacity;
        public FixedString128Bytes hash;
    }

    private ReturnPhase phase = ReturnPhase.Idle;

    private readonly HashSet<ulong> participants = new();

    private readonly List<PlayerCharacter> party = new();

    private readonly Dictionary<ulong, InventorySnapshot>
        snapshots = new();

    private float deadline;
    private bool ownsTransition;
    private bool inventoriesLocked;

    private void Awake()
    {
        readySystem = GetComponent<PortalReadySystem>();
    }

    public override void OnNetworkSpawn()
    {
        phase = ReturnPhase.Idle;

        ownsTransition = false;
        inventoriesLocked = false;

        if (IsServer)
        {
            readySystem.AllPlayersReady += BeginHubReturn;
        }
    }

    public override void OnNetworkDespawn()
    {
        if (readySystem != null)
        {
            readySystem.AllPlayersReady -= BeginHubReturn;
        }

        if (IsServer && ownsTransition)
        {
            if (phase == ReturnPhase.Synchronizing &&
                inventoriesLocked)
            {
                InventoryTransitionManager.UnlockParty(
                    participants
                );
            }

            ReturnInProgress = false;
        }

        ownsTransition = false;
        inventoriesLocked = false;

        participants.Clear();
        party.Clear();
        snapshots.Clear();

        phase = ReturnPhase.Idle;
        deadline = 0f;

        base.OnNetworkDespawn();
    }

    // ==============================
    // BEGIN HUB RETURN
    // ==============================

    private void BeginHubReturn()
    {
        if (!IsServer || !IsSpawned)
            return;

        if (ReturnInProgress ||
            DungeonPortal.EntryInProgress ||
            phase != ReturnPhase.Idle ||
            SceneManager.GetActiveScene().name != "DungeonMap")
        {
            readySystem.ResetReadyState();
            return;
        }

        if (!readySystem.AreAllPlayersStillReady())
        {
            readySystem.ResetReadyState();
            return;
        }

        var manager = NetworkManager.Singleton;

        if (manager == null || !manager.IsListening)
        {
            readySystem.ResetReadyState();
            return;
        }

        participants.Clear();
        party.Clear();
        snapshots.Clear();

        foreach (var client in manager.ConnectedClientsList)
        {
            if (client.PlayerObject == null ||
                !client.PlayerObject.IsSpawned)
            {
                AbortReturn("Missing player object.");
                return;
            }

            PlayerStats stats =
                client.PlayerObject.GetComponent<PlayerStats>();

            PlayerCharacter character =
                client.PlayerObject.GetComponent<PlayerCharacter>();

            InventorySynchronization synchronization =
                client.PlayerObject
                    .GetComponent<InventorySynchronization>();

            InventorySaveProtection protection =
                client.PlayerObject
                    .GetComponent<InventorySaveProtection>();

            if (stats == null ||
                character == null ||
                synchronization == null ||
                protection == null ||
                !stats.IsInitialized.Value ||
                !stats.IsAlive)
            {
                AbortReturn("Invalid participant.");
                return;
            }

            participants.Add(client.ClientId);
            party.Add(character);
        }

        if (participants.Count == 0)
        {
            AbortReturn("No participants.");
            return;
        }

        if (!InventoryTransitionManager.LockParty(participants))
        {
            AbortReturn("Failed to lock inventories.");
            return;
        }

        inventoriesLocked = true;

        ReturnInProgress = true;
        ownsTransition = true;

        phase = ReturnPhase.Synchronizing;

        deadline =
            Time.realtimeSinceStartup +
            synchronizationTimeout;

        Debug.Log(
            "[HubReturnPortal] Inventories locked."
        );
    }

    // ==============================
    // SERVER UPDATE
    // ==============================

    private void Update()
    {
        if (!IsServer ||
            !IsSpawned ||
            phase != ReturnPhase.Synchronizing)
            return;

        if (!ValidateParticipants())
        {
            AbortReturn("Party changed.");
            return;
        }

        if (!readySystem.AreAllPlayersStillReady())
        {
            AbortReturn("A player left the portal.");
            return;
        }

        if (!InventoryTransitionManager.IsPartyLocked(
            participants))
        {
            AbortReturn("Inventory lock lost.");
            return;
        }

        if (Time.realtimeSinceStartup >= deadline)
        {
            AbortReturn("Synchronization timeout.");
            return;
        }

        if (!TryCollectSnapshots())
            return;

        LoadHub();
    }

    // ==============================
    // PARTICIPANT VALIDATION
    // ==============================

    private bool ValidateParticipants()
    {
        var manager = NetworkManager.Singleton;

        if (manager == null || !manager.IsListening)
            return false;

        if (manager.ConnectedClientsList.Count !=
            participants.Count)
            return false;

        foreach (ulong clientId in participants)
        {
            if (!manager.ConnectedClients.TryGetValue(
                clientId, out var client))
                return false;

            if (client.PlayerObject == null ||
                !client.PlayerObject.IsSpawned)
                return false;

            PlayerStats stats =
                client.PlayerObject.GetComponent<PlayerStats>();

            if (stats == null ||
                !stats.IsInitialized.Value ||
                !stats.IsAlive)
                return false;
        }

        return true;
    }

    // ==============================
    // COLLECT SNAPSHOTS
    // ==============================

    private bool TryCollectSnapshots()
    {
        var manager = NetworkManager.Singleton;

        if (manager == null ||
            !InventoryTransitionManager.IsPartyLocked(
                participants))
            return false;

        snapshots.Clear();

        foreach (ulong clientId in participants)
        {
            if (!manager.ConnectedClients.TryGetValue(
                clientId, out var client))
                return false;

            if (client.PlayerObject == null)
                return false;

            InventorySynchronization synchronization =
                client.PlayerObject
                    .GetComponent<InventorySynchronization>();

            if (synchronization == null)
                return false;

            if (!synchronization.TryGetTransitionSnapshot(
                out ulong revision,
                out int capacity,
                out FixedString128Bytes hash))
                return false;

            snapshots.Add(
                clientId,
                new InventorySnapshot
                {
                    revision = revision,
                    capacity = capacity,
                    hash = hash
                }
            );
        }

        return snapshots.Count == participants.Count;
    }

    // ==============================
    // VALIDATE SNAPSHOTS
    // ==============================

    private bool ValidateAllSnapshots()
    {
        var manager = NetworkManager.Singleton;

        if (manager == null ||
            snapshots.Count != participants.Count)
            return false;

        foreach (ulong clientId in participants)
        {
            if (!snapshots.TryGetValue(
                clientId, out InventorySnapshot snapshot))
                return false;

            if (!manager.ConnectedClients.TryGetValue(
                clientId, out var client))
                return false;

            if (client.PlayerObject == null)
                return false;

            InventorySynchronization synchronization =
                client.PlayerObject
                    .GetComponent<InventorySynchronization>();

            if (synchronization == null)
                return false;

            if (!synchronization.MatchesServerSnapshot(
                snapshot.revision,
                snapshot.capacity,
                snapshot.hash))
                return false;
        }

        return true;
    }

    // ==============================
    // LOAD HUB
    // ==============================

    private void LoadHub()
    {
        if (!IsServer ||
            phase != ReturnPhase.Synchronizing)
            return;

        var manager = NetworkManager.Singleton;

        if (manager == null ||
            manager.SceneManager == null)
        {
            AbortReturn("Missing NetworkSceneManager.");
            return;
        }

        if (!ValidateParticipants() ||
            !readySystem.AreAllPlayersStillReady() ||
            !InventoryTransitionManager.IsPartyLocked(
                participants) ||
            !ValidateAllSnapshots())
        {
            AbortReturn("Final validation failed.");
            return;
        }

        foreach (PlayerCharacter character in party)
        {
            if (character == null ||
                !character.IsSpawned)
            {
                AbortReturn("Missing character.");
                return;
            }
        }

        // Register scene completion callbacks before
        // starting the scene transition.

        foreach (PlayerCharacter character in party)
        {
            if (!snapshots.TryGetValue(character.OwnerClientId,
                    out InventorySnapshot snapshot) ||
                !character.PrepareHubReturn(snapshot.revision,
                    snapshot.capacity, snapshot.hash))
            {
                AbortReturn("Player return preparation failed.");
                return;
            }
        }

        phase = ReturnPhase.Loading;

        var status = manager.SceneManager.LoadScene(
            hubScene,
            LoadSceneMode.Single
        );

        if (status != SceneEventProgressStatus.Started)
        {
            AbortReturn("Scene loading failed: " + status);
            return;
        }

        // Inventory remains locked.
        // PlayerCharacter saves the confirmed inventory
        // after HUB loading and unlocks it after confirmation.

        Debug.Log(
            $"[HubReturnPortal] Loading {hubScene}."
        );
    }

    // ==============================
    // ABORT RETURN
    // ==============================

    private void AbortReturn(string reason)
    {
        if (!IsServer)
            return;

        Debug.LogWarning(
            "[HubReturnPortal] Return aborted: " + reason
        );

        foreach (PlayerCharacter character in party)
        {
            if (character != null &&
                character.IsSpawned)
            {
                character.CancelHubReturn();
            }
        }

        if (inventoriesLocked)
        {
            InventoryTransitionManager.UnlockParty(
                participants
            );

            inventoriesLocked = false;
        }

        if (ownsTransition)
        {
            ReturnInProgress = false;
        }

        ownsTransition = false;

        participants.Clear();
        party.Clear();
        snapshots.Clear();

        phase = ReturnPhase.Idle;
        deadline = 0f;

        readySystem.ResetReadyState();

        Debug.Log(
            "[HubReturnPortal] Players remain in dungeon."
        );
    }
}