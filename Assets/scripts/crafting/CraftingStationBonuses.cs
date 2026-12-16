using System;
using UnityEngine;

public static class CraftingStationBonuses
{
    public const int MaxStationLevel = 3;

    public static bool IsValidLevel(
        CraftingStationLevel level)
    {
        return Enum.IsDefined(
            typeof(CraftingStationLevel),
            level
        );
    }

    // ==============================
    // UPGRADE STATION
    // ==============================

    public static int GetMaxUpgradeLevel(
        CraftingStationLevel level)
    {
        switch (level)
        {
            case CraftingStationLevel.Level0:
                return 2;

            case CraftingStationLevel.Level1:
                return 5;

            case CraftingStationLevel.Level2:
                return 8;

            case CraftingStationLevel.Level3:
                return 10;

            default:
                return 0;
        }
    }

    public static bool CanUpgradeItem(
        CraftingStationLevel level,
        int currentUpgrade)
    {
        if (!IsValidLevel(level) ||
            currentUpgrade < 0 ||
            currentUpgrade >=
                ItemInstance.MaxUpgradeLevel)
            return false;

        return currentUpgrade <
            GetMaxUpgradeLevel(level);
    }

    public static float GetUpgradeSuccessBonus(
        CraftingStationLevel level)
    {
        switch (level)
        {
            case CraftingStationLevel.Level2:
                return 10f;

            case CraftingStationLevel.Level3:
                return 20f;

            default:
                return 0f;
        }
    }

    public static float GetDowngradeReduction(
        CraftingStationLevel level)
    {
        switch (level)
        {
            case CraftingStationLevel.Level2:
                return 10f;

            case CraftingStationLevel.Level3:
                return 20f;

            default:
                return 0f;
        }
    }

    // ==============================
    // ESSENCE EXTRACTOR
    // ==============================

    public static int GetEssenceMaterialCost(
        CraftingStationLevel level)
    {
        switch (level)
        {
            case CraftingStationLevel.Level0:
                return 12;

            case CraftingStationLevel.Level1:
                return 10;

            case CraftingStationLevel.Level2:
                return 8;

            case CraftingStationLevel.Level3:
                return 6;

            default:
                return 0;
        }
    }

    // ==============================
    // ALCHEMY TABLE
    // ==============================

    public static int GetAlchemyBaseYield(
        CraftingStationLevel level)
    {
        switch (level)
        {
            case CraftingStationLevel.Level0:
                return 3;

            case CraftingStationLevel.Level1:
                return 4;

            case CraftingStationLevel.Level2:
                return 5;

            case CraftingStationLevel.Level3:
                return 6;

            default:
                return 0;
        }
    }

    public static int GetAlchemyRecipeYield(
        CraftingStationLevel level,
        int originalYield)
    {
        if (!IsValidLevel(level) ||
            originalYield <= 0)
            return 0;

        return Mathf.Max(
            1,
            originalYield +
            GetAlchemyBaseYield(level) - 4
        );
    }

    // ==============================
    // FORGE
    // ==============================

    public static float[] GetForgeBaseChances(
        CraftingStationLevel level)
    {
        switch (level)
        {
            case CraftingStationLevel.Level0:
                return new float[]
                {
                    70f, 20f, 7f, 2.5f, 0.5f
                };

            case CraftingStationLevel.Level1:
                return new float[]
                {
                    60f, 25f, 10f, 4f, 1f
                };

            case CraftingStationLevel.Level2:
                return new float[]
                {
                    50f, 28f, 14f, 6f, 2f
                };

            case CraftingStationLevel.Level3:
                return new float[]
                {
                    40f, 30f, 18f, 8f, 4f
                };

            default:
                return null;
        }
    }

    // ==============================
    // CONSTRUCTION TABLE
    // ==============================

    public static float GetConstructionMultiplier(
        CraftingStationLevel level)
    {
        switch (level)
        {
            case CraftingStationLevel.Level0:
            case CraftingStationLevel.Level1:
                return 1f;

            case CraftingStationLevel.Level2:
                return 0.9f;

            case CraftingStationLevel.Level3:
                return 0.8f;

            default:
                return 1f;
        }
    }

    public static int GetConstructionCost(
        CraftingStationLevel level,
        int originalCost)
    {
        if (originalCost <= 0 ||
            !IsValidLevel(level))
            return 0;

        decimal multiplier =
            (decimal)GetConstructionMultiplier(level);

        return Math.Max(
            1,
            (int)Math.Ceiling(
                originalCost * multiplier
            )
        );
    }
}