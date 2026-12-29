using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

[RequireComponent(typeof(InventoryTransitionLock))]
[RequireComponent(typeof(PlayerStats))]
public partial class PlayerInventory : NetworkBehaviour
{
    [Header("Drop Settings")]
    [SerializeField, Min(1f)]
    private float maxDropHorizontalDistance = 25f;

    [SerializeField, Min(1f)]
    private float maxDropVerticalDistance = 15f;

    [SerializeField, Min(0f)]
    private float dropPickupProtection = 3f;

    [Header("References")]
    [SerializeField] private ItemDatabase database;

    private InventoryData inventory;
    private InventoryTransitionLock transitionLock;

    private bool dropInProgress;
    private bool consumableUseInProgress;
    private bool inventoryLoadInProgress;

    private double rpcTokens = 12;
    private double rpcLastTime;

    private bool ConsumeInventoryRpcToken()
    {
        double now = Time.realtimeSinceStartupAsDouble;

        rpcTokens = System.Math.Min(
            12d,
            rpcTokens +
            System.Math.Max(0d, now - rpcLastTime) * 20d
        );

        rpcLastTime = now;

        if (rpcTokens < 1d)
            return false;

        rpcTokens -= 1d;

        return true;
    }

    public NetworkVariable<bool> IsInventoryLoaded = new(
        false,
        NetworkVariableReadPermission.Owner,
        NetworkVariableWritePermission.Server
    );

    private NetworkList<InventorySlotNetworkData> networkSlots;

    public NetworkList<InventorySlotNetworkData> NetworkSlots
        => networkSlots;

    public int Capacity => inventory?.Capacity ?? 0;

    public int BackpackCapacity =>
        inventory?.BackpackCapacity ?? 0;

    public int HotbarCapacity =>
        InventoryData.HotbarCapacity;

    // ==============================
    // TRANSITION & LIFE PROTECTION
    // ==============================

    public bool CanModifyInventory =>
        IsServer &&
        IsSpawned &&
        IsInventoryLoaded.Value &&
        inventory != null &&
        database != null &&
        IsPlayerAlive() &&
        !inventoryLoadInProgress &&
        !dropInProgress &&
        !consumableUseInProgress &&
        transitionLock != null &&
        transitionLock.CanModifyInventory;

    public bool IsInventoryLocked =>
        transitionLock == null ||
        !transitionLock.CanModifyInventory;

    // ==============================
    // NETWORK LIFECYCLE
    // ==============================

    private void Awake()
    {
        transitionLock =
            GetComponent<InventoryTransitionLock>();

        networkSlots =
            new NetworkList<InventorySlotNetworkData>(
                null,
                NetworkVariableReadPermission.Owner,
                NetworkVariableWritePermission.Server
            );
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        rpcTokens = 12;
        rpcLastTime = Time.realtimeSinceStartupAsDouble;

        if (!IsInventoryLoaded.Value)
        {
            inventory = null;
            networkSlots.Clear();
        }
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer)
        {
            IsInventoryLoaded.Value = false;
            networkSlots.Clear();
        }

        inventoryLoadInProgress = false;
        dropInProgress = false;
        consumableUseInProgress = false;

        inventory = null;

