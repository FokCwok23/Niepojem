using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public static class InventoryDuplicateGuard
{
    // ==============================
    // SERVER VALIDATION
    // ==============================

    private static bool IsServerReady()
    {
        NetworkManager manager = NetworkManager.Singleton;

        return manager != null &&
               manager.IsServer &&
               manager.IsListening &&
               !manager.ShutdownInProgress;
    }

    private static bool IsValidInstanceId(string instanceId)
    {
        return Guid.TryParseExact(
            instanceId,
            "D",
            out Guid guid
        ) && guid != Guid.Empty;
    }

    // ==============================
    // GLOBAL INSTANCE VALIDATION
    // ==============================

    public static bool IsInstanceAvailable(
        string instanceId,
        WorldItem ignoredWorldItem = null)
    {
        if (!IsServerReady() ||
            !IsValidInstanceId(instanceId))
            return false;

        if (ExistsInPlayerInventories(instanceId))
            return false;

        if (ExistsInPlayerEquipment(instanceId))
            return false;

        if (ExistsInWorld(instanceId, ignoredWorldItem))
            return false;

        return true;
    }

    // ==============================
    // PLAYER INVENTORIES
    // ==============================

    public static bool ExistsInPlayerInventories(
        string instanceId)
    {
        if (!IsServerReady() ||
            !IsValidInstanceId(instanceId))
            return true;

        PlayerInventory[] inventories =
            UnityEngine.Object.FindObjectsByType<PlayerInventory>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        foreach (PlayerInventory inventory in inventories)
        {
            if (inventory == null ||
                !inventory.IsSpawned ||
                !inventory.IsServer)
                continue;

            for (int i = 0; i < inventory.Capacity; i++)
            {
                InventorySlot slot = inventory.GetSlot(i);

                if (slot == null ||
                    slot.IsEmpty ||
                    slot.stack == null ||
                    slot.stack.item == null)
                    continue;

                if (string.Equals(
                    slot.stack.item.instanceId,
                    instanceId,
                    StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    // ==============================
    // PLAYER EQUIPMENT
    // ==============================

    public static bool ExistsInPlayerEquipment(
        string instanceId)
    {
        if (!IsServerReady() ||
            !IsValidInstanceId(instanceId))
            return true;

        PlayerEquipment[] equipmentComponents =
            UnityEngine.Object.FindObjectsByType<PlayerEquipment>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        foreach (PlayerEquipment equipment
                 in equipmentComponents)
        {
            if (equipment == null ||
                !equipment.IsSpawned ||
                !equipment.IsServer)
                continue;

            if (equipment.ContainsInstance(instanceId))
                return true;
        }

        return false;
    }

    // ==============================
    // WORLD ITEMS
    // ==============================

    public static bool ExistsInWorld(
        string instanceId,
        WorldItem ignoredWorldItem = null)
    {
        if (!IsServerReady() ||
            !IsValidInstanceId(instanceId))
            return true;

        WorldItem[] worldItems =
            UnityEngine.Object.FindObjectsByType<WorldItem>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        foreach (WorldItem worldItem in worldItems)
        {
            if (worldItem == null ||
                worldItem == ignoredWorldItem ||
                !worldItem.IsSpawned ||
                !worldItem.IsServer)
                continue;

            ItemStack stack = worldItem.GetStack();

            if (stack == null || stack.item == null)
                continue;

            if (string.Equals(
                stack.item.instanceId,
                instanceId,
                StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    // ==============================
    // INVENTORY LOAD VALIDATION
    // ==============================

    public static bool ValidateLoadedInventory(
        InventoryData inventory,
        ItemDatabase database)
    {
        if (!IsServerReady() ||
            inventory == null ||
            database == null)
            return false;

        HashSet<Guid> instanceIds = new();

        for (int i = 0; i < inventory.Capacity; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null)
                return false;

            if (slot.IsEmpty)
                continue;

            ItemStack stack = slot.stack;

            if (stack == null ||
                !stack.IsValid(database))
                return false;

            if (!Guid.TryParseExact(
                    stack.item.instanceId,
                    "D",
                    out Guid guid) ||
                guid == Guid.Empty)
                return false;

            if (!instanceIds.Add(guid))
            {
                Debug.LogError(
                    "[DuplicateGuard] Duplicate inventory instance: " +
                    guid
                );

                return false;
            }

            if (!IsInstanceAvailable(stack.item.instanceId))
            {
                Debug.LogError(
                    "[DuplicateGuard] Instance already exists: " +
                    guid
                );

                return false;
            }
        }

        return true;
    }

    // ==============================
    // EQUIPMENT LOAD VALIDATION
    // ==============================

    public static bool ValidateLoadedEquipment(
        ItemInstance[] equipment,
        ItemDatabase database)
    {
        if (!IsServerReady() ||
            equipment == null ||
            database == null ||
            equipment.Length != PlayerEquipment.SlotCount)
            return false;

        HashSet<Guid> instanceIds = new();

        for (int i = 0; i < equipment.Length; i++)
        {
            ItemInstance item = equipment[i];

            if (item == null)
                continue;

            if (!PlayerEquipment.TryGetSlotByIndex(
                i,
                out EquipmentSlot slot))
                return false;

            if (!item.IsValid(database) ||
                !EquipmentSlotValidator.CanEquip(
                    item,
                    slot,
                    database))
                return false;

            if (!Guid.TryParseExact(
                    item.instanceId,
                    "D",
                    out Guid guid) ||
                guid == Guid.Empty)
                return false;

            if (!instanceIds.Add(guid))
            {
                Debug.LogError(
                    "[DuplicateGuard] Duplicate equipment instance: " +
                    guid
                );

                return false;
            }

            if (!IsInstanceAvailable(item.instanceId))
            {
                Debug.LogError(
                    "[DuplicateGuard] Equipment instance already exists: " +
                    guid
                );

                return false;
            }
        }

        return true;
    }

    // ==============================
    // COMBINED LOAD VALIDATION
    // ==============================

    public static bool ValidateCombinedLoad(
        InventoryData inventory,
        ItemInstance[] equipment,
        ItemDatabase database)
    {
        if (!ValidateLoadedInventory(
                inventory,
                database) ||
            !ValidateLoadedEquipment(
                equipment,
                database))
            return false;

        HashSet<Guid> instanceIds = new();

        for (int i = 0; i < inventory.Capacity; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null || slot.IsEmpty)
                continue;

            if (!Guid.TryParseExact(
                    slot.stack.item.instanceId,
                    "D",
                    out Guid guid) ||
                !instanceIds.Add(guid))
                return false;
        }

        foreach (ItemInstance item in equipment)
        {
            if (item == null)
                continue;

            if (!Guid.TryParseExact(
                    item.instanceId,
                    "D",
                    out Guid guid))
                return false;

            if (!instanceIds.Add(guid))
            {
                Debug.LogError(
                    "[DuplicateGuard] Instance exists in both " +
                    "inventory and equipment: " + guid
                );

                return false;
            }
        }

        return true;
    }
}