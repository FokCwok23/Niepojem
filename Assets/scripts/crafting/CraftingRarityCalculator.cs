using UnityEngine;

public static class CraftingRarityCalculator
{
    public const int MinTotalQuality = 0;
    public const int MaxTotalQuality = 9;

    private static readonly ItemRarity[] Rarities =
    {
        ItemRarity.Common,
        ItemRarity.Uncommon,
        ItemRarity.Rare,
        ItemRarity.Epic,
        ItemRarity.Legendary
    };

    private static readonly float[,] ChanceTable =
    {
        { 60f, 25f, 10f, 4f,   1f   },
        { 54f, 28f, 12f, 4.5f, 1.5f },
        { 48f, 30f, 14f, 6f,   2f   },
        { 42f, 32f, 16f, 7f,   3f   }
    };

    public static bool IsValidTotalQuality(
        int totalQuality)
    {
        return totalQuality >= MinTotalQuality &&
            totalQuality <= MaxTotalQuality;
    }

    public static float[] GetChances(
        int totalQuality)
    {
        if (!IsValidTotalQuality(totalQuality))
            return null;

        int lowerIndex = Mathf.Min(
            totalQuality / 3,
            2
        );

        int upperIndex = lowerIndex + 1;

        float interpolation =
            (totalQuality - lowerIndex * 3) / 3f;

        float[] result = new float[Rarities.Length];

        for (int i = 0; i < result.Length; i++)
        {
            result[i] = Mathf.Lerp(
                ChanceTable[lowerIndex, i],
                ChanceTable[upperIndex, i],
                interpolation
            );
        }

        return result;
    }

    public static float GetChance(
        ItemRarity rarity,
        int totalQuality)
    {
        float[] chances = GetChances(totalQuality);

        if (chances == null)
            return 0f;

        for (int i = 0; i < Rarities.Length; i++)
        {
            if (Rarities[i] == rarity)
                return chances[i];
        }

        return 0f;
    }

    public static bool TryRollRarity(
        int totalQuality,
        out ItemRarity rarity)
    {
        rarity = ItemRarity.Common;

        float[] chances = GetChances(totalQuality);

        if (chances == null)
            return false;

        float roll = Random.Range(0f, 100f);
        float cumulative = 0f;

        for (int i = 0; i < chances.Length; i++)
        {
            cumulative += chances[i];

            if (roll < cumulative)
            {
                rarity = Rarities[i];
                return true;
            }
        }

        rarity = ItemRarity.Legendary;

        return true;
    }

    public static bool TryRollRarity(
        ItemInstance first,
        ItemInstance second,
        ItemInstance third,
        ItemDatabase database,
        out ItemRarity rarity)
    {
        rarity = ItemRarity.Common;

        if (!EssenceCombinationValidator.IsValid(
            first,
            second,
            third,
            database))
            return false;

        int totalQuality =
            EssenceCombinationValidator.GetTotalQuality(
                first,
                second,
                third
            );

        return TryRollRarity(
            totalQuality,
            out rarity
        );
    }
}