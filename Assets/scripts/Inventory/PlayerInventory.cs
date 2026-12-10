using UnityEngine;
using Unity.Netcode;

public class PlayerInventory : NetworkBehaviour
{
    [Header("Inventory Settings")]
    [SerializeField, Min(20)]
    private int startingCapacity = 20;
[Header("Drop Settings")]
[SerializeField, Min(1f)]
private float maxDropHorizontalDistance = 25f;

[SerializeField, Min(1f)]
private float maxDropVerticalDistance = 15f;

[SerializeField, Min(0f)]
private float dropPickupProtection = 3f;

private bool dropInProgress;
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
[Rpc(SendTo.Server)]
public void RequestMoveItemRpc(
    int sourceIndex,
    int targetIndex,
    InventorySlotNetworkData expectedSource,
    InventorySlotNetworkData expectedTarget,
    RpcParams rpcParams = default)
{
    if (!IsServer || !IsSpawned)
        return;

    if (rpcParams.Receive.SenderClientId != OwnerClientId)
        return;

    if (inventory == null)
        return;

    PlayerStats stats = GetComponent<PlayerStats>();

    if (stats == null ||
        !stats.IsInitialized.Value ||
        !stats.IsAlive)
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

[Rpc(SendTo.Server)]
public void RequestSplitStackRpc(
    int sourceIndex,
    int targetIndex,
    int amount,
    InventorySlotNetworkData expectedSource,
    RpcParams rpcParams = default)
{
    if (!IsServer || !IsSpawned)
        return;

    if (rpcParams.Receive.SenderClientId != OwnerClientId)
        return;

    if (inventory == null)
        return;

    PlayerStats stats = GetComponent<PlayerStats>();

    if (stats == null ||
        !stats.IsInitialized.Value ||
        !stats.IsAlive)
        return;

    if (sourceIndex == targetIndex)
        return;

    if (!inventory.IsValidIndex(sourceIndex) ||
        !inventory.IsValidIndex(targetIndex))
        return;

    InventorySlot source = inventory.GetSlot(sourceIndex);
    InventorySlot target = inventory.GetSlot(targetIndex);

    if (source == null || source.IsEmpty)
        return;

    if (target == null || !target.IsEmpty)
        return;

    InventorySlotNetworkData currentSource =
        InventorySlotNetworkData.FromSlot(source);

    if (!currentSource.Equals(expectedSource))
        return;

    if (amount <= 0 || amount >= source.stack.amount)
        return;

    TrySplitStack(sourceIndex, targetIndex, amount);
}
    public bool CanAddItem(ItemStack stack)
    {
        if (!IsServer || !IsSpawned || inventory == null)
            return false;

        if (database == null ||
            stack == null ||
            !stack.IsValid(database))
            return false;

if (ContainsInstance(stack.item.instanceId))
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
    // ==============================
// DROPPING ITEMS
// ==============================

[Rpc(SendTo.Server)]
public void RequestDropItemRpc(
    int slotIndex,
    int amount,
    Vector2 dropPosition,
    InventorySlotNetworkData expectedSource,
    RpcParams rpcParams = default)
{
    if (!IsServer || !IsSpawned)
        return;

    if (rpcParams.Receive.SenderClientId != OwnerClientId)
        return;

    if (inventory == null ||
        !inventory.IsValidIndex(slotIndex))
        return;

    InventorySlot slot = inventory.GetSlot(slotIndex);

    if (slot == null || slot.IsEmpty)
        return;

    InventorySlotNetworkData currentSource =
        InventorySlotNetworkData.FromSlot(slot);

    if (!currentSource.Equals(expectedSource))
        return;

    TryDropItem(slotIndex, amount, dropPosition);
}

public bool TryDropItem(
    int slotIndex,
    int amount,
    Vector2 dropPosition)
{
    if (!IsServer ||
        !IsSpawned ||
        inventory == null ||
        database == null ||
        dropInProgress)
        return false;

    PlayerStats stats = GetComponent<PlayerStats>();

    if (stats == null ||
        !stats.IsInitialized.Value ||
        !stats.IsAlive)
        return false;

    if (!inventory.IsValidIndex(slotIndex))
        return false;

    InventorySlot slot = inventory.GetSlot(slotIndex);

    if (slot == null || slot.IsEmpty)
        return false;

    ItemStack originalStack = slot.stack;

    if (!originalStack.IsValid(database))
        return false;

    if (amount <= 0 || amount > originalStack.amount)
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

    ItemInstance droppedInstance = new ItemInstance
    {
        instanceId = droppingEntireStack
            ? originalStack.item.instanceId
            : System.Guid.NewGuid().ToString("D"),

        itemId = originalStack.item.itemId,
        rarity = originalStack.item.rarity,
        upgradeLevel = originalStack.item.upgradeLevel
    };

    ItemStack droppedStack =
        new ItemStack(droppedInstance, amount);

    if (!droppedStack.IsValid(database))
        return false;

    int originalAmount = originalStack.amount;

    dropInProgress = true;

    try
    {
        // Remove items before spawning.

        if (droppingEntireStack)
        {
            slot.Clear();
        }
        else
        {
            originalStack.amount -= amount;
        }

        WorldItem worldItem = spawner.SpawnDroppedItem(
            droppedStack,
            new Vector3(
                dropPosition.x,
                dropPosition.y,
                0f
            ),
            OwnerClientId,
            dropPickupProtection
        );

        // Restore inventory if spawning failed.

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

    if (horizontalDistance > maxDropHorizontalDistance)
        return false;

    if (verticalDistance > maxDropVerticalDistance)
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
private bool ContainsInstance(string instanceId)
{
    if (inventory == null ||
        string.IsNullOrEmpty(instanceId))
        return false;

    for (int i = 0; i < Capacity; i++)
    {
        InventorySlot slot = inventory.GetSlot(i);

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
    // CONSUMABLE USAGE
    // ==============================

    private bool consumableUseInProgress;

    [Rpc(SendTo.Server)]
    public void RequestUseConsumableRpc(
        int slotIndex,
        InventorySlotNetworkData expectedSource,
        RpcParams rpcParams = default)
    {
        if (!IsServer || !IsSpawned)
            return;

        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        if (inventory == null ||
            !inventory.IsValidIndex(slotIndex))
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
    // SERVER CONSUMABLE LOGIC
    // ==============================

    public bool TryUseConsumable(int slotIndex)
    {
        if (!IsServer ||
            !IsSpawned ||
            inventory == null ||
            database == null ||
            consumableUseInProgress ||
            dropInProgress)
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

            // Consume exactly one item.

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

                isInDungeon = false;
                return true;

            case "MapaTEST":

                isInDungeon = true;
                return true;

            default:

                return false;
        }
    }
}