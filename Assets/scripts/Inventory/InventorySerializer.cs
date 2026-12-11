using System;
using System.Collections.Generic;
using UnityEngine;

public static class InventorySerializer
{
    public const int CurrentSaveVersion = 1;

    // ==============================
    // SAVE STRUCTURE VALIDATION
    // ==============================

    public static bool ValidateSaveStructure(
        InventorySaveData save)
    {
        if (save == null ||
            save.saveVersion != CurrentSaveVersion ||
            save.slots == null)
            return false;

        if (save.backpackCapacity <
                InventoryData.DefaultCapacity ||
            save.backpackCapacity >
                InventoryData.MaxBackpackCapacity)
            return false;

        int totalCapacity =
            save.backpackCapacity +
            InventoryData.HotbarCapacity;

        if (save.slots.Count > totalCapacity)
            return false;

        HashSet<int> usedSlots = new();

        HashSet<string> usedInstances =
            new(StringComparer.OrdinalIgnoreCase);

        foreach (InventorySlotSaveData slot in save.slots)
        {
            if (slot == null)
                return false;

            if (slot.slotIndex < 0 ||
                slot.slotIndex >= totalCapacity)
                return false;

            if (!usedSlots.Add(slot.slotIndex))
                return false;

            if (!Guid.TryParseExact(
                slot.instanceId,
                "D",
                out Guid instanceId))
                return false;

            if (instanceId == Guid.Empty)
                return false;

            if (!usedInstances.Add(
                instanceId.ToString("D")))
                return false;

            if (string.IsNullOrWhiteSpace(slot.itemId))
                return false;

            if (slot.amount <= 0)
                return false;

            if (slot.upgradeLevel < 0 ||
                slot.upgradeLevel >
                    ItemInstance.MaxUpgradeLevel)
                return false;

            if (!Enum.IsDefined(
                typeof(ItemRarity),
                slot.rarity))
                return false;
        }

        return true;
    }

    // ==============================
    // SERVER INVENTORY CAPTURE
    // ==============================

    public static InventorySaveData Capture(
        InventoryData inventory,
        ItemDatabase database)
    {
        if (inventory == null || database == null)
            return null;

        if (inventory.BackpackCapacity <
                InventoryData.DefaultCapacity ||
            inventory.BackpackCapacity >
                InventoryData.MaxBackpackCapacity)
            return null;

        if (inventory.Capacity !=
            inventory.BackpackCapacity +
            InventoryData.HotbarCapacity)
            return null;

        InventorySaveData save = new InventorySaveData
        {
            saveVersion = CurrentSaveVersion,
            backpackCapacity = inventory.BackpackCapacity
        };

        HashSet<string> instanceIds =
            new(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < inventory.Capacity; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null)
                return null;

            if (slot.IsEmpty)
                continue;

            ItemStack stack = slot.stack;

            if (stack == null ||
                !stack.IsValid(database))
            {
                Debug.LogError(
                    $"[InventorySerializer] Invalid stack in slot {i}."
                );

                return null;
            }

            if (!instanceIds.Add(stack.item.instanceId))
            {
                Debug.LogError(
                    "[InventorySerializer] Duplicate Instance ID!"
                );

                return null;
            }

            save.slots.Add(new InventorySlotSaveData
            {
                slotIndex = i,
                instanceId = stack.item.instanceId,
                itemId = stack.item.itemId,
                amount = stack.amount,
                rarity = stack.item.rarity,
                upgradeLevel = stack.item.upgradeLevel
            });
        }

        if (!ValidateSaveStructure(save))
        {
            Debug.LogError(
                "[InventorySerializer] Invalid server snapshot."
            );

            return null;
        }

