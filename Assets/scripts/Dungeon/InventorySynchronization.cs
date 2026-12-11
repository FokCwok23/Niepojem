using UnityEngine;
using Unity.Netcode;
using Unity.Collections;

[RequireComponent(typeof(PlayerInventory))]
public class InventorySynchronization : NetworkBehaviour
{
    [Header("Synchronization Settings")]
    [SerializeField, Min(0.05f)]
    private float checkInterval = 0.1f;

    public NetworkVariable<ulong> InventoryRevision = new(
        0,
        NetworkVariableReadPermission.Owner,
        NetworkVariableWritePermission.Server
    );

    public NetworkVariable<int> ExpectedCapacity = new(
        0,
        NetworkVariableReadPermission.Owner,
        NetworkVariableWritePermission.Server
    );

    public NetworkVariable<FixedString128Bytes> ExpectedHash = new(
        default,
        NetworkVariableReadPermission.Owner,
        NetworkVariableWritePermission.Server
    );

    public NetworkVariable<ulong> ConfirmedRevision = new(
        0,
        NetworkVariableReadPermission.Owner,
        NetworkVariableWritePermission.Server
    );

    private PlayerInventory inventory;
    private InventoryTransitionLock transitionLock;

    private float nextCheckTime;
    private ulong lastRequestedRevision;
    private float nextConfirmationTime;
    private double nextServerConfirmationTime;

    // ==============================
    // UNITY LIFECYCLE
    // ==============================

    private void Awake()
    {
        inventory = GetComponent<PlayerInventory>();

        transitionLock =
            GetComponent<InventoryTransitionLock>();
    }

    public override void OnNetworkSpawn()
    {
        nextServerConfirmationTime = 0d;
        nextCheckTime = 0f;
        nextConfirmationTime = 0f;
        lastRequestedRevision = 0;
    }

    private void LateUpdate()
    {
        if (!IsSpawned ||
            inventory == null ||
            !inventory.IsInventoryLoaded.Value)
            return;

        if (Time.unscaledTime < nextCheckTime)
            return;

        nextCheckTime =
            Time.unscaledTime + checkInterval;

        if (IsServer)
        {
            PublishServerState();
        }

        if (IsOwner && !IsServer)
        {
            ConfirmLocalState();
        }
    }

    // ==============================
    // PUBLISH SERVER INVENTORY
    // ==============================

    private bool PublishServerState()
    {
        if (!IsServer ||
            !IsSpawned ||
            inventory == null ||
            !inventory.IsInventoryLoaded.Value)
            return false;

        int capacity =
            inventory.GetSyncedCapacity();

        string hash =
            InventorySyncValidator.Calculate(inventory);

        if (!InventorySyncValidator.IsValidHash(hash))
            return false;

        bool stateUnchanged =
            InventoryRevision.Value != 0 &&
            ExpectedCapacity.Value == capacity &&
            ExpectedHash.Value.ToString() == hash;

        if (stateUnchanged)
            return true;

        if (InventoryRevision.Value == ulong.MaxValue)
        {
            Debug.LogError(
                "[InventorySync] Revision limit reached."
            );

            return false;
        }

        ExpectedCapacity.Value = capacity;

        ExpectedHash.Value =
            new FixedString128Bytes(hash);

        InventoryRevision.Value++;

        if (IsOwner)
        {
            ConfirmedRevision.Value =
                InventoryRevision.Value;
        }

        Debug.Log(
            $"[InventorySync] Player {OwnerClientId} " +
            $"published revision {InventoryRevision.Value}."
        );

        return true;
    }

    // ==============================
    // FORCE SYNCHRONIZATION
    // ==============================

    public bool ForceServerSynchronization()
    {
        if (!IsServer ||
            !IsSpawned ||
            inventory == null ||
            !inventory.IsInventoryLoaded.Value)
            return false;

        if (inventory.CaptureServerInventory() == null)
            return false;

        return PublishServerState();
    }

    // ==============================
    // CONFIRM LOCAL INVENTORY
    // ==============================

    private void ConfirmLocalState()
    {
        if (!IsOwner ||
            !IsSpawned ||
            IsServer ||
            inventory == null)
            return;

        ulong revision =
            InventoryRevision.Value;

        if (revision == 0)
            return;

        if (ConfirmedRevision.Value == revision)
            return;

        if (inventory.GetSyncedCapacity() !=
            ExpectedCapacity.Value)
            return;

        if (lastRequestedRevision == revision &&
            Time.unscaledTime < nextConfirmationTime)
            return;

        string localHash =
            InventorySyncValidator.Calculate(inventory);

        if (!InventorySyncValidator.IsValidHash(localHash))
            return;

        if (localHash != ExpectedHash.Value.ToString())
            return;

        lastRequestedRevision = revision;

        nextConfirmationTime =
            Time.unscaledTime + 1f;

        ConfirmInventoryRpc(
            revision,
            new FixedString128Bytes(localHash)
        );
    }

