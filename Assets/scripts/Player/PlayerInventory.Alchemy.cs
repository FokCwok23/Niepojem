using System;
using System.Collections.Generic;
using UnityEngine;

public partial class PlayerInventory
{
    private bool alchemyOperationInProgress;

    public AlchemyResult TryBrewPotions(
        AlchemyRecipeData recipe,
        AlchemyDatabase alchemyDatabase,
        int quantity,
        bool highestQualityFirst,
        out int producedAmount)
    {
        producedAmount = 0;

        if (!IsServer || !IsSpawned)
            return AlchemyResult.InvalidPlayer;

        if (!CanModifyInventory ||
            alchemyOperationInProgress)
            return AlchemyResult.InventoryLocked;

        if (alchemyDatabase == null ||
            !alchemyDatabase.IsDatabaseValid() ||
            alchemyDatabase.ItemDatabase != database)
            return AlchemyResult.InvalidDatabase;

        if (recipe == null ||
            !recipe.IsValidRecipe() ||
            alchemyDatabase.GetRecipe(
                recipe.recipeId) != recipe)
            return AlchemyResult.InvalidRecipe;

        if (quantity < 1 ||
            quantity > AlchemyProductionPlanner.MaxBatch)
            return AlchemyResult.InvalidQuantity;

        alchemyOperationInProgress = true;

        try
        {
            return ExecuteAlchemyTransaction(
                recipe,
                quantity,
                highestQualityFirst,
                out producedAmount
            );
        }
        finally
        {
            alchemyOperationInProgress = false;
        }
    }

    private AlchemyResult ExecuteAlchemyTransaction(
        AlchemyRecipeData recipe,
        int quantity,
        bool highestQualityFirst,
        out int producedAmount)
    {
        producedAmount = 0;

        int capacity = Capacity;

        if (capacity <= 0)
            return AlchemyResult.InvalidPlayer;

        ItemStack[] original = new ItemStack[capacity];

        ItemStack[] working = new ItemStack[capacity];

        InventorySlotNetworkData[] snapshots =
            new InventorySlotNetworkData[capacity];

        HashSet<string> instanceIds =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase
            );

        // COPY INVENTORY

        for (int i = 0; i < capacity; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);

            if (slot == null)
                return AlchemyResult.InternalError;

            snapshots[i] =
                InventorySlotNetworkData.FromSlot(slot);

            if (slot.IsEmpty)
                continue;

            if (!slot.stack.IsValid(database))
                return AlchemyResult.InternalError;

            if (!instanceIds.Add(
                slot.stack.item.instanceId))
                return AlchemyResult.InternalError;

            original[i] = CloneAlchemyStack(slot.stack);
            working[i] = CloneAlchemyStack(slot.stack);
        }

        // PREPARE PRODUCTION PLAN

        AlchemyResult planning =
            AlchemyProductionPlanner.TryPlan(
                recipe,
                snapshots,
                quantity,
                highestQualityFirst,
                out int[] consumption,
                out int outputAmount
            );

        if (planning != AlchemyResult.Success)
            return planning;

        // CONSUME MATERIALS IN TEMPORARY INVENTORY

        for (int i = 0; i < capacity; i++)
        {
            if (consumption[i] <= 0)
                continue;

            if (working[i] == null ||
                working[i].amount < consumption[i])
                return AlchemyResult.InternalError;

            working[i].amount -= consumption[i];

            if (working[i].amount == 0)
                working[i] = null;
        }

        // MERGE POTIONS INTO EXISTING STACKS

        ItemData resultData = recipe.resultItem;

        int remaining = outputAmount;

        for (int i = 0;
             i < capacity && remaining > 0;
             i++)
        {
            ItemStack stack = working[i];

            if (stack == null ||
                stack.item == null)
                continue;

            if (stack.item.itemId != resultData.itemId ||
                stack.item.rarity != resultData.rarity ||
                stack.item.upgradeLevel != 0 ||
                stack.item.quality != ItemQuality.Normal)
                continue;

            int freeSpace =
                stack.GetFreeSpace(database);

            if (freeSpace <= 0)
                continue;

            int added = Math.Min(
                freeSpace,
                remaining
            );

            stack.amount += added;

            remaining -= added;
        }

        // CREATE NEW POTION STACKS

        for (int i = 0;
             i < capacity && remaining > 0;
             i++)
        {
            if (working[i] != null)
                continue;

            ItemInstance item =
                ItemInstance.Create(
                    resultData,
                    ItemQuality.Normal
                );

            if (item == null ||
                !item.IsValid(database))
                return AlchemyResult.InternalError;

            if (!InventoryDuplicateGuard
                .IsInstanceAvailable(item.instanceId))
                return AlchemyResult.InternalError;

            if (!instanceIds.Add(item.instanceId))
                return AlchemyResult.InternalError;

            int added = Math.Min(
                remaining,
                resultData.StackLimit
            );

            working[i] = new ItemStack(
                item,
                added
            );

            remaining -= added;
        }

        if (remaining > 0)
            return AlchemyResult.InventoryFull;

        // FINAL VALIDATION

        HashSet<string> finalIds =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase
            );

        for (int i = 0; i < capacity; i++)
        {
            ItemStack stack = working[i];

            if (stack == null)
                continue;

            if (!stack.IsValid(database) ||
                !finalIds.Add(stack.item.instanceId))
                return AlchemyResult.InternalError;
        }

        if (!CanModifyInventory ||
            Capacity != capacity)
            return AlchemyResult.InventoryLocked;

        for (int i = 0; i < capacity; i++)
        {
            InventorySlotNetworkData current =
                InventorySlotNetworkData.FromSlot(
                    inventory.GetSlot(i)
                );

            if (!current.Equals(snapshots[i]))
                return AlchemyResult.InventoryLocked;
        }

        // COMMIT TRANSACTION

        try
        {
            for (int i = 0; i < capacity; i++)
            {
                inventory.GetSlot(i).stack =
                    working[i];
            }

            SynchronizeInventory();

            producedAmount = outputAmount;

            Debug.Log(
                "[Alchemy] Player " + OwnerClientId +
                " created " + producedAmount + "x " +
                resultData.itemName
            );

            return AlchemyResult.Success;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);

            // RESTORE INVENTORY

            for (int i = 0; i < capacity; i++)
            {
                inventory.GetSlot(i).stack =
                    original[i];
            }

            try
            {
                SynchronizeInventory();
            }
            catch (Exception rollbackException)
            {
                Debug.LogException(rollbackException);
            }

            producedAmount = 0;

            return AlchemyResult.InternalError;
        }
    }

    private static ItemStack CloneAlchemyStack(
        ItemStack source)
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

        return new ItemStack(
            item,
            source.amount
        );
    }
}