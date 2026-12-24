using UnityEngine;
using Unity.Netcode;
using Unity.Collections;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(PlayerCharacter))]
[RequireComponent(typeof(InventorySynchronization))]
[RequireComponent(typeof(InventoryTransitionLock))]
public class SafeDisconnect : NetworkBehaviour
{
    [Header("Settings")]
    [SerializeField, Min(5f)]
    private float saveTimeout = 30f;

    [SerializeField, Min(0.1f)]
    private float retryInterval = 0.5f;

    private PlayerCharacter character;
    private PlayerStats stats;
    private InventorySynchronization synchronization;
    private InventoryTransitionLock transitionLock;

    private enum DisconnectPhase
    {
        Idle,
        Synchronizing,
        Saving,
        Completed,
        Failed
    }

    private DisconnectPhase phase;

    private bool ownsLock;
    private bool localSavePending;

    private ulong expectedRevision;
    private int expectedCapacity;
    private FixedString128Bytes expectedHash;

    private ulong localRevision;
    private int localCapacity;
    private FixedString128Bytes localHash;

    private float serverDeadline;
    private float localDeadline;
    private float nextSaveAttempt;

    public bool IsCompleted =>
        phase == DisconnectPhase.Completed;

    public bool IsFailed =>
        phase == DisconnectPhase.Failed;

    public bool IsFinished =>
        IsCompleted || IsFailed;

    public bool IsPreparing =>
        phase == DisconnectPhase.Synchronizing ||
        phase == DisconnectPhase.Saving;

    private void Awake()
    {
        character = GetComponent<PlayerCharacter>();
        stats = GetComponent<PlayerStats>();

        synchronization =
            GetComponent<InventorySynchronization>();

        transitionLock =
            GetComponent<InventoryTransitionLock>();
    }

    public override void OnNetworkSpawn()
    {
        phase = DisconnectPhase.Idle;
        ownsLock = false;
        localSavePending = false;
    }

    private void Update()
    {
        if (!IsSpawned)
            return;

        if (IsServer)
            UpdateServerSave();

        if (IsOwner)
            UpdateLocalSave();
    }

    // ==============================
    // VALIDATION
    // ==============================

    private bool IsSafeExitState()
    {
        return IsSpawned &&
               stats != null &&
               stats.IsInitialized.Value &&
               stats.IsAlive &&
               (SceneManager.GetActiveScene().name == "MapaHUB" ||
                 SceneManager.GetActiveScene().name == "DungeonMap") &&
               !DungeonPortal.EntryInProgress &&
               !HubReturnPortal.ReturnInProgress;
    }

    // ==============================
    // CLIENT REQUEST
    // ==============================

