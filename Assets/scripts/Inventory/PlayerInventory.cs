using UnityEngine;
using Unity.Netcode;

public class PlayerInventory : NetworkBehaviour
{
    [Header("Inventory Settings")]
    [SerializeField, Min(20)]
    private int startingCapacity = 20;

    [Header("References")]
    [SerializeField]
    private ItemDatabase database;

    private InventoryData inventory;

    private NetworkList<InventorySlotNetworkData> networkSlots;

    public NetworkList<InventorySlotNetworkData> NetworkSlots
        => networkSlots;

    public int Capacity => inventory?.Capacity ?? 0;

    private void Awake()
    {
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

        inventory = new InventoryData(startingCapacity);

        SynchronizeInventory();

        Debug.Log(
            $"[Inventory] Player {OwnerClientId} " +
            $"initialized with {Capacity} slots."
        );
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
        return inventory != null && inventory.IsFull();
    }

    // ==============================
    // AVAILABLE SPACE
    // ==============================

    public bool CanAddItem(ItemStack stack)
    {
        if (!IsServer || !IsSpawned || inventory == null)
            return false;

        if (database == null ||
            stack == null ||
            !stack.IsValid(database))
            return false;

        long availableSpace = 0;

        for (int i = 0; i < Capacity; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null)
                continue;

            if (slot.IsEmpty)
            {
                availableSpace += stack.GetMaxStack(database);
            }
            else if (slot.stack.CanStackWith(stack, database))
            {
                availableSpace += slot.stack.GetFreeSpace(database);
            }

            if (availableSpace >= stack.amount)
                return true;
        }

        return false;
    }

    // ==============================
    // ADDING & STACKING
    // ==============================

    public bool TryAddItem(ItemStack stack)
    {
        if (!CanAddItem(stack))
            return false;

        int originalAmount = stack.amount;

        ItemData data = stack.item.GetData(database);

        for (int i = 0; i < Capacity; i++)
        {
            if (stack.amount <= 0)
                break;

            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null || slot.IsEmpty)
                continue;

            if (!slot.stack.CanStackWith(stack, database))
                continue;

            slot.stack.Merge(stack, database);
        }

        if (stack.amount > 0)
        {
            int emptyIndex = inventory.FindEmptySlot();

            if (emptyIndex == -1)
                return false;

            inventory.GetSlot(emptyIndex).stack = stack;
        }

        SynchronizeInventory();

        Debug.Log(
            $"[Inventory] Player {OwnerClientId} added " +
            $"{originalAmount}x {data.itemName}."
        );

        return true;
    }

    // ==============================
    // REMOVING ITEMS
    // ==============================

    public bool TryRemoveItem(int slotIndex, int amount)
    {
        if (!IsServer || !IsSpawned || inventory == null)
            return false;

        if (amount <= 0)
            return false;

        InventorySlot slot = inventory.GetSlot(slotIndex);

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
    // SPLITTING STACKS
    // ==============================

    public bool TrySplitStack(
        int sourceIndex,
        int targetIndex,
        int amount)
    {
        if (!IsServer || !IsSpawned || inventory == null)
            return false;

        if (sourceIndex == targetIndex)
            return false;

        InventorySlot source = inventory.GetSlot(sourceIndex);
        InventorySlot target = inventory.GetSlot(targetIndex);

        if (source == null || target == null)
            return false;

        if (source.IsEmpty || !target.IsEmpty)
            return false;

        if (amount <= 0 || amount >= source.stack.amount)
            return false;

        ItemStack newStack = source.stack.Split(amount, database);

        if (newStack == null)
            return false;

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
    // MERGING STACKS
    // ==============================

    public bool TryMergeStacks(
        int sourceIndex,
        int targetIndex)
    {
        if (!IsServer || !IsSpawned || inventory == null)
            return false;

        if (sourceIndex == targetIndex)
            return false;

        InventorySlot source = inventory.GetSlot(sourceIndex);
        InventorySlot target = inventory.GetSlot(targetIndex);

        if (source == null || target == null)
            return false;

        if (source.IsEmpty || target.IsEmpty)
            return false;

        if (!target.stack.CanStackWith(source.stack, database))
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
    // MOVING & SWAPPING ITEMS
    // ==============================

    public bool TryMoveItem(
        int sourceIndex,
        int targetIndex)
    {
        if (!IsServer || !IsSpawned || inventory == null)
            return false;

        if (sourceIndex == targetIndex)
            return false;

        InventorySlot source = inventory.GetSlot(sourceIndex);
        InventorySlot target = inventory.GetSlot(targetIndex);

        if (source == null || target == null)
            return false;

        if (source.IsEmpty)
            return false;

        if (!target.IsEmpty &&
            target.stack.CanStackWith(source.stack, database))
        {
            return TryMergeStacks(sourceIndex, targetIndex);
        }

        ItemStack temporaryStack = target.stack;

        target.stack = source.stack;
        source.stack = temporaryStack;

        SynchronizeInventory();

        return true;
    }

    // ==============================
    // INVENTORY EXPANSION
    // ==============================

    public bool ExpandInventory(int additionalSlots)
    {
        if (!IsServer || !IsSpawned || inventory == null)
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
            networkSlots.RemoveAt(networkSlots.Count - 1);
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

    public InventorySlotNetworkData GetSyncedSlot(int index)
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

            ItemData data = stack.item.GetData(database);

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

    public override void OnNetworkDespawn()
    {
        if (IsServer)
            networkSlots.Clear();

        inventory = null;

        base.OnNetworkDespawn();
    }
}