using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;
using Unity.Collections;

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(PortalReadySystem))]
public partial class DungeonPortal : NetworkBehaviour
{
    [Header("Scene Settings")]
    [SerializeField] private string dungeonScene = "DungeonMap";

    [Header("Quest Map")]
    [Tooltip("Optional profile registered in the destination RoomManager. Uses the same gameplay scene.")]
    [SerializeField] private QuestDungeonProfile questProfile;
    [Tooltip("Additional requirements for this portal. Empty = no additional gate.")]
    [SerializeField] private QuestContentRules entryRequirements = new QuestContentRules();

    [Header("Synchronization Settings")]
    [SerializeField, Min(1f)]
    private float synchronizationTimeout = 30f;

    [SerializeField, Min(1f)]
    private float confirmationTimeout = 40f;

    public static bool EntryInProgress { get; private set; }

    private PortalReadySystem readySystem;
    private QuestExpeditionSnapshot entryQuestSnapshot;

    private enum EntryPhase
    {
        Idle,
        Synchronizing,
        Saving,
        Loading
    }

    private struct InventorySnapshot
    {
        public ulong revision;
        public int capacity;
        public FixedString128Bytes hash;
    }

    private EntryPhase phase = EntryPhase.Idle;

    private readonly HashSet<ulong> participants = new();
    private readonly HashSet<ulong> confirmed = new();

    private readonly Dictionary<ulong, InventorySnapshot>
        snapshots = new();

    private float deadline;
    private bool ownsTransition;
    private bool inventoriesLocked;

    // LOCAL SAVE STATE

    private bool localSavePending;

    private InventorySnapshot localSnapshot;

    private float localSaveDeadline;
    private float nextLocalSaveAttempt;

    private void Awake()
    {
        readySystem = GetComponent<PortalReadySystem>();
        InitializeMapSelection();
    }

    public override void OnNetworkSpawn()
    {
        phase = EntryPhase.Idle;

        ownsTransition = false;
        inventoriesLocked = false;
        localSavePending = false;
        entryQuestSnapshot = null;
        SpawnMapSelection();

        if (IsServer)
        {
            readySystem.AllPlayersReady += BeginDungeonEntry;
        }
    }

    public override void OnNetworkDespawn()
    {
        if (readySystem != null)
        {
            readySystem.AllPlayersReady -= BeginDungeonEntry;
        }

        if (IsServer && ownsTransition)
        {
            if (phase == EntryPhase.Synchronizing &&
                inventoriesLocked)
            {
                InventoryTransitionManager.UnlockParty(
                    participants
                );
            }

            EntryInProgress = false;
        }

        ownsTransition = false;
        inventoriesLocked = false;
        localSavePending = false;

        participants.Clear();
        confirmed.Clear();
        snapshots.Clear();

        phase = EntryPhase.Idle;
        deadline = 0f;

        base.OnNetworkDespawn();
    }

    // ==============================
    // BEGIN DUNGEON ENTRY
    // ==============================

    private void BeginDungeonEntry()
    {
        if (!IsServer || !IsSpawned)
            return;

        if (EntryInProgress ||
            HubReturnPortal.ReturnInProgress ||
            SafeLocationTravel.IsLoading ||
            phase != EntryPhase.Idle ||
            SceneManager.GetActiveScene().name != "MapaHUB")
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
        confirmed.Clear();
        snapshots.Clear();

        foreach (var client in manager.ConnectedClientsList)
        {
            if (client.PlayerObject == null ||
                !client.PlayerObject.IsSpawned)
            {
                AbortEntry("Missing player object.");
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
                AbortEntry("Invalid participant.");
                return;
            }

            participants.Add(client.ClientId);
        }

        if (participants.Count == 0)
        {
            AbortEntry("No participants.");
            return;
        }

        // Perform the quest gate BEFORE locking inventories or marking
        // character saves as in-dungeon.
        if (!TryPrepareQuestEntry(out string questReason))
        {
            AbortEntry(questReason);
            readySystem.SetQuestBlockReason(questReason);
            return;
        }

        if (!InventoryTransitionManager.LockParty(participants))
        {
            AbortEntry("Failed to lock inventories.");
            return;
        }

        inventoriesLocked = true;

        EntryInProgress = true;
        ownsTransition = true;

        phase = EntryPhase.Synchronizing;

        deadline =
            Time.realtimeSinceStartup +
            synchronizationTimeout;

        Debug.Log(
            "[DungeonPortal] Inventories locked."
        );
    }