    public void RequestDisconnect()
    {
        if (!IsOwner || !IsSpawned)
            return;

        RequestDisconnectRpc();
    }

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Owner
    )]
    private void RequestDisconnectRpc(
        RpcParams rpcParams = default)
    {
        if (!IsServer ||
            rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        // Host shutdown is managed by SessionManager.

        if (OwnerClientId ==
            Unity.Netcode.NetworkManager.ServerClientId)
            return;

        if (IsPreparing || IsFinished)
            return;

        if (!BeginServerSave())
        {
            DisconnectRemotePlayer();
        }
    }

    // ==============================
    // SERVER SAVE PREPARATION
    // ==============================

    public bool BeginServerSave()
    {
        if (!IsServer ||
            !IsSafeExitState() ||
            phase != DisconnectPhase.Idle ||
            synchronization == null ||
            transitionLock == null)
            return false;

        if (transitionLock.IsLocked.Value)
            return false;

        if (!transitionLock.LockInventory())
            return false;

        ownsLock = true;

        phase = DisconnectPhase.Synchronizing;

        serverDeadline =
            Time.realtimeSinceStartup + saveTimeout;

        Debug.Log(
            $"[SafeDisconnect] Player {OwnerClientId} locked."
        );

        return true;
    }

    // ==============================
    // SERVER UPDATE
    // ==============================

    private void UpdateServerSave()
    {
        if (!IsPreparing)
            return;

        if (!IsSafeExitState() ||
            !ownsLock ||
            !transitionLock.IsLocked.Value)
        {
            FinishServerSave(false);
            return;
        }

        if (Time.realtimeSinceStartup >= serverDeadline)
        {
            FinishServerSave(false);
            return;
        }

        if (phase == DisconnectPhase.Synchronizing)
        {
            if (!synchronization.TryGetTransitionSnapshot(
                out expectedRevision,
                out expectedCapacity,
                out expectedHash))
                return;

            phase = DisconnectPhase.Saving;

            PrepareDisconnectSaveRpc(
                expectedRevision,
                expectedCapacity,
                expectedHash
            );

            return;
        }

        if (phase == DisconnectPhase.Saving)
        {
            if (!synchronization.MatchesServerSnapshot(
                expectedRevision,
                expectedCapacity,
                expectedHash))
            {
                FinishServerSave(false);
            }
        }
    }

    // ==============================
    // RECEIVE SAVE REQUEST
    // ==============================

    [Rpc(
        SendTo.Owner,
        InvokePermission = RpcInvokePermission.Server
    )]
    private void PrepareDisconnectSaveRpc(
        ulong revision,
        int capacity,
        FixedString128Bytes hash)
    {
        if (!IsOwner ||
            !IsSpawned ||
            localSavePending)
            return;

        if (revision == 0 ||
            !InventorySyncValidator.IsValidHash(
                hash.ToString()))
            return;

        localRevision = revision;
        localCapacity = capacity;
        localHash = hash;

        localSavePending = true;

        localDeadline =
            Time.realtimeSinceStartup + saveTimeout;

        nextSaveAttempt = 0f;
    }

    // ==============================
    // LOCAL SAVE
    // ==============================

    private void UpdateLocalSave()
    {
        if (!localSavePending)
            return;

        if (Time.realtimeSinceStartup >= localDeadline)
        {
            FinishLocalSave(false);
            return;
        }

        if (!IsSafeExitState())
        {
            FinishLocalSave(false);
            return;
        }

        if (Time.realtimeSinceStartup < nextSaveAttempt)
            return;

        nextSaveAttempt =
            Time.realtimeSinceStartup + retryInterval;

        if (!synchronization.MatchesLocalSnapshot(
            localRevision,
            localCapacity,
            localHash))
            return;

        if (!character.SaveDisconnectResources(
            localRevision,
            localCapacity,
            localHash))
        {
            Debug.LogWarning(
                "[SafeDisconnect] Save failed. Retrying."
            );

            return;
        }

        Debug.Log(
            "[SafeDisconnect] Character saved successfully."
        );

        FinishLocalSave(true);
    }

    private void FinishLocalSave(bool success)
    {
        localSavePending = false;

        ConfirmDisconnectSaveRpc(
            success,
            localRevision,
            localCapacity,
            localHash
        );
    }

    // ==============================
    // SERVER CONFIRMATION
    // ==============================

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Owner
    )]
    private void ConfirmDisconnectSaveRpc(
        bool success,
        ulong revision,
        int capacity,
        FixedString128Bytes hash,
        RpcParams rpcParams = default)
    {
        if (!IsServer ||
            phase != DisconnectPhase.Saving ||
            rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        if (Time.realtimeSinceStartup >= serverDeadline ||
            !success ||
            revision != expectedRevision ||
            capacity != expectedCapacity ||
            !hash.Equals(expectedHash))
        {
            FinishServerSave(false);
            return;
        }

        if (!synchronization.MatchesServerSnapshot(
            revision,
            capacity,
            hash))
        {
            FinishServerSave(false);
            return;
        }

        FinishServerSave(true);
    }

    // ==============================
    // FINISH SERVER SAVE
    // ==============================

    private void FinishServerSave(bool success)
    {
        if (!IsServer || !IsPreparing)
            return;

        phase = success
            ? DisconnectPhase.Completed
            : DisconnectPhase.Failed;

        if (success)
        {
            Debug.Log(
                $"[SafeDisconnect] Player {OwnerClientId} saved."
            );
        }
        else
        {
            Debug.LogWarning(
                $"[SafeDisconnect] Player {OwnerClientId} " +
                "save failed. Keeping previous save."
            );
        }

        // Do not unlock the inventory.
        // It must remain frozen until disconnection.

        if (SessionManager.Instance != null &&
            SessionManager.Instance.IsHostShutdownPreparing)
            return;

        if (OwnerClientId !=
            Unity.Netcode.NetworkManager.ServerClientId)
        {
            DisconnectRemotePlayer();
        }
    }

    private void DisconnectRemotePlayer()
    {
        if (!IsServer)
            return;

        var manager = NetworkManager.Singleton;

        if (manager == null || !manager.IsListening)
            return;

        if (OwnerClientId ==
            Unity.Netcode.NetworkManager.ServerClientId)
            return;

        manager.DisconnectClient(OwnerClientId);
    }

    // ==============================
    // CLEANUP
    // ==============================

    public override void OnNetworkDespawn()
    {
        phase = DisconnectPhase.Idle;

        ownsLock = false;
        localSavePending = false;

        expectedRevision = 0;
        expectedCapacity = 0;
        expectedHash = default;

        localRevision = 0;
        localCapacity = 0;
        localHash = default;

        serverDeadline = 0f;
        localDeadline = 0f;
        nextSaveAttempt = 0f;

        base.OnNetworkDespawn();
    }
}