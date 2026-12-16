using UnityEngine;

public static class StationRarityCalculator
{
    private static readonly ItemRarity[] rarityOrder =
    {
        ItemRarity.Common,
        ItemRarity.Uncommon,
        ItemRarity.Rare,
        ItemRarity.Epic,
        ItemRarity.Legendary
    };

    private static readonly float[,] qualityBonuses =
    {
        { 0f,   0f, 0f, 0f,   0f },
        { -6f,  3f, 2f, 0.5f, 0.5f },
        { -12f, 5f, 4f, 2f,   1f },
        { -18f, 7f, 6f, 3f,   2f }
    };

    public static bool TryGetChances(
        int totalQuality,
        CraftingStationLevel stationLevel,
        out float[] chances)
    {
        chances = null;

        if (totalQuality < 0 ||
            totalQuality > 9 ||
            !CraftingStationBonuses.IsValidLevel(
                stationLevel))
            return false;

        float[] baseChances =
            CraftingStationBonuses.GetForgeBaseChances(
                stationLevel
            );

        if (baseChances == null ||
            baseChances.Length != 5)
            return false;

        float qualityPosition = totalQuality / 3f;

        int lower = Mathf.FloorToInt(qualityPosition);

        int upper = Mathf.Min(lower + 1, 3);

        float interpolation = qualityPosition - lower;

        chances = new float[5];

        float sum = 0f;

        for (int i = 0; i < 5; i++)
        {
            float bonus = Mathf.Lerp(
                qualityBonuses[lower, i],
                qualityBonuses[upper, i],
                interpolation
            );

            chances[i] = Mathf.Max(
                0f,
                baseChances[i] + bonus
            );

            sum += chances[i];
        }

        if (sum <= 0f)
        {
            chances = null;
            return false;
        }

        for (int i = 0; i < 5; i++)
        {
            chances[i] =
                chances[i] / sum * 100f;
        }

        return true;
    }

    public static bool TryRollRarity(
        int totalQuality,
        CraftingStationLevel stationLevel,
        out ItemRarity rarity)
    {
        rarity = ItemRarity.Common;

        if (!TryGetChances(
            totalQuality,
            stationLevel,
            out float[] chances))
            return false;

        float roll = Mathf.Min(
            Random.value * 100f,
            99.99999f
        );

        float cumulative = 0f;

        for (int i = 0; i < chances.Length; i++)
        {
            cumulative += chances[i];

            if (roll < cumulative)
            {
                rarity = rarityOrder[i];
                return true;
            }
        }

        rarity = ItemRarity.Legendary;

        return true;
    }
}