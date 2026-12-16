using UnityEngine;

public static class CraftingManager
{
    public static CraftingResult ValidateCombination(
        ItemInstance first,
        ItemInstance second,
        ItemInstance third,
        CraftingDatabase database,
        out CraftingRecipeData recipe)
    {
        recipe = null;

        if (database == null ||
            !database.IsDatabaseValid())
            return CraftingResult.InvalidDatabase;

        ItemDatabase items = database.ItemDatabase;

        if (first == null ||
            second == null ||
            third == null)
            return CraftingResult.InvalidIngredients;

        if (!first.IsValid(items) ||
            !second.IsValid(items) ||
            !third.IsValid(items))
            return CraftingResult.InvalidIngredients;

        EssenceData a = first.GetData(items) as EssenceData;
        EssenceData b = second.GetData(items) as EssenceData;
        EssenceData c = third.GetData(items) as EssenceData;

        if (a == null || b == null || c == null)
            return CraftingResult.InvalidIngredients;

        if (a.tier != b.tier || a.tier != c.tier)
            return CraftingResult.DifferentTiers;

        if (a.itemId == b.itemId ||
            a.itemId == c.itemId ||
            b.itemId == c.itemId)
            return CraftingResult.DuplicateEssences;

        if (!EssenceCombinationValidator.IsValid(
            first, second, third, items))
            return CraftingResult.InvalidIngredients;

        recipe = database.FindRecipe(a, b, c);

        if (recipe == null)
            return CraftingResult.RecipeNotFound;

        return CraftingResult.Success;
    }

    public static CraftingResult TryCreateResult(
        ItemInstance first,
        ItemInstance second,
        ItemInstance third,
        CraftingDatabase database,
        out ItemInstance result,
        out CraftingRecipeData recipe,
        CraftingStationLevel stationLevel =
            CraftingStationLevel.Level0)
    {
        result = null;
        recipe = null;

        if (!CraftingStationBonuses.IsValidLevel(
            stationLevel))
            return CraftingResult.InvalidStation;

        CraftingResult validation =
            ValidateCombination(
                first,
                second,
                third,
                database,
                out recipe
            );

        if (validation != CraftingResult.Success)
            return validation;

        int totalQuality =
            EssenceCombinationValidator.GetTotalQuality(
                first,
                second,
                third
            );

        if (!StationRarityCalculator.TryRollRarity(
            totalQuality,
            stationLevel,
            out ItemRarity rarity))
            return CraftingResult.InternalError;

        ItemInstance item =
            ItemInstance.Create(recipe.resultItem);

        if (item == null)
            return CraftingResult.InternalError;

        item.rarity = rarity;
        item.upgradeLevel = 0;
        item.quality = ItemQuality.Normal;

        if (!item.IsValid(database.ItemDatabase))
            return CraftingResult.InternalError;

        result = item;

        return CraftingResult.Success;
    }
}