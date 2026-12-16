using System;

public static class UpgradeMaterialPlanner
{
    private static bool IsMatchingMaterial(
        ItemData material,
        InventorySlotNetworkData slot)
    {
        if (material == null ||
            slot.IsEmpty ||
            slot.Amount <= 0)
            return false;

        if (!string.Equals(
            slot.ItemId.ToString(),
            material.itemId,
            StringComparison.Ordinal))
            return false;

        if (slot.Quality < 0 ||
            slot.Quality > 3)
            return false;

        if (!material.SupportsQuality &&
            slot.Quality != 0)
            return false;

        return true;
    }

    public static int GetAvailableAmount(
        ItemData material,
        InventorySlotNetworkData[] slots)
    {
        if (material == null || slots == null)
            return 0;

        long total = 0;

        foreach (InventorySlotNetworkData slot in slots)
        {
            if (!IsMatchingMaterial(material, slot))
                continue;

            total += slot.Amount;
        }

        return (int)Math.Min(
            total,
            int.MaxValue
        );
    }

    public static int GetAvailableAmountByQuality(
        ItemData material,
        InventorySlotNetworkData[] slots,
        ItemQuality quality)
    {
        if (material == null || slots == null)
            return 0;

        int qualityLevel = (int)quality;

        if (qualityLevel < 0 ||
            qualityLevel > 3)
            return 0;

        long total = 0;

        foreach (InventorySlotNetworkData slot in slots)
        {
            if (!IsMatchingMaterial(material, slot))
                continue;

            if (slot.Quality != qualityLevel)
                continue;

            total += slot.Amount;
        }

        return (int)Math.Min(
            total,
            int.MaxValue
        );
    }

    public static bool HasRequiredMaterials(
        UpgradeRecipeData recipe,
        UpgradeSettings settings,
        int currentLevel,
        InventorySlotNetworkData[] slots)
    {
        return TryPlan(
            recipe,
            settings,
            currentLevel,
            slots,
            out _,
            out _
        ) == UpgradeResult.Success;
    }

    public static UpgradeResult TryPlan(
        UpgradeRecipeData recipe,
        UpgradeSettings settings,
        int currentLevel,
        InventorySlotNetworkData[] slots,
        out int[] consumption,
        out int[] requiredAmounts)
    {
        consumption = Array.Empty<int>();
        requiredAmounts = Array.Empty<int>();

        if (recipe == null ||
            !recipe.IsValidRecipe())
            return UpgradeResult.InvalidRecipe;

        if (settings == null ||
            !settings.IsValidSettings())
            return UpgradeResult.InvalidDatabase;

        if (currentLevel < 0 ||
            currentLevel > ItemInstance.MaxUpgradeLevel)
            return UpgradeResult.InvalidItem;

        if (currentLevel ==
            ItemInstance.MaxUpgradeLevel)
            return UpgradeResult.MaxUpgradeReached;

        if (slots == null)
            return UpgradeResult.InternalError;

        int ingredientCount =
            recipe.ingredients.Count;

        int[] plannedConsumption =
            new int[slots.Length];

        int[] plannedRequiredAmounts =
            new int[ingredientCount];

        // Calculate every ingredient cost first.
        for (int ingredientIndex = 0;
             ingredientIndex < ingredientCount;
             ingredientIndex++)
        {
            int required =
                recipe.GetRequiredAmount(
                    settings,
                    currentLevel,
                    ingredientIndex
                );

            if (required <= 0)
                return UpgradeResult.InvalidRecipe;

            plannedRequiredAmounts[ingredientIndex] =
                required;
        }

        requiredAmounts = plannedRequiredAmounts;

        // Verify all required materials.
        for (int ingredientIndex = 0;
             ingredientIndex < ingredientCount;
             ingredientIndex++)
        {
            UpgradeIngredient ingredient =
                recipe.ingredients[ingredientIndex];

            int available =
                GetAvailableAmount(
                    ingredient.material,
                    slots
                );

            if (available <
                plannedRequiredAmounts[ingredientIndex])
            {
                return UpgradeResult.NotEnoughMaterials;
            }
        }

        // Prepare consumption without modifying inventory.
        for (int ingredientIndex = 0;
             ingredientIndex < ingredientCount;
             ingredientIndex++)
        {
            UpgradeIngredient ingredient =
                recipe.ingredients[ingredientIndex];

            int remaining =
                plannedRequiredAmounts[ingredientIndex];

            // Lowest quality first.
            for (int quality = 0;
                 quality <= 3;
                 quality++)
            {
                for (int slotIndex = 0;
                     slotIndex < slots.Length;
                     slotIndex++)
                {
                    if (remaining <= 0)
                        break;

                    InventorySlotNetworkData slot =
                        slots[slotIndex];

                    if (!IsMatchingMaterial(
                        ingredient.material,
                        slot))
                        continue;

                    if (slot.Quality != quality)
                        continue;

                    int availableInSlot =
                        slot.Amount -
                        plannedConsumption[slotIndex];

                    if (availableInSlot <= 0)
                        continue;

                    int amountToConsume =
                        Math.Min(
                            remaining,
                            availableInSlot
                        );

                    plannedConsumption[slotIndex] +=
                        amountToConsume;

                    remaining -= amountToConsume;
                }

                if (remaining <= 0)
                    break;
            }

            if (remaining > 0)
                return UpgradeResult.NotEnoughMaterials;
        }

        consumption = plannedConsumption;

        return UpgradeResult.Success;
    }
}