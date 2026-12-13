using UnityEngine;
using Unity.Netcode;
using Unity.Collections;

[RequireComponent(typeof(PlayerInventory))]
[RequireComponent(typeof(InventorySynchronization))]
[RequireComponent(typeof(PlayerStats))]
public class InventorySaveProtection : NetworkBehaviour
{
    private PlayerInventory inventory;
    private InventorySynchronization synchronization;
    private PlayerStats playerStats;

    // ==============================
    // INITIALIZATION
    // ==============================

    private void Awake()
    {
        inventory = GetComponent<PlayerInventory>();

        synchronization =
            GetComponent<InventorySynchronization>();

        playerStats = GetComponent<PlayerStats>();
    }

    // ==============================
    // CONNECTION VALIDATION
    // ==============================

    private bool HasValidConnection()
    {
        var manager = NetworkManager.Singleton;

        if (!IsSpawned ||
            manager == null ||
            !manager.IsListening ||
            manager.ShutdownInProgress)
            return false;

        if (IsServer)
        {
            return manager.ConnectedClients
                .ContainsKey(OwnerClientId);
        }

        return manager.IsConnectedClient;
    }

    // ==============================
    // LIFE STATE VALIDATION
    // ==============================

    private bool HasValidCharacterState()
    {
        return playerStats != null &&
               playerStats.IsSpawned &&
               playerStats.IsInitialized.Value &&
               playerStats.IsAlive &&
               !playerStats.IsDowned &&
               !playerStats.IsPermanentlyDead &&
               playerStats.CurrentHealth.Value > 0;
    }

    // ==============================
    // CAPACITY VALIDATION
    // ==============================

    private bool IsValidCapacity(int capacity)
    {
        return capacity >=
                   InventoryData.DefaultCapacity +
                   InventoryData.HotbarCapacity &&
               capacity <=
                   InventoryData.MaxTotalCapacity;
    }

    // ==============================
    // SAVE VALIDATION
    // ==============================

    public bool CanSaveInventory()
    {
        if (!IsSpawned ||
            !IsOwner ||
            inventory == null ||
            synchronization == null ||
            !inventory.IsSpawned ||
            !synchronization.IsSpawned)
            return false;

        if (!HasValidConnection())
            return false;

        if (!HasValidCharacterState())
            return false;

        if (!inventory.IsInventoryLoaded.Value)
            return false;

        if (!IsValidCapacity(
            inventory.GetSyncedCapacity()))
            return false;

        if (!synchronization.CanCaptureInventory())
            return false;

        return HasValidConnection() &&
               HasValidCharacterState();
    }

    // ==============================
    // SAFE INVENTORY CAPTURE
    // ==============================

    public bool TryCaptureInventory(
        out InventorySaveData save)
    {
        save = null;

        if (!CanSaveInventory())
            return false;

        ulong revisionBefore =
            synchronization.InventoryRevision.Value;

        int capacityBefore =
            inventory.GetSyncedCapacity();

        string hashBefore =
            InventorySyncValidator.Calculate(inventory);

        if (revisionBefore == 0)
            return false;

        if (!IsValidCapacity(capacityBefore))
            return false;

        if (!InventorySyncValidator.IsValidHash(hashBefore))
            return false;

        if (synchronization.ExpectedCapacity.Value !=
            capacityBefore)
            return false;

        if (synchronization.ExpectedHash.Value.ToString() !=
            hashBefore)
            return false;

        InventorySaveData capturedInventory;

        if (IsServer)
        {
            capturedInventory =
                inventory.CaptureServerInventory();
        }
        else
        {
            capturedInventory =
                inventory.CaptureLocalInventory();
        }

        if (!InventorySerializer.ValidateSaveStructure(
            capturedInventory))
            return false;

        if (capturedInventory.backpackCapacity +
            InventoryData.HotbarCapacity != capacityBefore)
            return false;

        // Validate connection and life state again.

        if (!CanSaveInventory())
            return false;

        if (revisionBefore !=
            synchronization.InventoryRevision.Value)
            return false;

        if (capacityBefore !=
            inventory.GetSyncedCapacity())
            return false;

        string hashAfter =
            InventorySyncValidator.Calculate(inventory);

        if (hashBefore != hashAfter)
            return false;

        if (synchronization.ExpectedCapacity.Value !=
            capacityBefore)
            return false;

        if (synchronization.ExpectedHash.Value.ToString() !=
            hashAfter)
            return false;

        if (!HasValidConnection() ||
            !HasValidCharacterState())
            return false;

        save = capturedInventory;

        return true;
    }