    private bool TryPrepareQuestEntry(out string reason)
    {
        entryQuestSnapshot = null;
        entrySelectedProfile = null;
        entryResolvedScene = null;
        if (!TryResolveDungeonScene(out string resolvedScene, out reason))
            return false;

        QuestDungeonProfile profile = questProfile;
        if (UsesMapSelection)
        {
            int index = FindMap(SelectedMapId);
            if (index < 0 || mapChoices.Length > MaxMapChoices)
            {
                reason = "Host must select a valid map.";
                return false;
            }
            profile = GetMap(index);
        }

        bool gated = profile != null ||
            (entryRequirements != null && entryRequirements.HasConditions);
        if (!TryGetMapSnapshot(gated, out QuestExpeditionSnapshot snapshot, out reason) ||
            !EvaluateMap(profile, snapshot, out reason))
            return false;

        // Freeze both the roster AND selected profile at departure.
        entryQuestSnapshot = snapshot;
        entrySelectedProfile = profile;
        entryResolvedScene = resolvedScene;
        return true;
    }

    // ==============================
    // UPDATE
    // ==============================

    private void Update()
    {
        if (!IsSpawned)
            return;

        if (IsServer)
        {
            RefreshMapAvailability();
            UpdateServerTransition();
        }

        if (localSavePending)
        {
            UpdateLocalSave();
        }
    }

    private void UpdateServerTransition()
    {
        if (phase == EntryPhase.Idle ||
            phase == EntryPhase.Loading)
            return;

        if (!ValidateParticipants())
        {
            AbortEntry("Party changed.");
            return;
        }

        if (!InventoryTransitionManager.IsPartyLocked(
            participants))
        {
            AbortEntry("Inventory lock lost.");
            return;
        }

        if (Time.realtimeSinceStartup >= deadline)
        {
            AbortEntry("Transition timeout.");
            return;
        }

        switch (phase)
        {
            case EntryPhase.Synchronizing:

                UpdateSynchronization();

                break;

            case EntryPhase.Saving:

                UpdateSaving();

                break;
        }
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
    // SNAPSHOT COLLECTION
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

    private void UpdateSynchronization()
    {
        if (!readySystem.AreAllPlayersStillReady())
        {
            AbortEntry("A player left the portal.");
            return;
        }

        if (!TryCollectSnapshots())
            return;

        BeginSaving();
    }

    // ==============================
    // BEGIN SAVING
    // ==============================

    private void BeginSaving()
    {
        if (!IsServer ||
            phase != EntryPhase.Synchronizing)
            return;

        phase = EntryPhase.Saving;

        confirmed.Clear();

        deadline =
            Time.realtimeSinceStartup +
            confirmationTimeout;

        var targets = new List<ulong>(participants);

        foreach (ulong clientId in targets)
        {
            if (phase != EntryPhase.Saving)
                return;

            if (!snapshots.TryGetValue(
                clientId, out InventorySnapshot snapshot))
            {
                AbortEntry("Missing inventory snapshot.");
                return;
            }

            PrepareDungeonRpc(
                snapshot.revision,
                snapshot.capacity,
                snapshot.hash,
                RpcTarget.Single(
                    clientId,
                    RpcTargetUse.Temp
                )
            );
        }
    }

    // ==============================
    // RECEIVE SAVE REQUEST
    // ==============================

    [Rpc(
        SendTo.SpecifiedInParams,
        InvokePermission = RpcInvokePermission.Server
    )]
    private void PrepareDungeonRpc(
        ulong revision,
        int capacity,
        FixedString128Bytes hash,
        RpcParams rpcParams = default)
    {
        if (!IsSpawned || localSavePending)
            return;

        if (revision == 0 ||
            !InventorySyncValidator.IsValidHash(
                hash.ToString()))
        {
            ConfirmDungeonRpc(
                false,
                revision,
                capacity,
                hash
            );

            return;
        }

        localSnapshot = new InventorySnapshot
        {
            revision = revision,
            capacity = capacity,
            hash = hash
        };

        localSavePending = true;

        localSaveDeadline =
            Time.realtimeSinceStartup +
            Mathf.Max(1f, confirmationTimeout - 5f);

        nextLocalSaveAttempt = 0f;
    }

    // ==============================
    // LOCAL SAVE RETRY
    // ==============================

    private void UpdateLocalSave()
    {
        if (!localSavePending)
            return;

        if (Time.realtimeSinceStartup >=
            localSaveDeadline)
        {
            FinishLocalSave(false);
            return;
        }

        if (Time.realtimeSinceStartup <
            nextLocalSaveAttempt)
            return;

        nextLocalSaveAttempt =
            Time.realtimeSinceStartup + 1f;

        var manager = NetworkManager.Singleton;

        if (manager == null)
            return;

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null || !player.IsSpawned)
            return;

        PlayerCharacter character =
            player.GetComponent<PlayerCharacter>();

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        InventorySynchronization synchronization =
            player.GetComponent<InventorySynchronization>();

        if (character == null ||
            stats == null ||
            synchronization == null)
        {
            FinishLocalSave(false);
            return;
        }

        if (!stats.IsInitialized.Value)
            return;

        if (!stats.IsAlive)
        {
            FinishLocalSave(false);
            return;
        }

        if (!synchronization.MatchesLocalSnapshot(
            localSnapshot.revision,
            localSnapshot.capacity,
            localSnapshot.hash))
            return;

        if (!character.SaveHubResources(
            localSnapshot.revision,
            localSnapshot.capacity,
            localSnapshot.hash))
        {
            Debug.LogWarning(
                "[DungeonPortal] HUB save failed. Retrying."
            );

            return;
        }

        bool success =
            character.LockLocalCharacterForDungeon(
                localSnapshot.revision,
                localSnapshot.capacity,
                localSnapshot.hash
            );

        // Do not retry MarkDungeonEntry automatically.
        // A dungeon marker may already exist.

        FinishLocalSave(success);
    }