        return save;
    }

    // ==============================
    // CLIENT INVENTORY CAPTURE
    // ==============================

    public static InventorySaveData CaptureSynced(
        PlayerInventory inventory,
        ItemDatabase database)
    {
        if (inventory == null ||
            database == null ||
            !inventory.IsSpawned ||
            !inventory.IsOwner)
            return null;

        if (!inventory.IsInventoryLoaded.Value)
            return null;

        int capacity =
            inventory.GetSyncedCapacity();

        int backpackCapacity =
            inventory.GetSyncedBackpackCapacity();

        if (backpackCapacity <
                InventoryData.DefaultCapacity ||
            backpackCapacity >
                InventoryData.MaxBackpackCapacity)
            return null;

        if (capacity !=
            backpackCapacity +
            InventoryData.HotbarCapacity)
            return null;

        if (capacity > InventoryData.MaxTotalCapacity)
            return null;

        InventorySaveData save = new InventorySaveData
        {
            saveVersion = CurrentSaveVersion,
            backpackCapacity = backpackCapacity
        };

        HashSet<string> instanceIds =
            new(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < capacity; i++)
        {
            InventorySlotNetworkData slot =
                inventory.GetSyncedSlot(i);

            if (slot.IsEmpty)
                continue;

            ItemInstance item = new ItemInstance
            {
                instanceId = slot.InstanceId.ToString(),
                itemId = slot.ItemId.ToString(),
                rarity = (ItemRarity)slot.Rarity,
                upgradeLevel = slot.UpgradeLevel
            };

            ItemStack stack =
                new ItemStack(item, slot.Amount);

            if (!stack.IsValid(database))
            {
                Debug.LogError(
                    $"[InventorySerializer] Invalid synced slot {i}."
                );

                return null;
            }

            if (!instanceIds.Add(item.instanceId))
            {
                Debug.LogError(
                    "[InventorySerializer] Duplicate synced Instance ID!"
                );

                return null;
            }

            save.slots.Add(new InventorySlotSaveData
            {
                slotIndex = i,
                instanceId = item.instanceId,
                itemId = item.itemId,
                amount = stack.amount,
                rarity = item.rarity,
                upgradeLevel = item.upgradeLevel
            });
        }

        if (!ValidateSaveStructure(save))
        {
            Debug.LogError(
                "[InventorySerializer] Invalid client snapshot."
            );

            return null;
        }

        return save;
    }

    // ==============================
    // JSON SERIALIZATION
    // ==============================

    public static string ToJson(
        InventorySaveData save)
    {
        if (!ValidateSaveStructure(save))
            return null;

        return JsonUtility.ToJson(save);
    }

    // ==============================
    // JSON DESERIALIZATION
    // ==============================

    public static InventorySaveData FromJson(
        string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            InventorySaveData save =
                JsonUtility.FromJson<InventorySaveData>(
                    json
                );

            if (!ValidateSaveStructure(save))
            {
                Debug.LogWarning(
                    "[InventorySerializer] Invalid save structure."
                );

                return null;
            }

            return save;
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "[InventorySerializer] Invalid JSON: " +
                exception.Message
            );

            return null;
        }
    }

    // ==============================
    // SNAPSHOT COMPARISON
    // ==============================

    public static bool AreEqual(
        InventorySaveData first,
        InventorySaveData second)
    {
        if (first == null || second == null)
            return first == second;

        if (!ValidateSaveStructure(first) ||
            !ValidateSaveStructure(second))
            return false;

        if (first.saveVersion != second.saveVersion ||
            first.backpackCapacity != second.backpackCapacity)
            return false;

        if (first.slots.Count != second.slots.Count)
            return false;

        Dictionary<int, InventorySlotSaveData> secondSlots =
            new();

        foreach (InventorySlotSaveData slot in second.slots)
        {
            secondSlots.Add(slot.slotIndex, slot);
        }

        foreach (InventorySlotSaveData a in first.slots)
        {
            if (!secondSlots.TryGetValue(
                a.slotIndex,
                out InventorySlotSaveData b))
                return false;

            if (a.instanceId != b.instanceId ||
                a.itemId != b.itemId ||
                a.amount != b.amount ||
                a.rarity != b.rarity ||
                a.upgradeLevel != b.upgradeLevel)
                return false;
        }

        return true;
    }
}