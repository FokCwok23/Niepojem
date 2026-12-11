using System;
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

    // ==============================
    // GLOBAL INSTANCE VALIDATION
    // ==============================

    public static bool IsInstanceAvailable(
        string instanceId,
        WorldItem ignoredWorldItem = null)
    {
        if (!IsServerReady())
            return false;

        if (!Guid.TryParseExact(
                instanceId,
                "D",
                out Guid guid) ||
            guid == Guid.Empty)
            return false;

        if (ExistsInPlayerInventories(instanceId))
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
        if (!IsServerReady())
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
    // WORLD ITEMS
    // ==============================

    public static bool ExistsInWorld(
        string instanceId,
        WorldItem ignoredWorldItem = null)
    {
        if (!IsServerReady())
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

        var instanceIds =
            new System.Collections.Generic.HashSet<Guid>();

        for (int i = 0; i < inventory.Capacity; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null)
                return false;

            if (slot.IsEmpty)
                continue;

            ItemStack stack = slot.stack;

            if (stack == null || !stack.IsValid(database))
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
}