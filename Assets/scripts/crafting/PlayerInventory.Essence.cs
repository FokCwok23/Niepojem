using System;
using System.Collections.Generic;
using UnityEngine;

public partial class PlayerInventory
{
    private bool essenceOperationInProgress;

    public bool TryConvertEssence(
        EssenceData essence,
        ItemQuality quality,
        int quantity,
        CraftingStationLevel stationLevel)
    {
        if (!IsServer ||
            !IsSpawned ||
            !CanModifyInventory ||
            essenceOperationInProgress ||
            alchemyOperationInProgress ||
            upgradeOperationInProgress)
            return false;

        if (!CraftingStationBonuses.IsValidLevel(stationLevel))
            return false;

        if (essence == null ||
            !essence.IsValidEssence() ||
            !ItemInstance.IsValidQuality(quality) ||
            quantity < 1 ||
            quantity > 100)
            return false;

        essenceOperationInProgress = true;

        try
        {
            return ExecuteEssenceConversion(
                essence,
                quality,
                quantity,
                stationLevel
            );
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            return false;
        }
        finally
        {
            essenceOperationInProgress = false;
        }
    }

    private bool ExecuteEssenceConversion(
        EssenceData essence,
        ItemQuality quality,
        int quantity,
        CraftingStationLevel stationLevel)
    {
        ItemData material = essence.SourceMaterial;

        if (material == null ||
            database.GetItem(essence.itemId) != essence ||
            database.GetItem(material.itemId) != material)
            return false;

        int unitCost =
            CraftingStationBonuses.GetEssenceMaterialCost(
                stationLevel
            );

        if (unitCost <= 0)
            return false;

        int requiredAmount = unitCost * quantity;
        int remainingMaterials = requiredAmount;
        int capacity = Capacity;

        ItemStack[] originalSlots =
            new ItemStack[capacity];

        ItemStack[] plannedSlots =
            new ItemStack[capacity];

        InventorySlotNetworkData[] snapshots =
            new InventorySlotNetworkData[capacity];

        HashSet<string> originalIds =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase
            );

        for (int i = 0; i < capacity; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null)
                return false;

            snapshots[i] =
                InventorySlotNetworkData.FromSlot(slot);

            if (slot.IsEmpty)
                continue;

            if (!slot.stack.IsValid(database) ||
                !originalIds.Add(slot.stack.item.instanceId))
                return false;

            originalSlots[i] = CloneStack(
                slot.stack,
                slot.stack.amount
            );

            plannedSlots[i] = CloneStack(
                slot.stack,
                slot.stack.amount
            );
        }

        // Consume materials in the planned inventory.

        for (int i = 0; i < capacity; i++)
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

        // Create the output essence.

        ItemInstance outputItem =
            ItemInstance.Create(essence, quality);

        if (outputItem == null ||
            !outputItem.IsValid(database))
            return false;

        int remainingEssences = quantity;

        // Merge with existing stacks.

        for (int i = 0; i < capacity; i++)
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

            int freeSpace = stack.GetFreeSpace(database);

            if (freeSpace <= 0)
                continue;

            int transferred = Mathf.Min(
                remainingEssences,
                freeSpace
            );

            stack.amount += transferred;
            remainingEssences -= transferred;
        }

        // Create new stacks if necessary.

        for (int i = 0; i < capacity; i++)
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
                !newInstance.IsValid(database) ||
                !InventoryDuplicateGuard.IsInstanceAvailable(
                    newInstance.instanceId) ||
                !originalIds.Add(newInstance.instanceId))
                return false;

            plannedSlots[i] =
                new ItemStack(newInstance, amount);

            remainingEssences -= amount;
        }

        // Not enough inventory space.

        if (remainingEssences > 0)
            return false;

        HashSet<string> finalIds =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase
            );

        foreach (ItemStack stack in plannedSlots)
        {
            if (stack == null)
                continue;

            if (!stack.IsValid(database) ||
                !finalIds.Add(stack.item.instanceId))
                return false;
        }

        if (!CanModifyInventory || Capacity != capacity)
            return false;

        // Verify that the inventory has not changed.

        for (int i = 0; i < capacity; i++)
        {
            InventorySlotNetworkData current =
                InventorySlotNetworkData.FromSlot(
                    inventory.GetSlot(i)
                );

            if (!current.Equals(snapshots[i]))
                return false;
        }

        // Commit the transaction.

        try
        {
            for (int i = 0; i < capacity; i++)
            {
                inventory.GetSlot(i).stack =
                    plannedSlots[i];
            }

            SynchronizeInventory();

            Debug.Log(
                $"[Extractor] Station Level {(int)stationLevel}: " +
                $"{requiredAmount}x {material.itemName} " +
                $"+{(int)quality} -> " +
                $"{quantity}x {essence.itemName}"
            );

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);

            for (int i = 0; i < capacity; i++)
            {
                inventory.GetSlot(i).stack =
                    originalSlots[i];
            }

            try
            {
                SynchronizeInventory();
            }
            catch (Exception rollbackException)
            {
                Debug.LogException(rollbackException);
            }

            return false;
        }
    }
}