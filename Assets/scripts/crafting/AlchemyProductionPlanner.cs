using System;

public static class AlchemyProductionPlanner
{
    public const int MaxBatch = 100;

    public static AlchemyResult TryPlan(
        AlchemyRecipeData recipe,
        InventorySlotNetworkData[] slots,
        int quantity,
        bool highestQualityFirst,
        out int[] consumption,
        out int resultAmount,
        CraftingStationLevel stationLevel =
            CraftingStationLevel.Level0)
    {
        consumption = null;
        resultAmount = 0;

        if (recipe == null || !recipe.IsValidRecipe())
            return AlchemyResult.InvalidRecipe;

        if (!CraftingStationBonuses.IsValidLevel(stationLevel))
            return AlchemyResult.InvalidStation;

        if (quantity < 1 || quantity > MaxBatch)
            return AlchemyResult.InvalidQuantity;

        if (slots == null)
            return AlchemyResult.InvalidPlayer;

        consumption = new int[slots.Length];
        int[] consumedByQuality = new int[4];

        foreach (AlchemyIngredient ingredient in recipe.ingredients)
        {
            int remaining = ingredient.amount * quantity;

            for (int step = 0; step < 4; step++)
            {
                int quality = highestQualityFirst
                    ? 3 - step
                    : step;

                for (int i = 0;
                     i < slots.Length && remaining > 0;
                     i++)
                {
                    InventorySlotNetworkData slot = slots[i];

                    if (slot.IsEmpty ||
                        slot.ItemId.ToString() !=
                            ingredient.material.itemId ||
                        slot.Quality != quality)
                        continue;

                    int available = slot.Amount - consumption[i];

                    if (available <= 0)
                        continue;

                    int taken = Math.Min(available, remaining);

                    consumption[i] += taken;
                    consumedByQuality[quality] += taken;
                    remaining -= taken;
                }

                if (remaining <= 0)
                    break;
            }

            if (remaining > 0)
            {
                consumption = null;
                return AlchemyResult.NotEnoughMaterials;
            }
        }

        int baseYield =
            CraftingStationBonuses.GetAlchemyRecipeYield(
                stationLevel,
                recipe.resultAmount
            );

        resultAmount =
            AlchemyYieldCalculator.CalculateResult(
                baseYield * quantity,
                consumedByQuality
            );

        if (resultAmount <= 0)
            return AlchemyResult.InternalError;

        return AlchemyResult.Success;
    }

    public static int GetMaxQuantity(
        AlchemyRecipeData recipe,
        InventorySlotNetworkData[] slots)
    {
        if (recipe == null ||
            !recipe.IsValidRecipe() ||
            slots == null)
            return 0;

        int maximum = MaxBatch;

        foreach (AlchemyIngredient ingredient in recipe.ingredients)
        {
            long available = 0;

            foreach (InventorySlotNetworkData slot in slots)
            {
                if (slot.IsEmpty ||
                    slot.ItemId.ToString() !=
                        ingredient.material.itemId ||
                    slot.Quality < 0 ||
                    slot.Quality > 3)
                    continue;

                available += slot.Amount;
            }

            maximum = (int)Math.Min(
                maximum,
                available / ingredient.amount
            );
        }

        return maximum;
    }
}