    // ==============================
    // SERVER CONFIRMATION RPC
    // ==============================

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Owner
    )]
    private void ConfirmInventoryRpc(
        ulong revision,
        FixedString128Bytes hash,
        RpcParams rpcParams = default)
    {
        if (!IsServer ||
            !IsSpawned ||
            inventory == null ||
            !inventory.IsInventoryLoaded.Value)
            return;

        if (rpcParams.Receive.SenderClientId !=
            OwnerClientId)
            return;

        var manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsListening ||
            manager.ShutdownInProgress ||
            !manager.ConnectedClients.ContainsKey(OwnerClientId))
            return;

        double now = Time.realtimeSinceStartupAsDouble;
        if (now < nextServerConfirmationTime)
            return;
        nextServerConfirmationTime = now + 0.1d;

        if (revision == 0 ||
            revision != InventoryRevision.Value ||
            ConfirmedRevision.Value == revision ||
            !InventorySyncValidator.IsValidHash(hash.ToString()) ||
            !hash.Equals(ExpectedHash.Value))
            return;

        if (!PublishServerState() ||
            revision != InventoryRevision.Value ||
            !hash.Equals(ExpectedHash.Value))
            return;

        ConfirmedRevision.Value = revision;

        Debug.Log(
            $"[InventorySync] Player {OwnerClientId} " +
            $"confirmed revision {revision}."
        );
    }

    // ==============================
    // LOCAL CAPTURE VALIDATION
    // ==============================

    public bool CanCaptureInventory()
    {
        if (!IsSpawned ||
            !IsOwner ||
            inventory == null ||
            !inventory.IsInventoryLoaded.Value)
            return false;

        if (IsServer)
        {
            if (!ForceServerSynchronization())
                return false;
        }

        if (InventoryRevision.Value == 0)
            return false;

        if (ConfirmedRevision.Value !=
            InventoryRevision.Value)
            return false;

        if (inventory.GetSyncedCapacity() !=
            ExpectedCapacity.Value)
            return false;

        string localHash =
            InventorySyncValidator.Calculate(inventory);

        if (!InventorySyncValidator.IsValidHash(localHash))
            return false;

        return localHash ==
            ExpectedHash.Value.ToString();
    }

    // ==============================
    // SERVER CONFIRMATION VALIDATION
    // ==============================

    public bool IsServerInventoryConfirmed()
    {
        if (!IsServer ||
            !IsSpawned ||
            inventory == null ||
            !inventory.IsInventoryLoaded.Value)
            return false;

        if (!ForceServerSynchronization())
            return false;

        return InventoryRevision.Value != 0 &&
               ConfirmedRevision.Value ==
               InventoryRevision.Value;
    }

    // ==============================
    // GET TRANSITION SNAPSHOT
    // ==============================

    public bool TryGetTransitionSnapshot(
        out ulong revision,
        out int capacity,
        out FixedString128Bytes hash)
    {
        revision = 0;
        capacity = 0;
        hash = default;

        if (!IsServer ||
            !IsSpawned ||
            transitionLock == null ||
            !transitionLock.IsLocked.Value)
            return false;

        if (!IsServerInventoryConfirmed())
            return false;

        revision = InventoryRevision.Value;
        capacity = ExpectedCapacity.Value;
        hash = ExpectedHash.Value;

        return true;
    }

    // ==============================
    // VALIDATE EXACT LOCAL SNAPSHOT
    // ==============================

    public bool MatchesLocalSnapshot(
        ulong revision,
        int capacity,
        FixedString128Bytes hash)
    {
        if (!IsSpawned ||
            !IsOwner ||
            inventory == null ||
            transitionLock == null ||
            !transitionLock.IsLocked.Value)
            return false;

        if (!CanCaptureInventory())
            return false;

        if (revision == 0 ||
            InventoryRevision.Value != revision ||
            ConfirmedRevision.Value != revision)
            return false;

        if (ExpectedCapacity.Value != capacity ||
            inventory.GetSyncedCapacity() != capacity)
            return false;

        if (!InventorySyncValidator.IsValidHash(
            hash.ToString()))
            return false;

        if (!ExpectedHash.Value.Equals(hash))
            return false;

        string localHash =
            InventorySyncValidator.Calculate(inventory);

        return localHash == hash.ToString();
    }

    // ==============================
    // VALIDATE EXACT SERVER SNAPSHOT
    // ==============================

    public bool MatchesServerSnapshot(
        ulong revision,
        int capacity,
        FixedString128Bytes hash)
    {
        if (!IsServer ||
            !IsSpawned ||
            transitionLock == null ||
            !transitionLock.IsLocked.Value)
            return false;

        if (!IsServerInventoryConfirmed())
            return false;

        if (revision == 0 ||
            InventoryRevision.Value != revision ||
            ConfirmedRevision.Value != revision)
            return false;

        if (ExpectedCapacity.Value != capacity)
            return false;

        if (!InventorySyncValidator.IsValidHash(
            hash.ToString()))
            return false;

        return ExpectedHash.Value.Equals(hash);
    }

    // ==============================
    // CAPTURE EXACT INVENTORY
    // ==============================

    public bool TryCaptureTransitionInventory(
        ulong revision,
        int capacity,
        FixedString128Bytes hash,
        out InventorySaveData save)
    {
        save = null;

        if (!MatchesLocalSnapshot(
            revision,
            capacity,
            hash))
            return false;

        InventorySaveProtection protection =
            GetComponent<InventorySaveProtection>();

        if (protection == null)
            return false;

        if (!protection.TryCaptureInventory(
            out InventorySaveData capturedInventory))
            return false;

        if (!MatchesLocalSnapshot(
            revision,
            capacity,
            hash))
            return false;

        save = capturedInventory;

        return true;
    }

    // ==============================
    // NETWORK CLEANUP
    // ==============================

    public override void OnNetworkDespawn()
    {
        if (IsServer)
        {
            InventoryRevision.Value = 0;
            ConfirmedRevision.Value = 0;
            ExpectedCapacity.Value = 0;
            ExpectedHash.Value = default;
        }

        lastRequestedRevision = 0;
        nextCheckTime = 0f;
        nextConfirmationTime = 0f;

        base.OnNetworkDespawn();
    }
}