    // ==============================
    // EXPECTED SNAPSHOT CAPTURE
    // ==============================

    public bool TryCaptureInventory(
        ulong revision,
        int capacity,
        FixedString128Bytes hash,
        out InventorySaveData save)
    {
        save = null;

        if (!CanSaveInventory())
            return false;

        if (revision == 0 ||
            !IsValidCapacity(capacity) ||
            !InventorySyncValidator.IsValidHash(
                hash.ToString()))
            return false;

        if (!synchronization.MatchesLocalSnapshot(
            revision,
            capacity,
            hash))
            return false;

        if (!TryCaptureInventory(
            out InventorySaveData capturedInventory))
            return false;

        if (!synchronization.MatchesLocalSnapshot(
            revision,
            capacity,
            hash))
            return false;

        if (capturedInventory.backpackCapacity +
            InventoryData.HotbarCapacity != capacity)
            return false;

        if (!HasValidConnection() ||
            !HasValidCharacterState())
            return false;

        save = capturedInventory;

        return true;
    }

    // ==============================
    // INVENTORY CHANGE DETECTION
    // ==============================

    public bool HasInventoryChanged(
        InventorySaveData previousSave)
    {
        if (!TryCaptureInventory(
            out InventorySaveData currentSave))
            return false;

        return !InventorySerializer.AreEqual(
            previousSave,
            currentSave
        );
    }

    // ==============================
    // SERVER SYNCHRONIZATION CHECK
    // ==============================

    public bool IsServerReadyForSave()
    {
        if (!IsServer ||
            !IsSpawned ||
            inventory == null ||
            synchronization == null ||
            !inventory.IsSpawned ||
            !synchronization.IsSpawned ||
            !inventory.IsInventoryLoaded.Value)
            return false;

        if (!HasValidConnection() ||
            !HasValidCharacterState())
            return false;

        if (!synchronization.IsServerInventoryConfirmed())
            return false;

        ulong revisionBefore =
            synchronization.InventoryRevision.Value;

        int capacityBefore =
            inventory.GetSyncedCapacity();

        string hashBefore =
            InventorySyncValidator.Calculate(inventory);

        if (revisionBefore == 0 ||
            !IsValidCapacity(capacityBefore) ||
            !InventorySyncValidator.IsValidHash(hashBefore))
            return false;

        if (synchronization.ExpectedCapacity.Value !=
            capacityBefore)
            return false;

        if (synchronization.ExpectedHash.Value.ToString() !=
            hashBefore)
            return false;

        InventorySaveData serverSave =
            inventory.CaptureServerInventory();

        if (!InventorySerializer.ValidateSaveStructure(
            serverSave))
            return false;

        if (serverSave.backpackCapacity +
            InventoryData.HotbarCapacity != capacityBefore)
            return false;

        if (!synchronization.IsServerInventoryConfirmed())
            return false;

        if (revisionBefore !=
            synchronization.InventoryRevision.Value)
            return false;

        if (capacityBefore !=
            inventory.GetSyncedCapacity())
            return false;

        string hashAfter =
            InventorySyncValidator.Calculate(inventory);

        if (hashBefore != hashAfter)
            return false;

        if (synchronization.ExpectedCapacity.Value !=
            capacityBefore)
            return false;

        if (synchronization.ExpectedHash.Value.ToString() !=
            hashAfter)
            return false;

        return HasValidConnection() &&
               HasValidCharacterState();
    }
}