        base.OnNetworkDespawn();
    }

    // ==============================
    // INVENTORY SLOTS
    // ==============================

    public InventorySlot GetSlot(int index)
    {
        if (!IsServer || inventory == null)
            return null;

        return inventory.GetSlot(index);
    }

    public int GetUsedSlots()
    {
        return inventory?.GetUsedSlots() ?? 0;
    }

    public int GetFreeSlots()
    {
        return inventory?.GetFreeSlots() ?? 0;
    }

    public bool IsFull()
    {
        return inventory != null &&
               inventory.IsFull();
    }

    // ==============================
    // HOTBAR & BACKPACK
    // ==============================

    public bool IsHotbarIndex(int index)
    {
        return inventory != null &&
               inventory.IsHotbarIndex(index);
    }

    public bool IsBackpackIndex(int index)
    {
        return inventory != null &&
               inventory.IsBackpackIndex(index);
    }

    public InventorySlot GetHotbarSlot(int localIndex)
    {
        if (!IsServer || inventory == null)
            return null;

        return inventory.GetHotbarSlot(localIndex);
    }

    public InventorySlot GetBackpackSlot(int localIndex)
    {
        if (!IsServer || inventory == null)
            return null;

        return inventory.GetBackpackSlot(localIndex);
    }

    public int GetUsedHotbarSlots()
    {
        return inventory?.GetUsedHotbarSlots() ?? 0;
    }

    public int GetUsedBackpackSlots()
    {
        return inventory?.GetUsedBackpackSlots() ?? 0;
    }

    public int GetFreeHotbarSlots()
    {
        return inventory?.GetFreeHotbarSlots() ?? 0;
    }

    public int GetFreeBackpackSlots()
    {
        return inventory?.GetFreeBackpackSlots() ?? 0;
    }

    public bool IsHotbarFull()
    {
        return inventory != null &&
               inventory.IsHotbarFull();
    }

    public bool IsBackpackFull()
    {
        return inventory != null &&
               inventory.IsBackpackFull();
    }

    // ==============================
    // PLAYER VALIDATION
    // ==============================

    private bool IsPlayerAlive()
    {
        PlayerStats stats = GetComponent<PlayerStats>();

        return stats != null &&
               stats.IsSpawned &&
               stats.IsInitialized.Value &&
               stats.IsAlive &&
               stats.CurrentHealth.Value > 0;
    }

    private bool CanProcessInventoryRpc(ulong senderId)
    {
        var manager = NetworkManager.Singleton;

        return IsServer &&
               IsSpawned &&
               manager != null &&
               manager.IsListening &&
               !manager.ShutdownInProgress &&
               senderId == OwnerClientId &&
               manager.ConnectedClients.ContainsKey(senderId) &&
               ConsumeInventoryRpcToken() &&
               CanModifyInventory &&
               IsPlayerAlive();
    }

    // ==============================
    // MOVE ITEM RPC
    // ==============================

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    public void RequestMoveItemRpc(
        int sourceIndex,
        int targetIndex,
        InventorySlotNetworkData expectedSource,
        InventorySlotNetworkData expectedTarget,
        RpcParams rpcParams = default)
    {
        if (!CanProcessInventoryRpc(
            rpcParams.Receive.SenderClientId))
            return;

        if (sourceIndex == targetIndex)
            return;

        if (!inventory.IsValidIndex(sourceIndex) ||
            !inventory.IsValidIndex(targetIndex))
            return;

        InventorySlotNetworkData currentSource =
            InventorySlotNetworkData.FromSlot(
                inventory.GetSlot(sourceIndex)
            );

        InventorySlotNetworkData currentTarget =
            InventorySlotNetworkData.FromSlot(
                inventory.GetSlot(targetIndex)
            );

        if (!currentSource.Equals(expectedSource) ||
            !currentTarget.Equals(expectedTarget))
            return;

        TryMoveItem(sourceIndex, targetIndex);
    }

    // ==============================
    // SPLIT STACK RPC
    // ==============================

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    public void RequestSplitStackRpc(
        int sourceIndex,
        int targetIndex,
        int amount,
        InventorySlotNetworkData expectedSource,
        RpcParams rpcParams = default)
    {
        if (!CanProcessInventoryRpc(
            rpcParams.Receive.SenderClientId))
            return;

        if (sourceIndex == targetIndex)
            return;

        if (!inventory.IsValidIndex(sourceIndex) ||
            !inventory.IsValidIndex(targetIndex))
            return;

        InventorySlot source =
            inventory.GetSlot(sourceIndex);

        InventorySlot target =
            inventory.GetSlot(targetIndex);

        if (source == null || source.IsEmpty)
            return;

        if (target == null || !target.IsEmpty)
            return;

        InventorySlotNetworkData currentSource =
            InventorySlotNetworkData.FromSlot(source);

        if (!currentSource.Equals(expectedSource))
            return;

        if (amount <= 0 ||
            amount >= source.stack.amount)
            return;

        TrySplitStack(sourceIndex, targetIndex, amount);
    }

    // ==============================
    // ADD ITEM VALIDATION
    // ==============================

    public bool CanAddItem(ItemStack stack)
    {
        return CanAddItemInternal(stack, null);
    }

    private bool CanAddItemInternal(
        ItemStack stack,
        WorldItem sourceWorldItem)
    {
        if (!CanModifyInventory)
            return false;

        if (stack == null ||
            !stack.IsValid(database))
            return false;

        if (!InventoryDuplicateGuard.IsInstanceAvailable(
            stack.item.instanceId,
            sourceWorldItem))
            return false;

        long availableSpace = 0;

        for (int i = 0; i < Capacity; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null)
                continue;

            if (slot.IsEmpty)
            {
                availableSpace +=
                    stack.GetMaxStack(database);
            }
            else if (slot.stack.CanStackWith(
                stack, database))
            {
                availableSpace +=
                    slot.stack.GetFreeSpace(database);
            }

            if (availableSpace >= stack.amount)
                return true;
        }

        return false;
    }

    // ==============================
    // PICKUP VALIDATION
    // ==============================

    public bool CanReceivePickup(ItemStack stack)
    {
        if (!CanModifyInventory)
            return false;

        if (stack == null ||
            !stack.IsValid(database))
            return false;

        if (!IsPlayerAlive())
            return false;

        if (ContainsInstance(stack.item.instanceId))
            return false;

        return true;
    }

    public int GetAvailableItemSpace(ItemStack stack)
    {
        if (!CanReceivePickup(stack))
            return 0;

        long availableSpace = 0;

        int maxStack = stack.GetMaxStack(database);

        for (int i = 0; i < Capacity; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null)
                continue;

            if (slot.IsEmpty)
            {
                availableSpace += maxStack;
            }
            else if (slot.stack.CanStackWith(
                stack, database))
            {
                availableSpace +=
                    slot.stack.GetFreeSpace(database);
            }

            if (availableSpace >= int.MaxValue)
                return int.MaxValue;
        }

        return (int)availableSpace;
    }

    // ==============================
    // PARTIAL ITEM PICKUP
    // ==============================

    public int TryAddItemPartial(ItemStack stack)
    {
        return TryAddItemPartialInternal(stack, null);
    }

    public int TryAddReservedWorldItem(
        WorldItem sourceWorldItem)
    {
        if (sourceWorldItem == null ||
            !sourceWorldItem.IsReservedBy(OwnerClientId))
            return 0;

        return TryAddItemPartialInternal(
            sourceWorldItem.GetStack(),
            sourceWorldItem
        );
    }

    private int TryAddItemPartialInternal(
        ItemStack stack,
        WorldItem sourceWorldItem)
    {
        if (!CanReceivePickup(stack))
            return 0;

        if (!InventoryDuplicateGuard.IsInstanceAvailable(
            stack.item.instanceId,
            sourceWorldItem))
            return 0;

        int availableSpace =
            GetAvailableItemSpace(stack);

        if (availableSpace <= 0)
            return 0;

        int amountToAdd = Mathf.Min(
            stack.amount,
            availableSpace
        );

        if (amountToAdd <= 0)
            return 0;

        ItemStack incomingStack =
            CloneStack(stack, amountToAdd);

        if (amountToAdd < stack.amount)
        {
            incomingStack.item.instanceId =
                System.Guid.NewGuid().ToString("D");
        }

        if (!incomingStack.IsValid(database))
            return 0;

        if (!TryAddItemInternal(
            incomingStack,
            sourceWorldItem))
            return 0;

        return amountToAdd;
    }

    // ==============================
    // ADD ITEMS
    // ==============================

    public bool TryAddItem(ItemStack stack)
    {
        return TryAddItemInternal(stack, null);
    }

    private bool TryAddItemInternal(
        ItemStack stack,
        WorldItem sourceWorldItem)
    {
        if (!CanAddItemInternal(stack, sourceWorldItem))
            return false;

        int remainingAmount = stack.amount;

        var changes =
            new Dictionary<int, ItemStack>();

        // 1. Merge into existing hotbar stacks.

        PlanMergeIntoRange(
            stack,
            ref remainingAmount,
            0,
            HotbarCapacity,
            changes
        );

        // 2. Find an empty hotbar slot.

        PlanEmptySlot(
            stack,
            ref remainingAmount,
            inventory.FindEmptyHotbarSlot(),
            changes
        );

        // 3. Merge into backpack stacks.

        PlanMergeIntoRange(
            stack,
            ref remainingAmount,
            InventoryData.BackpackStartIndex,
            Capacity,
            changes
        );

        // 4. Find an empty backpack slot.

        PlanEmptySlot(
            stack,
            ref remainingAmount,
            inventory.FindEmptyBackpackSlot(),
            changes
        );

        if (remainingAmount != 0)
            return false;

        foreach (var change in changes)
        {
            if (!inventory.IsValidIndex(change.Key))
                return false;

            if (inventory.GetSlot(change.Key) == null)
                return false;

            if (change.Value == null ||
                !change.Value.IsValid(database))
                return false;
        }

        if (!CanModifyInventory)
            return false;

        foreach (var change in changes)
        {
            inventory.GetSlot(change.Key).stack =
                change.Value;
        }

        SynchronizeInventory();

        Debug.Log(
            $"[Inventory] Player {OwnerClientId} " +
            $"added {stack.amount}x {stack.item.itemId}."
        );

        return true;
    }

    // ==============================
    // PLAN MERGING
    // ==============================

    private void PlanMergeIntoRange(
        ItemStack incomingStack,
        ref int remainingAmount,
        int startIndex,
        int endIndex,
        Dictionary<int, ItemStack> changes)
    {
        endIndex = Mathf.Min(endIndex, Capacity);

        for (int i = startIndex; i < endIndex; i++)
        {
            if (remainingAmount <= 0)
                break;

            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null || slot.IsEmpty)
                continue;

            if (!slot.stack.CanStackWith(
                incomingStack, database))
                continue;

            int transferred = Mathf.Min(
                remainingAmount,
                slot.stack.GetFreeSpace(database)
            );

            if (transferred <= 0)
                continue;

            ItemStack replacement = CloneStack(
                slot.stack,
                slot.stack.amount + transferred
            );

            changes[i] = replacement;

            remainingAmount -= transferred;
        }
    }

    private void PlanEmptySlot(
        ItemStack incomingStack,
        ref int remainingAmount,
        int slotIndex,
        Dictionary<int, ItemStack> changes)
    {
        if (remainingAmount <= 0 || slotIndex < 0)
            return;

        InventorySlot slot =
            inventory.GetSlot(slotIndex);

        if (slot == null || !slot.IsEmpty)
            return;

        changes[slotIndex] = CloneStack(
            incomingStack,
            remainingAmount
        );

        remainingAmount = 0;
    }

