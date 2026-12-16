using System;
using System.Collections.Generic;
using UnityEngine;

public static class InventoryLoader
{
    public static bool TryLoad(
        InventorySaveData save,
        ItemDatabase database,
        out InventoryData inventory)
    {
        inventory = null;

        if (database == null ||
            !database.IsDatabaseValid())
        {
            Debug.LogError(
                "[InventoryLoader] Invalid item database!"
            );

            return false;
        }

        if (save == null)
        {
            inventory = new InventoryData(
                InventoryData.DefaultCapacity
            );

            return true;
        }

        if (!InventorySerializer.ValidateSaveStructure(save))
        {
            Debug.LogError(
                "[InventoryLoader] Invalid save structure!"
            );

            return false;
        }

        InventoryData loadedInventory =
            new InventoryData(save.backpackCapacity);

        HashSet<int> usedSlots = new();

        HashSet<Guid> usedInstanceIds = new();

        int skippedItems = 0;

        foreach (InventorySlotSaveData savedSlot in save.slots)
        {
            if (savedSlot == null ||
                !loadedInventory.IsValidIndex(
                    savedSlot.slotIndex))
                return false;

            if (!usedSlots.Add(savedSlot.slotIndex))
                return false;

            if (!ItemDatabase.IsValidItemId(
                savedSlot.itemId))
                return false;

            if (!Guid.TryParseExact(
                    savedSlot.instanceId,
                    "D",
                    out Guid instanceGuid) ||
                instanceGuid == Guid.Empty)
                return false;

            if (!usedInstanceIds.Add(instanceGuid))
                return false;

            if (savedSlot.amount <= 0 ||
                savedSlot.upgradeLevel < 0 ||
                savedSlot.upgradeLevel >
                    ItemInstance.MaxUpgradeLevel ||
                !Enum.IsDefined(
                    typeof(ItemRarity),
                    savedSlot.rarity) ||
                !ItemInstance.IsValidQuality(
                    savedSlot.quality))
                return false;

            ItemData itemData =
                database.GetItem(savedSlot.itemId);

            if (itemData == null)
            {
                skippedItems++;

                Debug.LogWarning(
                    "[InventoryLoader] Missing item: " +
                    savedSlot.itemId +
                    ". Skipping."
                );

                continue;
            }

            ItemInstance item = new ItemInstance
            {
                instanceId = instanceGuid.ToString("D"),
                itemId = savedSlot.itemId,
                rarity = savedSlot.rarity,
                upgradeLevel = savedSlot.upgradeLevel,
                quality = savedSlot.quality
            };

            if (!item.IsValid(database))
            {
                Debug.LogError(
                    "[InventoryLoader] Invalid item instance: " +
                    savedSlot.itemId
                );

                return false;
            }

            ItemStack stack = new ItemStack(
                item,
                savedSlot.amount
            );

            if (!stack.IsValid(database))
            {
                Debug.LogError(
                    "[InventoryLoader] Invalid stack: " +
                    savedSlot.itemId
                );

                return false;
            }

            InventorySlot targetSlot =
                loadedInventory.GetSlot(
                    savedSlot.slotIndex
                );

            if (targetSlot == null ||
                !targetSlot.IsEmpty)
                return false;

            targetSlot.stack = stack;
        }

        inventory = loadedInventory;

        if (skippedItems > 0)
        {
            Debug.LogWarning(
                "[InventoryLoader] Skipped " +
                skippedItems +
                " missing item entries."
            );
        }

        return true;
    }
}