    private void FinishLocalSave(bool success)
    {
        if (!localSavePending)
            return;

        localSavePending = false;

        ConfirmDungeonRpc(
            success,
            localSnapshot.revision,
            localSnapshot.capacity,
            localSnapshot.hash
        );
    }

    // ==============================
    // SERVER SAVE CONFIRMATION
    // ==============================

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Everyone
    )]
    private void ConfirmDungeonRpc(
        bool success,
        ulong revision,
        int capacity,
        FixedString128Bytes hash,
        RpcParams rpcParams = default)
    {
        if (!IsServer ||
            phase != EntryPhase.Saving)
            return;

        ulong senderId =
            rpcParams.Receive.SenderClientId;

        if (!participants.Contains(senderId) ||
            confirmed.Contains(senderId))
            return;

        if (Time.realtimeSinceStartup >= deadline)
        {
            AbortEntry("Save confirmation timed out.");
            return;
        }

        if (!success)
        {
            AbortEntry(
                $"Player {senderId} failed to save."
            );

            return;
        }

        if (!snapshots.TryGetValue(
            senderId, out InventorySnapshot snapshot))
        {
            AbortEntry("Missing snapshot.");
            return;
        }

        if (snapshot.revision != revision ||
            snapshot.capacity != capacity ||
            !snapshot.hash.Equals(hash))
        {
            AbortEntry("Snapshot confirmation mismatch.");
            return;
        }

        if (!ValidateServerSnapshot(senderId, snapshot))
        {
            AbortEntry("Server snapshot changed.");
            return;
        }

        confirmed.Add(senderId);

        Debug.Log(
            $"[DungeonPortal] Save confirmed: " +
            $"{confirmed.Count}/{participants.Count}"
        );
    }

    // ==============================
    // SERVER SNAPSHOT VALIDATION
    // ==============================

    private bool ValidateServerSnapshot(
        ulong clientId,
        InventorySnapshot snapshot)
    {
        var manager = NetworkManager.Singleton;

        if (manager == null)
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

        return synchronization.MatchesServerSnapshot(
            snapshot.revision,
            snapshot.capacity,
            snapshot.hash
        );
    }

    private bool ValidateAllSnapshots()
    {
        if (snapshots.Count != participants.Count)
            return false;

        foreach (ulong clientId in participants)
        {
            if (!snapshots.TryGetValue(
                clientId, out InventorySnapshot snapshot))
                return false;

            if (!ValidateServerSnapshot(
                clientId, snapshot))
                return false;
        }

        return true;
    }

    // ==============================
    // FINISH SAVING
    // ==============================

    private void UpdateSaving()
    {
        if (!ValidateAllSnapshots())
        {
            AbortEntry("Inventory snapshot changed.");
            return;
        }

        if (confirmed.Count != participants.Count)
            return;

        LoadDungeon();
    }

    // ==============================
    // LOAD DUNGEON
    // ==============================

    private void LoadDungeon()
    {
        if (!IsServer ||
            phase != EntryPhase.Saving)
            return;

        var manager = NetworkManager.Singleton;

        if (manager == null ||
            manager.SceneManager == null)
        {
            AbortEntry("Missing NetworkSceneManager.");
            return;
        }

        if (!ValidateParticipants() ||
            !ValidateAllSnapshots())
        {
            AbortEntry("Final validation failed.");
            return;
        }

        // Re-read the shared ledger after ALL participant save confirmations.
        // Debit once for the expedition, not once per participant.
        if (!EvaluateMap(entrySelectedProfile, entryQuestSnapshot, out string accessReason))
        {
            AbortEntry(accessReason ?? "Map access changed.");
            return;
        }

        // Stage the host's confirmed tier/mode before charging or loading.
        // Consume once in the actual DungeonMap, never from a client RPC.
        if (!ExpeditionSession.TryPrepareStart(entrySelectedProfile,
            UsesMapSelection ? SelectedTier : DungeonTier.T1,
            UsesMapSelection ? SelectedMode : ExpeditionMode.Normal,
            entryResolvedScene, UsesMapSelection ? SelectedTime : ExpeditionTimeOfDay.Day))
        {
            AbortEntry("Unable to prepare expedition metadata.");
            return;
        }

        bool paid = entrySelectedProfile != null && entrySelectedProfile.UsesHubEntryTickets;
        if (paid && !HUBSaveSystem.TrySpendMapEntry(entrySelectedProfile))
        {
            AbortEntry("Unable to spend a HUB map entry.");
            return;
        }

        phase = EntryPhase.Loading;

        if (entryQuestSnapshot != null && QuestManager.Instance != null)
            QuestManager.Instance.PrepareExpedition(entryResolvedScene,
                entrySelectedProfile != null ? entrySelectedProfile.profileId : "", entryQuestSnapshot);

        SceneEventProgressStatus status;
        try
        {
            status = manager.SceneManager.LoadScene(entryResolvedScene, LoadSceneMode.Single);
        }
        catch (System.Exception exception)
        {
            if (QuestManager.Instance != null) QuestManager.Instance.ClearPreparedExpedition();
            Debug.LogError("[DungeonPortal] Scene launch outcome uncertain: " + exception);
            AbortEntry("Scene load threw an exception.");
            return;
        }

        if (status != SceneEventProgressStatus.Started)
        {
            if (QuestManager.Instance != null)
                QuestManager.Instance.ClearPreparedExpedition();

            // NGO explicitly rejected the start, so return this expedition's ticket.
            if (paid && !HUBSaveSystem.TryRefundMapEntry(entrySelectedProfile))
                Debug.LogError("[HUBEntries] Refund failed; check HUB save before retrying.");
            AbortEntry("Scene loading failed: " + status);
            return;
        }

        Debug.Log(
            $"[DungeonPortal] Loading {entryResolvedScene}."
        );
    }

    // ==============================
    // ABORT TRANSITION
    // ==============================

    private void AbortEntry(string reason)
    {
        if (!IsServer)
            return;

        bool dungeonLocksMayExist =
            phase == EntryPhase.Saving ||
            phase == EntryPhase.Loading;

        ExpeditionSession.CancelPending();
        entryQuestSnapshot = null;
        Debug.LogWarning(
            "[DungeonPortal] Entry aborted: " + reason
        );

        if (!dungeonLocksMayExist)
        {
            if (inventoriesLocked)
            {
                InventoryTransitionManager.UnlockParty(
                    participants
                );

                inventoriesLocked = false;
            }

            if (ownsTransition)
            {
                EntryInProgress = false;
            }

            ownsTransition = false;

            phase = EntryPhase.Idle;

            participants.Clear();
            confirmed.Clear();
            snapshots.Clear();

            localSavePending = false;
            deadline = 0f;

            readySystem.ResetReadyState();

            return;
        }

        phase = EntryPhase.Loading;
        localSavePending = false;

        Debug.LogError(
            "[DungeonPortal] Dungeon markers may exist. " +
            "Ending session."
        );

        var manager = NetworkManager.Singleton;

        if (manager != null)
        {
            manager.Shutdown();
        }
    }
}