using System;
using System.Collections.Generic;
using UnityEngine;

public static class InventoryLoader
{
    // ==============================
    // LOAD INVENTORY
    // ==============================

    public static bool TryLoad(
        InventorySaveData save,
        ItemDatabase database,
        out InventoryData inventory)
    {
        inventory = null;

        // Validate the entire item database first.

        if (database == null ||
            !database.IsDatabaseValid())
        {
            Debug.LogError(
                "[InventoryLoader] Invalid item database!"
            );

            return false;
        }

        // Legacy character without inventory data.

        if (save == null)
        {
            inventory = new InventoryData(
                InventoryData.DefaultCapacity
            );

            return true;
        }

        if (!ValidateStructure(save))
            return false;

        InventoryData loadedInventory =
            new InventoryData(save.backpackCapacity);

        HashSet<int> usedSlots =
            new HashSet<int>();

        HashSet<Guid> usedInstanceIds =
            new HashSet<Guid>();

        int skippedItems = 0;

        foreach (InventorySlotSaveData savedSlot in save.slots)
        {
            if (savedSlot == null)
            {
                Debug.LogError(
                    "[InventoryLoader] Null saved slot!"
                );

                return false;
            }

            // ==============================
            // SLOT VALIDATION
            // ==============================

            if (!loadedInventory.IsValidIndex(
                savedSlot.slotIndex))
            {
                Debug.LogError(
                    "[InventoryLoader] Invalid slot index!"
                );

                return false;
            }

            if (!usedSlots.Add(savedSlot.slotIndex))
            {
                Debug.LogError(
                    "[InventoryLoader] Duplicate slot index!"
                );

                return false;
            }

            // ==============================
            // ITEM ID VALIDATION
            // ==============================

            if (!ItemDatabase.IsValidItemId(
                savedSlot.itemId))
            {
                Debug.LogError(
                    "[InventoryLoader] Invalid Item ID!"
                );

                return false;
            }

            if (!Guid.TryParseExact(
                    savedSlot.instanceId,
                    "D",
                    out Guid instanceGuid) ||
                instanceGuid == Guid.Empty)
            {
                Debug.LogError(
                    "[InventoryLoader] Invalid Instance ID!"
                );

                return false;
            }

            // ==============================
            // DUPLICATE PROTECTION
            // ==============================

            if (!usedInstanceIds.Add(instanceGuid))
            {
                Debug.LogError(
                    "[InventoryLoader] Duplicate Instance ID!"
                );

                return false;
            }

            // ==============================
            // PROPERTY VALIDATION
            // ==============================

            if (savedSlot.amount <= 0 ||
                savedSlot.upgradeLevel < 0 ||
                savedSlot.upgradeLevel >
                    ItemInstance.MaxUpgradeLevel ||
                !Enum.IsDefined(
                    typeof(ItemRarity),
                    savedSlot.rarity))
            {
                Debug.LogError(
                    "[InventoryLoader] Invalid item properties!"
                );

                return false;
            }

            // ==============================
            // DATABASE LOOKUP
            // ==============================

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

            // ==============================
            // RESTORE INSTANCE
            // ==============================

            ItemInstance item = new ItemInstance
            {
                instanceId = instanceGuid.ToString("D"),
                itemId = savedSlot.itemId,
                rarity = savedSlot.rarity,
                upgradeLevel = savedSlot.upgradeLevel
            };

            if (!item.IsValid(database))
            {
                Debug.LogError(
                    "[InventoryLoader] Invalid item instance: " +
                    savedSlot.itemId
                );

                return false;
            }

            // ==============================
            // RESTORE STACK
            // ==============================

            ItemStack stack = new ItemStack(
                item,
                savedSlot.amount
            );

            if (!stack.IsValid(database))
            {
                Debug.LogError(
                    "[InventoryLoader] Invalid stack: " +
                    savedSlot.itemId +
                    ", amount: " +
                    savedSlot.amount
                );

                return false;
            }

            // ==============================
            // RESTORE ORIGINAL SLOT
            // ==============================

            InventorySlot targetSlot =
                loadedInventory.GetSlot(
                    savedSlot.slotIndex
                );

            if (targetSlot == null ||
                !targetSlot.IsEmpty)
            {
                Debug.LogError(
                    "[InventoryLoader] Invalid target slot!"
                );

                return false;
            }

            targetSlot.stack = stack;
        }

        // Publish only a fully validated inventory.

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

    // ==============================
    // STRUCTURE VALIDATION
    // ==============================

    private static bool ValidateStructure(
        InventorySaveData save)
    {
        if (save == null)
            return false;

        if (save.saveVersion !=
            InventorySerializer.CurrentSaveVersion)
        {
            Debug.LogError(
                "[InventoryLoader] Unsupported save version!"
            );

            return false;
        }

        if (save.backpackCapacity <
                InventoryData.DefaultCapacity ||
            save.backpackCapacity >
                InventoryData.MaxBackpackCapacity)
        {
            Debug.LogError(
                "[InventoryLoader] Invalid backpack capacity!"
            );

            return false;
        }

        if (save.slots == null)
        {
            Debug.LogError(
                "[InventoryLoader] Missing slot list!"
            );

            return false;
        }

        int totalCapacity =
            save.backpackCapacity +
            InventoryData.HotbarCapacity;

        if (save.slots.Count > totalCapacity)
        {
            Debug.LogError(
                "[InventoryLoader] Too many saved slots!"
            );

            return false;
        }

        return true;
    }
}