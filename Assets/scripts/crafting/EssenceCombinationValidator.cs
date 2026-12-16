using System;

public static class EssenceCombinationValidator
{
    public const int IngredientCount = 3;

    public static bool IsValid(
        EssenceData first,
        EssenceData second,
        EssenceData third)
    {
        if (first == null ||
            second == null ||
            third == null)
            return false;

        if (!first.IsValidEssence() ||
            !second.IsValidEssence() ||
            !third.IsValidEssence())
            return false;

        if (first.tier != second.tier ||
            first.tier != third.tier)
            return false;

        if (first.tier < ItemTier.T1 ||
            first.tier > ItemTier.T4)
            return false;

        if (first.itemId == second.itemId ||
            first.itemId == third.itemId ||
            second.itemId == third.itemId)
            return false;

        if (first.SourceMaterial.itemId ==
            second.SourceMaterial.itemId ||
            first.SourceMaterial.itemId ==
            third.SourceMaterial.itemId ||
            second.SourceMaterial.itemId ==
            third.SourceMaterial.itemId)
            return false;

        return true;
    }

    public static bool IsValid(
        ItemInstance first,
        ItemInstance second,
        ItemInstance third,
        ItemDatabase database)
    {
        if (database == null ||
            first == null ||
            second == null ||
            third == null)
            return false;

        if (!first.IsValid(database) ||
            !second.IsValid(database) ||
            !third.IsValid(database))
            return false;

        if (string.Equals(
                first.instanceId,
                second.instanceId,
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                first.instanceId,
                third.instanceId,
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                second.instanceId,
                third.instanceId,
                StringComparison.OrdinalIgnoreCase))
            return false;

        EssenceData firstData =
            first.GetData(database) as EssenceData;

        EssenceData secondData =
            second.GetData(database) as EssenceData;

        EssenceData thirdData =
            third.GetData(database) as EssenceData;

        return IsValid(
            firstData,
            secondData,
            thirdData
        );
    }

    public static string GetKey(
        EssenceData first,
        EssenceData second,
        EssenceData third)
    {
        if (!IsValid(first, second, third))
            return string.Empty;

        return Encode(first.itemId) +
            Encode(second.itemId) +
            Encode(third.itemId);
    }

    private static string Encode(string value)
    {
        return value.Length + ":" + value;
    }

    public static int GetTotalQuality(
        ItemInstance first,
        ItemInstance second,
        ItemInstance third)
    {
        if (first == null ||
            second == null ||
            third == null)
            return -1;

        if (!ItemInstance.IsValidQuality(first.quality) ||
            !ItemInstance.IsValidQuality(second.quality) ||
            !ItemInstance.IsValidQuality(third.quality))
            return -1;

        return (int)first.quality +
            (int)second.quality +
            (int)third.quality;
    }
}