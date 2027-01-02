using System;
using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(PlayerInventory))]
[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(InventoryTransitionLock))]
public partial class PlayerEquipment : NetworkBehaviour
{
    [Header("Database")]
    [SerializeField] private ItemDatabase database;

    private PlayerInventory inventory;
    private PlayerStats stats;
    private InventoryTransitionLock transitionLock;

    private bool operationInProgress;

    private double rpcTokens;
    private double lastRpcTime;
public const int SlotCount = 10;
   
private static readonly EquipmentSlot[] slotOrder =
{
    EquipmentSlot.Weapon,
    EquipmentSlot.Helmet,
    EquipmentSlot.Chestplate,
    EquipmentSlot.Leggings,
    EquipmentSlot.Necklace,
    EquipmentSlot.Ring1,
    EquipmentSlot.Ring2,

    EquipmentSlot.Pickaxe,
    EquipmentSlot.Axe,
    EquipmentSlot.Sickle
};

    private readonly ItemInstance[] equippedItems =
        new ItemInstance[SlotCount];

    public NetworkList<InventorySlotNetworkData> NetworkSlots
    {
        get;
        private set;
    }

    public NetworkVariable<bool> IsEquipmentInitialized = new(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    public event Action OnEquipmentChanged;

    public ItemDatabase Database => database;

    public bool CanModifyEquipment =>
        IsServer &&
        IsSpawned &&
        IsEquipmentInitialized.Value &&
        !operationInProgress &&
        database != null &&
        inventory != null &&
        inventory.CanModifyInventory &&
        stats != null &&
        stats.IsInitialized.Value &&
        stats.IsAlive &&
        stats.CurrentHealth.Value > 0 &&
        transitionLock != null &&
        transitionLock.CanModifyInventory &&
        HasValidConnection();

    // ==============================
    // INITIALIZATION
    // ==============================

    private void Awake()
    {
        inventory = GetComponent<PlayerInventory>();
        stats = GetComponent<PlayerStats>();

        transitionLock =
            GetComponent<InventoryTransitionLock>();

        NetworkSlots =
            new NetworkList<InventorySlotNetworkData>(
                null,
                NetworkVariableReadPermission.Owner,
                NetworkVariableWritePermission.Server
            );
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        NetworkSlots.OnListChanged += OnNetworkSlotsChanged;

        if (IsServer)
        {
            rpcTokens = 12d;
            lastRpcTime = Time.realtimeSinceStartupAsDouble;

            operationInProgress = false;

            stats.LifeState.OnValueChanged +=
                OnLifeStateChanged;
        }
    }

    public override void OnNetworkDespawn()
    {
        NetworkSlots.OnListChanged -= OnNetworkSlotsChanged;

        if (IsServer)
        {
            stats.LifeState.OnValueChanged -=
                OnLifeStateChanged;

            IsEquipmentInitialized.Value = false;

            NetworkSlots.Clear();
        }

        Array.Clear(
            equippedItems,
            0,
            equippedItems.Length
        );

        operationInProgress = false;

        base.OnNetworkDespawn();
    }

    // ==============================
    // CONNECTION
    // ==============================

    private bool HasValidConnection()
    {
        var manager = NetworkManager.Singleton;

        return manager != null &&
               manager.IsServer &&
               manager.IsListening &&
               !manager.ShutdownInProgress &&
               manager.ConnectedClients.ContainsKey(
                   OwnerClientId
               );
    }

    private bool CanProcessRpc(ulong senderId)
    {
        if (!IsServer ||
            !IsSpawned ||
            senderId != OwnerClientId ||
            !HasValidConnection())
            return false;

        double now = Time.realtimeSinceStartupAsDouble;

        rpcTokens = Math.Min(
            12d,
            rpcTokens +
            Math.Max(0d, now - lastRpcTime) * 20d
        );

        lastRpcTime = now;

        if (rpcTokens < 1d)
            return false;

        rpcTokens -= 1d;

        return CanModifyEquipment;
    }

    // ==============================
    // SLOT MANAGEMENT
    // ==============================

    public static bool IsValidSlot(EquipmentSlot slot)
    {
        return GetSlotIndex(slot) >= 0;
    }

    public static EquipmentSlot[] GetAllSlots()
    {
        return (EquipmentSlot[])slotOrder.Clone();
    }

    public static int GetSlotIndex(EquipmentSlot slot)
    {
        return Array.IndexOf(slotOrder, slot);
    }

    public static bool TryGetSlotByIndex(
        int index,
        out EquipmentSlot slot)
    {
        slot = default;

        if (index < 0 || index >= SlotCount)
            return false;

        slot = slotOrder[index];

        return true;
    }

    public ItemInstance GetEquippedItem(
        EquipmentSlot slot)
    {
        int index = GetSlotIndex(slot);

        if (!IsSpawned ||
            !IsEquipmentInitialized.Value ||
            index < 0)
            return null;

        if (IsServer)
            return CloneItem(equippedItems[index]);

        if (!IsOwner)
            return null;

        return FromNetworkData(
            GetSyncedSlot(slot)
        );
    }

    public EquipmentData GetEquippedItemData(
        EquipmentSlot slot)
    {
        ItemInstance item = GetEquippedItem(slot);

        if (item == null || database == null)
            return null;

        return item.GetData(database) as EquipmentData;
    }

    public InventorySlotNetworkData GetSyncedSlot(
        EquipmentSlot slot)
    {
        int index = GetSlotIndex(slot);

        if (!IsSpawned ||
            (!IsServer && !IsOwner) ||
            index < 0 ||
            index >= NetworkSlots.Count)
            return default;

        return NetworkSlots[index];
    }

    public bool HasEquippedItem(EquipmentSlot slot)
    {
        return GetEquippedItem(slot) != null;
    }

    public bool IsSlotEmpty(EquipmentSlot slot)
    {
        return IsSpawned &&
               (IsServer || IsOwner) &&
               IsEquipmentInitialized.Value &&
               IsValidSlot(slot) &&
               GetEquippedItem(slot) == null;
    }

    public int GetUsedSlots()
    {
        if (!IsEquipmentInitialized.Value)
            return 0;

        int used = 0;

        foreach (EquipmentSlot slot in slotOrder)
        {
            if (HasEquippedItem(slot))
                used++;
        }

        return used;
    }

    public int GetFreeSlots()
    {
        if (!IsSpawned ||
            (!IsServer && !IsOwner) ||
            !IsEquipmentInitialized.Value)
            return 0;

        return SlotCount - GetUsedSlots();
    }

    public bool IsEquipmentFull()
    {
        return GetUsedSlots() == SlotCount;
    }

    // ==============================
    // ITEM VALIDATION
    // ==============================

    private bool HasUniqueSource(
        ItemInstance item,
        int ignoredInventoryIndex,
        int ignoredEquipmentIndex)
    {
        if (item == null ||
            !item.IsValid(database))
            return false;

        string id = item.instanceId;

        if (InventoryDuplicateGuard.ExistsInWorld(id))
            return false;

        PlayerInventory[] inventories =
            FindObjectsByType<PlayerInventory>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        foreach (PlayerInventory other in inventories)
        {
            if (!other.IsServer || !other.IsSpawned)
                continue;

            for (int i = 0; i < other.Capacity; i++)
            {
                if (other == inventory &&
                    i == ignoredInventoryIndex)
                    continue;

                InventorySlot slot = other.GetSlot(i);

                if (slot == null ||
                    slot.IsEmpty ||
                    slot.stack?.item == null)
                    continue;

                if (SameId(
                    slot.stack.item.instanceId,
                    id))
                    return false;
            }
        }

        PlayerEquipment[] equipmentComponents =
            FindObjectsByType<PlayerEquipment>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        foreach (PlayerEquipment other
                 in equipmentComponents)
        {
            if (!other.IsServer || !other.IsSpawned)
                continue;

            for (int i = 0; i < SlotCount; i++)
            {
                if (other == this &&
                    i == ignoredEquipmentIndex)
                    continue;

                ItemInstance otherItem =
                    other.equippedItems[i];

                if (otherItem != null &&
                    SameId(otherItem.instanceId, id))
                    return false;
            }
        }

        return true;
    }

    private static bool SameId(string a, string b)
    {
        return string.Equals(
            a,
            b,
            StringComparison.OrdinalIgnoreCase
        );
    }

    // ==============================
    // INVENTORY / EQUIPMENT TRANSFER
    // ==============================

    public bool TryTransferItem(
        int inventoryIndex,
        EquipmentSlot equipmentSlot)
    {
        if (!CanModifyEquipment)
            return false;

        int equipmentIndex =
            GetSlotIndex(equipmentSlot);

        if (equipmentIndex < 0 ||
            inventoryIndex < 0 ||
            inventoryIndex >= inventory.Capacity)
            return false;

        InventorySlot source =
            inventory.GetSlot(inventoryIndex);

        if (source == null)
            return false;

        ItemStack inventoryStack =
            source.IsEmpty ? null : source.stack;

        ItemInstance equipmentItem =
            equippedItems[equipmentIndex];

        if (inventoryStack == null &&
            equipmentItem == null)
            return false;

        // Validate incoming equipment.

        if (inventoryStack != null)
        {
            if (!EquipmentSlotValidator.CanEquip(
                inventoryStack,
                equipmentSlot,
                database))
                return false;

            if (!HasUniqueSource(
                inventoryStack.item,
                inventoryIndex,
                -1))
                return false;
        }

        // Validate outgoing equipment.

        if (equipmentItem != null)
        {
            if (!EquipmentSlotValidator.CanEquip(
                equipmentItem,
                equipmentSlot,
                database))
                return false;

            if (!HasUniqueSource(
                equipmentItem,
                -1,
                equipmentIndex))
                return false;
        }

        ItemInstance nextEquipment =
            inventoryStack == null
                ? null
                : CloneItem(inventoryStack.item);

        ItemStack nextInventory =
            equipmentItem == null
                ? null
                : new ItemStack(
                    CloneItem(equipmentItem),
                    1
                );

        operationInProgress = true;

        try
        {
            // Commit both authoritative containers
            // before publishing network snapshots.

            source.stack = nextInventory;

            equippedItems[equipmentIndex] =
                nextEquipment;

            inventory.NetworkSlots[inventoryIndex] =
                InventorySlotNetworkData.FromSlot(source);

            NetworkSlots[equipmentIndex] =
                ToNetworkData(nextEquipment);
        }
        finally
        {
            operationInProgress = false;
        }

        NotifyEquipmentChanged();

        return true;
    }

    // ==============================
    // EQUIP
    // ==============================

    public bool CanEquipItem(
        int inventoryIndex,
        EquipmentSlot targetSlot)
    {
        if (!CanModifyEquipment ||
            !IsSlotEmpty(targetSlot) ||
            inventoryIndex < 0 ||
            inventoryIndex >= inventory.Capacity)
            return false;

        InventorySlot source =
            inventory.GetSlot(inventoryIndex);

        return source != null &&
               !source.IsEmpty &&
               EquipmentSlotValidator.CanEquip(
                   source.stack,
                   targetSlot,
                   database
               ) &&
               HasUniqueSource(
                   source.stack.item,
                   inventoryIndex,
                   -1
               );
    }

    public bool TryEquipItem(
        int inventoryIndex,
        EquipmentSlot targetSlot)
    {
        if (!CanEquipItem(
            inventoryIndex,
            targetSlot))
            return false;

        return TryTransferItem(
            inventoryIndex,
            targetSlot
        );
    }

    // ==============================
    // UNEQUIP
    // ==============================

    public int FindEmptyInventorySlot()
    {
        if (!CanModifyEquipment)
            return -1;

        for (int i = 0; i < inventory.Capacity; i++)
        {
            InventorySlot slot =
                inventory.GetSlot(i);

            if (slot != null && slot.IsEmpty)
                return i;
        }

        return -1;
    }

    public bool CanUnequipItem(
        EquipmentSlot sourceSlot,
        int targetInventoryIndex)
    {
        if (!CanModifyEquipment ||
            !HasEquippedItem(sourceSlot) ||
            targetInventoryIndex < 0 ||
            targetInventoryIndex >= inventory.Capacity)
            return false;

        InventorySlot target =
            inventory.GetSlot(targetInventoryIndex);

        ItemInstance item =
            GetEquippedItem(sourceSlot);

        return target != null &&
               target.IsEmpty &&
               HasUniqueSource(
                   item,
                   -1,
                   GetSlotIndex(sourceSlot)
               );
    }

    public bool CanUnequipItem(
        EquipmentSlot sourceSlot)
    {
        return CanUnequipItem(
            sourceSlot,
            FindEmptyInventorySlot()
        );
    }

    public bool TryUnequipItem(
        EquipmentSlot sourceSlot,
        int targetInventoryIndex)
    {
        if (!CanUnequipItem(
            sourceSlot,
            targetInventoryIndex))
            return false;

        return TryTransferItem(
            targetInventoryIndex,
            sourceSlot
        );
    }

    public bool TryUnequipItem(
        EquipmentSlot sourceSlot)
    {
        return TryUnequipItem(
            sourceSlot,
            FindEmptyInventorySlot()
        );
    }

    // ==============================
    // SWAP
    // ==============================

    public bool TrySwapItem(
        int inventoryIndex,
        EquipmentSlot equipmentSlot)
    {
        if (!CanModifyEquipment ||
            !HasEquippedItem(equipmentSlot) ||
            inventoryIndex < 0 ||
            inventoryIndex >= inventory.Capacity)
            return false;

        InventorySlot source =
            inventory.GetSlot(inventoryIndex);

        if (source == null || source.IsEmpty)
            return false;

        return TryTransferItem(
            inventoryIndex,
            equipmentSlot
        );
    }

    public bool TrySwapEquipmentSlots(
        EquipmentSlot firstSlot,
        EquipmentSlot secondSlot)
    {
        if (!CanModifyEquipment ||
            firstSlot == secondSlot)
            return false;

        int firstIndex = GetSlotIndex(firstSlot);
        int secondIndex = GetSlotIndex(secondSlot);

        if (firstIndex < 0 || secondIndex < 0)
            return false;

        ItemInstance first = equippedItems[firstIndex];
        ItemInstance second = equippedItems[secondIndex];

        if (first == null && second == null)
            return false;

        if (first != null &&
            (!EquipmentSlotValidator.CanEquip(
                first,
                secondSlot,
                database) ||
             !HasUniqueSource(
                 first,
                 -1,
                 firstIndex)))
            return false;

        if (second != null &&
            (!EquipmentSlotValidator.CanEquip(
                second,
                firstSlot,
                database) ||
             !HasUniqueSource(
                 second,
                 -1,
                 secondIndex)))
            return false;

        operationInProgress = true;

        try
        {
            equippedItems[firstIndex] = second;
            equippedItems[secondIndex] = first;

            NetworkSlots[firstIndex] =
                ToNetworkData(second);

            NetworkSlots[secondIndex] =
                ToNetworkData(first);
        }
        finally
        {
            operationInProgress = false;
        }

        NotifyEquipmentChanged();

        return true;
    }

    // ==============================
    // AUTO EQUIP
    // ==============================

    public bool TryAutoEquipItem(int inventoryIndex)
    {
        if (!CanModifyEquipment ||
            inventoryIndex < 0 ||
            inventoryIndex >= inventory.Capacity)
            return false;

        InventorySlot source =
            inventory.GetSlot(inventoryIndex);

        if (source == null || source.IsEmpty)
            return false;

        if (!EquipmentSlotValidator.TryGetPreferredSlot(
            source.stack.item,
            this,
            out EquipmentSlot targetSlot))
            return false;

        return TryTransferItem(
            inventoryIndex,
            targetSlot
        );
    }

    // ==============================
    // NETWORK REQUESTS
    // ==============================

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Owner)]
    public void RequestTransferItemRpc(
        int inventoryIndex,
        EquipmentSlot equipmentSlot,
        InventorySlotNetworkData expectedInventory,
        InventorySlotNetworkData expectedEquipment,
        RpcParams rpcParams = default)
    {
        if (!CanProcessRpc(
            rpcParams.Receive.SenderClientId))
            return;

        if (inventoryIndex < 0 ||
            inventoryIndex >= inventory.Capacity ||
            !IsValidSlot(equipmentSlot))
            return;

        InventorySlot source =
            inventory.GetSlot(inventoryIndex);

        if (source == null)
            return;

        if (!InventorySlotNetworkData
            .FromSlot(source)
            .Equals(expectedInventory))
            return;

        if (!GetSyncedSlot(equipmentSlot)
            .Equals(expectedEquipment))
            return;

        TryTransferItem(
            inventoryIndex,
            equipmentSlot
        );
    }

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Owner)]
    public void RequestAutoEquipItemRpc(
        int inventoryIndex,
        InventorySlotNetworkData expectedSource,
        RpcParams rpcParams = default)
    {
        if (!CanProcessRpc(
            rpcParams.Receive.SenderClientId))
            return;

        if (inventoryIndex < 0 ||
            inventoryIndex >= inventory.Capacity)
            return;

        InventorySlot source =
            inventory.GetSlot(inventoryIndex);

        if (source == null || source.IsEmpty)
            return;

        if (!InventorySlotNetworkData
            .FromSlot(source)
            .Equals(expectedSource))
            return;

        TryAutoEquipItem(inventoryIndex);
    }

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Owner)]
    public void RequestAutoUnequipItemRpc(
        EquipmentSlot sourceSlot,
        InventorySlotNetworkData expectedSource,
        RpcParams rpcParams = default)
    {
        if (!CanProcessRpc(
            rpcParams.Receive.SenderClientId))
            return;

        if (!IsValidSlot(sourceSlot) ||
            !GetSyncedSlot(sourceSlot)
                .Equals(expectedSource))
            return;

        TryUnequipItem(sourceSlot);
    }

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Owner)]
    public void RequestSwapEquipmentSlotsRpc(
        EquipmentSlot firstSlot,
        EquipmentSlot secondSlot,
        InventorySlotNetworkData expectedFirst,
        InventorySlotNetworkData expectedSecond,
        RpcParams rpcParams = default)
    {
        if (!CanProcessRpc(
            rpcParams.Receive.SenderClientId))
            return;

        if (!IsValidSlot(firstSlot) ||
            !IsValidSlot(secondSlot))
            return;

        if (!GetSyncedSlot(firstSlot)
                .Equals(expectedFirst) ||
            !GetSyncedSlot(secondSlot)
                .Equals(expectedSecond))
            return;

        TrySwapEquipmentSlots(
            firstSlot,
            secondSlot
        );
    }

    // ==============================
    // SAVE / LOAD
    // ==============================

    public bool LoadServerEquipment(
        EquipmentSaveData save)
    {
        if (!IsServer ||
            !IsSpawned ||
            IsEquipmentInitialized.Value ||
            database == null ||
            !database.IsDatabaseValid())
            return false;

        if (!EquipmentSerializer.TryLoad(
            save,
            database,
            out ItemInstance[] loadedItems))
            return false;

        foreach (ItemInstance item in loadedItems)
        {
            if (item == null)
                continue;

            if (!InventoryDuplicateGuard
                .IsInstanceAvailable(item.instanceId))
                return false;
        }

        Array.Copy(
            loadedItems,
            equippedItems,
            SlotCount
        );

        NetworkSlots.Clear();

        for (int i = 0; i < SlotCount; i++)
        {
            NetworkSlots.Add(
                ToNetworkData(equippedItems[i])
            );
        }

        IsEquipmentInitialized.Value = true;

        NotifyEquipmentChanged();

        return true;
    }

    public EquipmentSaveData CaptureEquipment()
    {
        if (!IsSpawned ||
            (!IsServer && !IsOwner) ||
            !IsEquipmentInitialized.Value ||
            operationInProgress ||
            NetworkSlots.Count != SlotCount)
            return null;

        return EquipmentSerializer.Capture(this);
    }

    // ==============================
    // STAT BONUSES
    // ==============================

    public CharacterStats GetTotalStatBonuses()
    {
        return EquipmentStatCalculator
            .CalculateStats(this);
    }

    public int GetTotalArmor()
    {
        return EquipmentStatCalculator
            .CalculateArmor(this);
    }

    public int GetTotalMagicResistance()
    {
        return EquipmentStatCalculator
            .CalculateMagicResistance(this);
    }

    // ==============================
    // WEAPON
    // ==============================

    public ItemInstance GetEquippedWeapon()
    {
        return GetEquippedItem(
            EquipmentSlot.Weapon
        );
    }

    public WeaponData GetEquippedWeaponData()
    {
        return GetEquippedItemData(
            EquipmentSlot.Weapon
        ) as WeaponData;
    }

    public bool HasEquippedWeapon()
    {
        return GetEquippedWeaponData() != null;
    }

    public float GetWeaponDamage()
    {
        if (!IsSpawned ||
            !stats.IsInitialized.Value)
            return 0f;

        WeaponData weapon =
            GetEquippedWeaponData();

        if (weapon == null)
            return 0f;

        CharacterStats totalStats = stats.GetTotalStats();

        var item=GetEquippedWeapon();
        float multiplier=item!=null?item.GetTotalMultiplier():1;
        if(!SkillCatalog.Finite(multiplier)||multiplier<=0)return 0;
        float result=0;
        foreach(var part in weapon.BuildDamageParts(totalStats,stats,multiplier))result+=part.amount;
        return result;
    }

    // ==============================
    // DUPLICATE PROTECTION
    // ==============================

    public bool ContainsInstance(string instanceId)
    {
        return TryFindInstance(
            instanceId,
            out _
        );
    }

    public bool TryFindInstance(
        string instanceId,
        out EquipmentSlot slot)
    {
        slot = default;

        if (!IsServer ||
            !IsSpawned ||
            !ItemInstance.IsValidInstanceId(instanceId))
            return false;

        for (int i = 0; i < SlotCount; i++)
        {
            ItemInstance item = equippedItems[i];

            if (item != null &&
                SameId(item.instanceId, instanceId))
            {
                slot = slotOrder[i];

                return true;
            }
        }

        return false;
    }

    // ==============================
    // PERMANENT DEATH
    // ==============================

    private void OnLifeStateChanged(
        PlayerLifeState previous,
        PlayerLifeState current)
    {
        if (IsServer &&
            current == PlayerLifeState.Dead)
        {
            ClearEquipmentOnDeath();
        }
    }

    public void ClearEquipmentOnDeath()
    {
        if (!IsServer ||
            !IsSpawned ||
            !stats.IsPermanentlyDead)
            return;

        Array.Clear(
            equippedItems,
            0,
            equippedItems.Length
        );

        for (int i = 0; i < NetworkSlots.Count; i++)
        {
            NetworkSlots[i] = default;
        }

        NotifyEquipmentChanged();
    }

    // ==============================
    // CONVERSION
    // ==============================

    private static ItemInstance CloneItem(
        ItemInstance item)
    {
        if (item == null)
            return null;

        return new ItemInstance
        {
            instanceId = item.instanceId,
            itemId = item.itemId,
            rarity = item.rarity,
            upgradeLevel = item.upgradeLevel
        };
    }

    private static InventorySlotNetworkData ToNetworkData(
        ItemInstance item)
    {
        if (item == null)
            return default;

        InventorySlot slot = new InventorySlot();

        slot.stack = new ItemStack(
            CloneItem(item),
            1
        );

        return InventorySlotNetworkData.FromSlot(slot);
    }

    private ItemInstance FromNetworkData(
        InventorySlotNetworkData data)
    {
        if (data.IsEmpty ||
            data.Amount != 1 ||
            database == null)
            return null;

        ItemInstance item = new ItemInstance
        {
            instanceId = data.InstanceId.ToString(),
            itemId = data.ItemId.ToString(),
            rarity = (ItemRarity)data.Rarity,
            upgradeLevel = data.UpgradeLevel
        };

        return item.IsValid(database)
            ? item
            : null;
    }

    // ==============================
    // EVENTS
    // ==============================

    private void OnNetworkSlotsChanged(
        NetworkListEvent<InventorySlotNetworkData> change)
    {
        if (!IsServer)
            OnEquipmentChanged?.Invoke();
    }

    private void NotifyEquipmentChanged()
    {
        OnEquipmentChanged?.Invoke();
    }

    // ==============================
    // DEBUG
    // ==============================

    [ContextMenu("Display Equipment")]
    public void DisplayEquipment()
    {
        if (!IsSpawned ||
            !IsEquipmentInitialized.Value)
            return;

        Debug.Log(
            $"===== EQUIPMENT {OwnerClientId} ====="
        );

        foreach (EquipmentSlot slot in slotOrder)
        {
            ItemInstance item = GetEquippedItem(slot);

            if (item == null)
            {
                Debug.Log($"{slot}: Empty");
                continue;
            }

            Debug.Log(
                $"{slot}: " +
                $"{item.GetDisplayName(database)} | " +
                $"{item.rarity} | " +
                $"+{item.upgradeLevel}"
            );
        }

        Debug.Log($"Armor: {GetTotalArmor()}");

        Debug.Log(
            $"Magic Resistance: " +
            $"{GetTotalMagicResistance()}"
        );
    }
}