private ItemStack CloneStack(
    ItemStack source,
    int amount)
{
    ItemInstance clonedItem = new ItemInstance
    {
        instanceId = source.item.instanceId,
        itemId = source.item.itemId,
        rarity = source.item.rarity,
        upgradeLevel = source.item.upgradeLevel,
        quality = source.item.quality
    };

    return new ItemStack(clonedItem, amount);
}

    // ==============================
    // REMOVE ITEMS
    // ==============================

    public bool TryRemoveItem(
        int slotIndex,
        int amount)
    {
        if (!CanModifyInventory)
            return false;

        if (amount <= 0)
            return false;

        InventorySlot slot =
            inventory.GetSlot(slotIndex);

        if (slot == null || slot.IsEmpty)
            return false;

        if (amount > slot.stack.amount)
            return false;

        slot.stack.amount -= amount;

        if (slot.stack.amount <= 0)
            slot.Clear();

        SynchronizeInventory();

        return true;
    }

    // ==============================
    // SPLIT STACKS
    // ==============================

    public bool TrySplitStack(
        int sourceIndex,
        int targetIndex,
        int amount)
    {
        if (!CanModifyInventory)
            return false;

        if (sourceIndex == targetIndex)
            return false;

        InventorySlot source =
            inventory.GetSlot(sourceIndex);

        InventorySlot target =
            inventory.GetSlot(targetIndex);

        if (source == null || target == null)
            return false;

        if (source.IsEmpty || !target.IsEmpty)
            return false;

        if (amount <= 0 ||
            amount >= source.stack.amount)
            return false;

        ItemStack newStack =
            source.stack.Split(amount, database);

        if (newStack == null)
            return false;

        if (!InventoryDuplicateGuard.IsInstanceAvailable(
            newStack.item.instanceId))
        {
            source.stack.amount += newStack.amount;
            return false;
        }

        target.stack = newStack;

        SynchronizeInventory();

        Debug.Log(
            $"[Inventory] Split {amount} item(s) " +
            $"from slot {sourceIndex + 1} " +
            $"to slot {targetIndex + 1}."
        );

        return true;
    }

    // ==============================
    // MERGE STACKS
    // ==============================

    public bool TryMergeStacks(
        int sourceIndex,
        int targetIndex)
    {
        if (!CanModifyInventory)
            return false;

        if (sourceIndex == targetIndex)
            return false;

        InventorySlot source =
            inventory.GetSlot(sourceIndex);

        InventorySlot target =
            inventory.GetSlot(targetIndex);

        if (source == null || target == null)
            return false;

        if (source.IsEmpty || target.IsEmpty)
            return false;

        if (!target.stack.CanStackWith(
            source.stack, database))
            return false;

        if (target.stack.GetFreeSpace(database) <= 0)
            return false;

        target.stack.Merge(source.stack, database);

        if (source.stack.amount <= 0)
            source.Clear();

        SynchronizeInventory();

        Debug.Log(
            $"[Inventory] Merged slot {sourceIndex + 1} " +
            $"with slot {targetIndex + 1}."
        );

        return true;
    }

    // ==============================
    // MOVE & SWAP ITEMS
    // ==============================

    public bool TryMoveItem(
        int sourceIndex,
        int targetIndex)
    {
        if (!CanModifyInventory)
            return false;

        if (sourceIndex == targetIndex)
            return false;

        InventorySlot source =
            inventory.GetSlot(sourceIndex);

        InventorySlot target =
            inventory.GetSlot(targetIndex);

        if (source == null || target == null)
            return false;

        if (source.IsEmpty)
            return false;

        if (!target.IsEmpty &&
            target.stack.CanStackWith(
                source.stack, database))
        {
            return TryMergeStacks(
                sourceIndex,
                targetIndex
            );
        }

        ItemStack temporaryStack = target.stack;

        target.stack = source.stack;
        source.stack = temporaryStack;

        SynchronizeInventory();

        return true;
    }

    // ==============================
    // EXPAND INVENTORY
    // ==============================

    public bool ExpandInventory(int additionalSlots)
    {
        if (!CanModifyInventory)
            return false;

        if (!inventory.ExpandCapacity(additionalSlots))
            return false;

        SynchronizeInventory();

        Debug.Log(
            $"[Inventory] Player {OwnerClientId} " +
            $"capacity increased to {Capacity}."
        );

        return true;
    }

    // ==============================
    // NETWORK SYNCHRONIZATION
    // ==============================

    private void SynchronizeInventory()
    {
        if (!IsServer || inventory == null)
            return;

        while (networkSlots.Count < inventory.Capacity)
        {
            networkSlots.Add(default);
        }

        while (networkSlots.Count > inventory.Capacity)
        {
            networkSlots.RemoveAt(
                networkSlots.Count - 1
            );
        }

        for (int i = 0; i < inventory.Capacity; i++)
        {
            InventorySlotNetworkData data =
                InventorySlotNetworkData.FromSlot(
                    inventory.GetSlot(i)
                );

            if (!networkSlots[i].Equals(data))
            {
                networkSlots[i] = data;
            }
        }
    }

    // ==============================
    // CLIENT INVENTORY DATA
    // ==============================

    public int GetSyncedCapacity()
    {
        return networkSlots?.Count ?? 0;
    }

    public InventorySlotNetworkData GetSyncedSlot(
        int index)
    {
        if (networkSlots == null ||
            index < 0 ||
            index >= networkSlots.Count)
            return default;

        return networkSlots[index];
    }

    public int GetSyncedUsedSlots()
    {
        if (networkSlots == null)
            return 0;

        int usedSlots = 0;

        foreach (var slot in networkSlots)
        {
            if (!slot.IsEmpty)
                usedSlots++;
        }

        return usedSlots;
    }

    // ==============================
    // SYNCED HOTBAR & BACKPACK
    // ==============================

    public int GetSyncedHotbarCapacity()
    {
        return Mathf.Min(
            InventoryData.HotbarCapacity,
            GetSyncedCapacity()
        );
    }

    public int GetSyncedBackpackCapacity()
    {
        return Mathf.Max(
            0,
            GetSyncedCapacity() -
            InventoryData.HotbarCapacity
        );
    }

    public bool IsSyncedHotbarIndex(int index)
    {
        return index >= 0 &&
               index < GetSyncedHotbarCapacity();
    }

    public bool IsSyncedBackpackIndex(int index)
    {
        return index >= InventoryData.BackpackStartIndex &&
               index < GetSyncedCapacity();
    }

    public int GetSyncedHotbarIndex(int localIndex)
    {
        if (!IsSyncedHotbarIndex(localIndex))
            return -1;

        return localIndex;
    }

    public int GetSyncedBackpackIndex(int localIndex)
    {
        if (localIndex < 0 ||
            localIndex >= GetSyncedBackpackCapacity())
            return -1;

        return InventoryData.BackpackStartIndex +
               localIndex;
    }

    public InventorySlotNetworkData GetSyncedHotbarSlot(
        int localIndex)
    {
        int index = GetSyncedHotbarIndex(localIndex);

        if (index == -1)
            return default;

        return GetSyncedSlot(index);
    }

    public InventorySlotNetworkData GetSyncedBackpackSlot(
        int localIndex)
    {
        int index = GetSyncedBackpackIndex(localIndex);

        if (index == -1)
            return default;

        return GetSyncedSlot(index);
    }

    // ==============================
    // SYNCED SLOT COUNTS
    // ==============================

    public int GetSyncedUsedHotbarSlots()
    {
        return CountSyncedUsedSlots(
            0,
            GetSyncedHotbarCapacity()
        );
    }

    public int GetSyncedUsedBackpackSlots()
    {
        return CountSyncedUsedSlots(
            InventoryData.BackpackStartIndex,
            GetSyncedCapacity()
        );
    }

    private int CountSyncedUsedSlots(
        int startIndex,
        int endIndex)
    {
        if (networkSlots == null)
            return 0;

        int usedSlots = 0;

        endIndex = Mathf.Min(
            endIndex,
            networkSlots.Count
        );

        for (int i = startIndex; i < endIndex; i++)
        {
            if (!networkSlots[i].IsEmpty)
                usedSlots++;
        }

        return usedSlots;
    }

    public int GetSyncedFreeHotbarSlots()
    {
        return GetSyncedHotbarCapacity() -
               GetSyncedUsedHotbarSlots();
    }

    public int GetSyncedFreeBackpackSlots()
    {
        return GetSyncedBackpackCapacity() -
               GetSyncedUsedBackpackSlots();
    }

    public bool IsSyncedHotbarFull()
    {
        return GetSyncedHotbarCapacity() > 0 &&
               GetSyncedFreeHotbarSlots() == 0;
    }

    public bool IsSyncedBackpackFull()
    {
        return GetSyncedBackpackCapacity() > 0 &&
               GetSyncedFreeBackpackSlots() == 0;
    }

    // ==============================
    // DEBUG
    // ==============================

    public void DisplayInventory()
    {
        if (!IsServer || inventory == null)
            return;

        Debug.Log(
            $"===== INVENTORY PLAYER {OwnerClientId} =====\n" +
            $"Used slots: {GetUsedSlots()}/{Capacity}"
        );

        for (int i = 0; i < Capacity; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null || slot.IsEmpty)
            {
                Debug.Log($"Slot {i + 1}: Empty");
                continue;
            }

            ItemStack stack = slot.stack;

            ItemData data =
                stack.item.GetData(database);

            string itemName = data != null
                ? data.itemName
                : stack.item.itemId;

            Debug.Log(
                $"Slot {i + 1}: " +
                $"{itemName} x{stack.amount} | " +
                $"{stack.item.rarity} | " +
                $"+{stack.item.upgradeLevel}"
            );
        }
    }

    // ==============================
    // INVENTORY SAVE CAPTURE
    // ==============================

    public InventorySaveData CaptureServerInventory()
    {
        // Saving must remain possible during
        // a scene transition.

        if (!IsServer ||
            !IsSpawned ||
            !IsInventoryLoaded.Value ||
            inventoryLoadInProgress ||
            inventory == null ||
            database == null ||
            dropInProgress ||
            consumableUseInProgress)
            return null;

        return InventorySerializer.Capture(
            inventory,
            database
        );
    }

    public InventorySaveData CaptureLocalInventory()
    {
        if (!IsOwner ||
            !IsSpawned ||
            !IsInventoryLoaded.Value ||
            database == null)
            return null;

        if (IsServer)
            return CaptureServerInventory();

        return InventorySerializer.CaptureSynced(
            this,
            database
        );
    }

    // ==============================
    // INVENTORY LOADING
    // ==============================

    public bool LoadServerInventory(
        InventorySaveData save)
    {
        if (!IsServer ||
            !IsSpawned ||
            database == null ||
            IsInventoryLoaded.Value ||
            inventoryLoadInProgress ||
            dropInProgress ||
            consumableUseInProgress)
            return false;

        inventoryLoadInProgress = true;

        try
        {
            if (!InventoryLoader.TryLoad(
                save,
                database,
                out InventoryData loadedInventory))
            {
                Debug.LogError(
                    "[Inventory] Failed to load inventory!"
                );

                return false;
            }

            if (!InventoryDuplicateGuard.ValidateLoadedInventory(
                loadedInventory,
                database))
                return false;

            inventory = loadedInventory;

            SynchronizeInventory();

            IsInventoryLoaded.Value = true;

            Debug.Log(
                $"[Inventory] Player {OwnerClientId} loaded. " +
                $"Used slots: {GetUsedSlots()}/{Capacity}"
            );

            return true;
        }
        finally
        {
            inventoryLoadInProgress = false;
        }
    }

    // ==============================
    // DROP ITEM RPC
    // ==============================

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    public void RequestDropItemRpc(
        int slotIndex,
        int amount,
        Vector2 dropPosition,
        InventorySlotNetworkData expectedSource,
        RpcParams rpcParams = default)
    {
        if (!CanProcessInventoryRpc(
            rpcParams.Receive.SenderClientId))
            return;

        if (!inventory.IsValidIndex(slotIndex))
            return;

        InventorySlot slot =
            inventory.GetSlot(slotIndex);

        if (slot == null || slot.IsEmpty)
            return;

        InventorySlotNetworkData currentSource =
            InventorySlotNetworkData.FromSlot(slot);

        if (!currentSource.Equals(expectedSource))
            return;

        TryDropItem(
            slotIndex,
            amount,
            dropPosition
        );
    }

    // ==============================
    // DROP ITEMS
    // ==============================

    public bool TryDropItem(
        int slotIndex,
        int amount,
        Vector2 dropPosition)
    {
        if (!CanModifyInventory)
            return false;

        if (!IsPlayerAlive())
            return false;

        if (!inventory.IsValidIndex(slotIndex))
            return false;

        InventorySlot slot =
            inventory.GetSlot(slotIndex);

        if (slot == null || slot.IsEmpty)
            return false;

        ItemStack originalStack = slot.stack;

        if (!originalStack.IsValid(database))
            return false;

        if (amount <= 0 ||
            amount > originalStack.amount)
            return false;

        if (!IsValidDropPosition(dropPosition))
            return false;

        WorldItemSpawner spawner =
            FindWorldItemSpawner();

        if (spawner == null)
        {
            Debug.LogWarning(
                "[Inventory] WorldItemSpawner not found!"
            );

            return false;
        }

        bool droppingEntireStack =
            amount == originalStack.amount;

        ItemInstance droppedInstance =
            new ItemInstance
            {
                instanceId = droppingEntireStack
                    ? originalStack.item.instanceId
                    : System.Guid.NewGuid().ToString("D"),

                itemId = originalStack.item.itemId,
                rarity = originalStack.item.rarity,
                upgradeLevel =
    originalStack.item.upgradeLevel,

quality =
    originalStack.item.quality
            };

        ItemStack droppedStack =
            new ItemStack(droppedInstance, amount);

        if (!droppedStack.IsValid(database))
            return false;

        int originalAmount = originalStack.amount;

        dropInProgress = true;

        try
        {
            if (droppingEntireStack)
            {
                slot.Clear();
            }
            else
            {
                originalStack.amount -= amount;
            }

            WorldItem worldItem =
                spawner.SpawnDroppedItem(
                    droppedStack,
                    new Vector3(
                        dropPosition.x,
                        dropPosition.y,
                        0f
                    ),
                    OwnerClientId,
                    dropPickupProtection
                );

            if (worldItem == null)
            {
                originalStack.amount = originalAmount;
                slot.stack = originalStack;

                SynchronizeInventory();

                return false;
            }

            SynchronizeInventory();

            Debug.Log(
                $"[Inventory] Player {OwnerClientId} " +
                $"dropped {amount}x {droppedInstance.itemId} " +
                $"at {dropPosition}."
            );

            return true;
        }
        finally
        {
            dropInProgress = false;
        }
    }

    // ==============================
    // DROP POSITION VALIDATION
    // ==============================

    private bool IsValidDropPosition(Vector2 position)
    {
        if (float.IsNaN(position.x) ||
            float.IsNaN(position.y) ||
            float.IsInfinity(position.x) ||
            float.IsInfinity(position.y))
            return false;

        Vector2 playerPosition = transform.position;

        float horizontalDistance =
            Mathf.Abs(position.x - playerPosition.x);

        float verticalDistance =
            Mathf.Abs(position.y - playerPosition.y);

        if (horizontalDistance >
            maxDropHorizontalDistance)
            return false;

        if (verticalDistance >
            maxDropVerticalDistance)
            return false;

        return true;
    }

    private WorldItemSpawner FindWorldItemSpawner()
    {
        WorldItemSpawner[] spawners =
            FindObjectsByType<WorldItemSpawner>(
                FindObjectsSortMode.None
            );

        UnityEngine.SceneManagement.Scene activeScene =
            UnityEngine.SceneManagement.SceneManager
                .GetActiveScene();

        foreach (WorldItemSpawner spawner in spawners)
        {
            if (spawner.gameObject.scene == activeScene)
                return spawner;
        }

        return null;
    }

    // ==============================
    // DUPLICATE INSTANCE VALIDATION
    // ==============================

    private bool ContainsInstance(string instanceId)
    {
        if (inventory == null ||
            string.IsNullOrEmpty(instanceId))
            return false;

        for (int i = 0; i < Capacity; i++)
        {
            InventorySlot slot =
                inventory.GetSlot(i);

            if (slot == null || slot.IsEmpty)
                continue;

            if (string.Equals(
                slot.stack.item.instanceId,
                instanceId,
                System.StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // ==============================
    // CONSUMABLE RPC
    // ==============================

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    public void RequestUseConsumableRpc(
        int slotIndex,
        InventorySlotNetworkData expectedSource,
        RpcParams rpcParams = default)
    {
        if (!CanProcessInventoryRpc(
            rpcParams.Receive.SenderClientId))
            return;

        if (!inventory.IsValidIndex(slotIndex))
            return;

        InventorySlot slot =
            inventory.GetSlot(slotIndex);

        if (slot == null || slot.IsEmpty)
            return;

        InventorySlotNetworkData currentSource =
            InventorySlotNetworkData.FromSlot(slot);

        if (!currentSource.Equals(expectedSource))
            return;

        TryUseConsumable(slotIndex);
    }

    // ==============================
    // USE CONSUMABLE
    // ==============================

    public bool TryUseConsumable(int slotIndex)
    {
        if (!CanModifyInventory)
            return false;

        PlayerStats stats =
            GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive)
            return false;

        if (!inventory.IsValidIndex(slotIndex))
            return false;

        InventorySlot slot =
            inventory.GetSlot(slotIndex);

        if (slot == null || slot.IsEmpty)
            return false;

        ItemStack stack = slot.stack;

        if (!stack.IsValid(database))
            return false;

        ItemData itemData =
            stack.item.GetData(database);

        if (itemData == null ||
            itemData.itemType != ItemType.Consumable)
            return false;

        ConsumableData consumable =
            itemData as ConsumableData;

        if (consumable == null)
            return false;

        if (!TryGetConsumableLocation(
            out bool isInDungeon))
            return false;

        if (!consumable.CanUse(isInDungeon))
            return false;

        consumableUseInProgress = true;

        try
        {
            bool applied =
                ConsumableEffectExecutor.TryApply(
                    consumable,
                    stats,
                    isInDungeon
                );

            if (!applied)
                return false;

            stack.amount--;

            if (stack.amount <= 0)
                slot.Clear();

            SynchronizeInventory();

            Debug.Log(
                $"[Inventory] Player {OwnerClientId} " +
                $"used {consumable.itemName}."
            );

            return true;
        }
        finally
        {
            consumableUseInProgress = false;
        }
    }

    // ==============================
    // CONSUMABLE LOCATION
    // ==============================

    private bool TryGetConsumableLocation(
        out bool isInDungeon)
    {
        isInDungeon = false;

        string sceneName =
            UnityEngine.SceneManagement.SceneManager
                .GetActiveScene().name;

        switch (sceneName)
        {
            case "MapaHUB":
            case "City":
                isInDungeon = false;
                return true;

            case "DungeonMap":
            case "EncounterMap":
                isInDungeon = true;
                return true;

            default:
                return false;
        }
    }
    public bool TryConvertEssence(
    EssenceData essence,
    ItemQuality quality,
    int quantity = 1)
{
    if (!CanModifyInventory ||
        essence == null ||
        !essence.IsValidEssence() ||
        !ItemInstance.IsValidQuality(quality) ||
        quantity < 1 ||
        quantity > 100)
        return false;

    ItemData material = essence.SourceMaterial;

    if (database.GetItem(essence.itemId) != essence ||
        database.GetItem(material.itemId) != material)
        return false;

    int requiredAmount =
        essence.RequiredMaterialAmount * quantity;

    int remainingMaterials = requiredAmount;

    ItemStack[] plannedSlots =
        new ItemStack[Capacity];

    for (int i = 0; i < Capacity; i++)
    {
        InventorySlot slot = inventory.GetSlot(i);

        if (slot == null)
            return false;

        if (slot.IsEmpty)
            continue;

        if (!slot.stack.IsValid(database))
            return false;

        plannedSlots[i] = CloneStack(
            slot.stack,
            slot.stack.amount
        );
    }

    // Consume matching materials in the planned inventory.

    for (int i = 0; i < plannedSlots.Length; i++)
    {
        if (remainingMaterials <= 0)
            break;

        ItemStack stack = plannedSlots[i];

        if (stack == null)
            continue;

        if (stack.item.itemId != material.itemId ||
            stack.item.quality != quality)
            continue;

        int removed = Mathf.Min(
            remainingMaterials,
            stack.amount
        );

        stack.amount -= removed;
        remainingMaterials -= removed;

        if (stack.amount <= 0)
            plannedSlots[i] = null;
    }

    if (remainingMaterials > 0)
        return false;

    // Create output essence.

    ItemInstance outputItem =
        ItemInstance.Create(essence, quality);

    if (outputItem == null ||
        !outputItem.IsValid(database))
        return false;

    int remainingEssences = quantity;

    // Merge into matching essence stacks.

    for (int i = 0; i < plannedSlots.Length; i++)
    {
        if (remainingEssences <= 0)
            break;

        ItemStack stack = plannedSlots[i];

        if (stack == null)
            continue;

        if (stack.item.itemId != essence.itemId ||
            stack.item.quality != quality ||
            stack.item.rarity != outputItem.rarity ||
            stack.item.upgradeLevel != 0)
            continue;

        int transferred = Mathf.Min(
            remainingEssences,
            stack.GetFreeSpace(database)
        );

        stack.amount += transferred;
        remainingEssences -= transferred;
    }

    // Place remaining essences in empty slots.

    for (int i = 0; i < plannedSlots.Length; i++)
    {
        if (remainingEssences <= 0)
            break;

        if (plannedSlots[i] != null)
            continue;

        int amount = Mathf.Min(
            remainingEssences,
            essence.StackLimit
        );

        ItemInstance newInstance =
            ItemInstance.Create(essence, quality);

        if (newInstance == null ||
            !InventoryDuplicateGuard.IsInstanceAvailable(
                newInstance.instanceId))
            return false;

        plannedSlots[i] = new ItemStack(
            newInstance,
            amount
        );

        remainingEssences -= amount;
    }

    if (remainingEssences > 0)
        return false;

    // Final validation.

    HashSet<string> instanceIds =
        new HashSet<string>(
            System.StringComparer.OrdinalIgnoreCase
        );

    foreach (ItemStack stack in plannedSlots)
    {
        if (stack == null)
            continue;

        if (!stack.IsValid(database))
            return false;

        if (!instanceIds.Add(stack.item.instanceId))
            return false;
    }

    if (!CanModifyInventory)
        return false;

    // Commit the entire operation.

    for (int i = 0; i < plannedSlots.Length; i++)
    {
        inventory.GetSlot(i).stack =
            plannedSlots[i];
    }

    SynchronizeInventory();

    Debug.Log(
        $"[Crafting] Player {OwnerClientId} converted " +
        $"{requiredAmount}x {material.itemName} " +
        $"+{(int)quality} into " +
        $"{quantity}x {essence.itemName}."
    );

    return true;
}
}