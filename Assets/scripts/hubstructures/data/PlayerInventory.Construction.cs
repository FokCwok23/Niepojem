using System;
using System.Collections.Generic;
using UnityEngine;

public partial class PlayerInventory
{
    private bool hubConstructionInProgress;

    public int GetConstructionMaterialAmount(string itemId)
    {
        if (!IsSpawned || !IsOwner)
            return 0;

        long total = 0;

        for (int i = 0; i < GetSyncedCapacity(); i++)
        {
            InventorySlotNetworkData slot = GetSyncedSlot(i);

            if (slot.IsEmpty)
                continue;

            if (slot.ItemId.ToString() == itemId)
                total += slot.Amount;
        }

        return (int)Math.Min(total, int.MaxValue);
    }

    public bool TryPayForConstruction(
        HUBStructure structure,
        ConstructionRecipeData recipe,
        IReadOnlyDictionary<string, int> costs)
    {
        if (!IsHost ||
            !CanModifyInventory ||
            hubConstructionInProgress ||
            structure == null ||
            recipe == null ||
            costs == null ||
            costs.Count == 0)
            return false;

        if (recipe.Structure != structure.Data ||
            !structure.IsInRange(transform) ||
            !recipe.MatchesState(
                structure.IsBuilt,
                structure.Level))
            return false;

        if (recipe.IsRestoration && !structure.CanRestore)
            return false;

        if (recipe.IsUpgrade && !structure.CanUpgrade)
            return false;

        Dictionary<int, ItemStack> originalSlots = new();
        Dictionary<int, ItemStack> plannedSlots = new();

        foreach (var cost in costs)
        {
            if (cost.Value <= 0 ||
                database.GetItem(cost.Key) == null)
                return false;

            int remaining = cost.Value;

            List<int> matchingSlots = new();

            for (int i = 0; i < Capacity; i++)
            {
                InventorySlot slot = inventory.GetSlot(i);

                if (slot == null)
                    return false;

                if (slot.IsEmpty)
                    continue;

                if (slot.stack.item.itemId != cost.Key)
                    continue;

                if (!slot.stack.IsValid(database))
                    return false;

                matchingSlots.Add(i);
            }

            // Consume lower-quality materials first.
            matchingSlots.Sort((a, b) =>
            {
                int qualityA =
                    (int)inventory.GetSlot(a).stack.item.quality;

                int qualityB =
                    (int)inventory.GetSlot(b).stack.item.quality;

                int result = qualityA.CompareTo(qualityB);

                return result != 0
                    ? result
                    : a.CompareTo(b);
            });

            foreach (int index in matchingSlots)
            {
                if (remaining <= 0)
                    break;

                ItemStack original =
                    inventory.GetSlot(index).stack;

                int removed = Mathf.Min(
                    original.amount,
                    remaining
                );

                originalSlots[index] = original;

                int newAmount = original.amount - removed;

                plannedSlots[index] = newAmount > 0
                    ? CloneStack(original, newAmount)
                    : null;

                remaining -= removed;
            }

            // No items are removed if materials are missing.
            if (remaining > 0)
                return false;
        }

        if (!CanModifyInventory)
            return false;

        hubConstructionInProgress = true;

        bool success = false;

        try
        {
            foreach (var change in plannedSlots)
            {
                inventory.GetSlot(change.Key).stack =
                    change.Value;
            }

            success = recipe.IsRestoration
                ? structure.State.BuildStation()
                : structure.State.UpgradeStationLevel();
        }
        catch (Exception exception)
        {
            success =
                structure != null &&
                structure.IsBuilt &&
                structure.VisualLevel == recipe.TargetLevel;

            Debug.LogException(exception, this);
        }
        finally
        {
            if (!success)
            {
                // Restore materials if construction failed.
                foreach (var original in originalSlots)
                {
                    inventory.GetSlot(original.Key).stack =
                        original.Value;
                }
            }

            // Release the transaction guard before
            // notifying inventory observers.
            hubConstructionInProgress = false;

            SynchronizeInventory();
        }

        return success;
    }
}