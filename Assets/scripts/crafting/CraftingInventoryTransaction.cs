using System.Collections.Generic;

public static class CraftingInventoryTransaction
{
    public static CraftingResult TryCraft(
        PlayerInventory inventory,
        CraftingDatabase database,
        int firstIndex,
        int secondIndex,
        int thirdIndex,
        InventorySlotNetworkData firstExpected,
        InventorySlotNetworkData secondExpected,
        InventorySlotNetworkData thirdExpected,
        out CraftingRecipeData recipe,
        out ItemInstance result,
        CraftingStationLevel stationLevel =
            CraftingStationLevel.Level0)
    {
        recipe = null;
        result = null;

        if (inventory == null ||
            !inventory.IsServer ||
            !inventory.IsSpawned)
            return CraftingResult.InvalidPlayer;

        if (!inventory.CanModifyInventory)
            return CraftingResult.InventoryLocked;

        if (!CraftingStationBonuses.IsValidLevel(
            stationLevel))
            return CraftingResult.InvalidStation;

        if (database == null ||
            !database.IsDatabaseValid())
            return CraftingResult.InvalidDatabase;

        int[] indices =
        {
            firstIndex,
            secondIndex,
            thirdIndex
        };

        InventorySlotNetworkData[] expected =
        {
            firstExpected,
            secondExpected,
            thirdExpected
        };

        HashSet<int> usedIndices = new();

        ItemStack[] ingredients = new ItemStack[3];

        for (int i = 0; i < 3; i++)
        {
            int index = indices[i];

            if (index < 0 ||
                index >= inventory.Capacity)
                return CraftingResult.InvalidIngredients;

            if (!usedIndices.Add(index))
                return CraftingResult.DuplicateEssences;

            if (!inventory.GetSyncedSlot(index)
                .Equals(expected[i]))
                return CraftingResult.InventoryChanged;

            InventorySlot slot =
                inventory.GetSlot(index);

            if (slot == null || slot.IsEmpty)
                return CraftingResult.NotEnoughMaterials;

            if (!slot.stack.IsValid(
                database.ItemDatabase))
                return CraftingResult.InvalidIngredients;

            ingredients[i] = slot.stack;
        }

        CraftingResult validation =
            CraftingManager.ValidateCombination(
                ingredients[0].item,
                ingredients[1].item,
                ingredients[2].item,
                database,
                out recipe
            );

        if (validation != CraftingResult.Success)
            return validation;

        int destination = -1;

        for (int i = 0; i < inventory.Capacity; i++)
        {
            InventorySlot slot =
                inventory.GetSlot(i);

            if (slot == null)
                return CraftingResult.InternalError;

            if (slot.IsEmpty ||
                (usedIndices.Contains(i) &&
                 slot.stack.amount == 1))
            {
                destination = i;
                break;
            }
        }

        if (destination < 0)
            return CraftingResult.InventoryFull;

        CraftingResult creation =
            CraftingManager.TryCreateResult(
                ingredients[0].item,
                ingredients[1].item,
                ingredients[2].item,
                database,
                out result,
                out recipe,
                stationLevel
            );

        if (creation != CraftingResult.Success)
            return creation;

        if (!InventoryDuplicateGuard.IsInstanceAvailable(
            result.instanceId))
        {
            result = null;
            return CraftingResult.InternalError;
        }

        if (!inventory.CanModifyInventory)
        {
            result = null;
            return CraftingResult.InventoryLocked;
        }

        for (int i = 0; i < indices.Length; i++)
        {
            if (!InventorySlotNetworkData
                .FromSlot(inventory.GetSlot(indices[i]))
                .Equals(expected[i]))
            {
                result = null;
                return CraftingResult.InventoryChanged;
            }
        }

        Dictionary<int, ItemStack> originalSlots = new();

        foreach (int index in indices)
        {
            originalSlots.Add(
                index,
                Clone(inventory.GetSlot(index).stack)
            );
        }

        if (!originalSlots.ContainsKey(destination))
        {
            originalSlots.Add(
                destination,
                Clone(inventory.GetSlot(destination).stack)
            );
        }

        try
        {
            foreach (int index in indices)
            {
                InventorySlot slot =
                    inventory.GetSlot(index);

                ItemStack remaining = Clone(slot.stack);

                remaining.amount--;

                slot.stack = remaining.amount > 0
                    ? remaining
                    : null;
            }

            inventory.GetSlot(destination).stack =
                new ItemStack(result, 1);

            foreach (int index in originalSlots.Keys)
            {
                inventory.NetworkSlots[index] =
                    InventorySlotNetworkData.FromSlot(
                        inventory.GetSlot(index)
                    );
            }

            return CraftingResult.Success;
        }
        catch (System.Exception exception)
        {
            UnityEngine.Debug.LogException(exception);

            foreach (var entry in originalSlots)
            {
                inventory.GetSlot(entry.Key).stack =
                    entry.Value;
            }

            foreach (int index in originalSlots.Keys)
            {
                inventory.NetworkSlots[index] =
                    InventorySlotNetworkData.FromSlot(
                        inventory.GetSlot(index)
                    );
            }

            result = null;

            return CraftingResult.InternalError;
        }
    }

    private static ItemStack Clone(ItemStack source)
    {
        if (source == null || source.item == null)
            return null;

        ItemInstance item = new ItemInstance
        {
            instanceId = source.item.instanceId,
            itemId = source.item.itemId,
            rarity = source.item.rarity,
            upgradeLevel = source.item.upgradeLevel,
            quality = source.item.quality
        };

        return new ItemStack(item, source.amount);
    }
}