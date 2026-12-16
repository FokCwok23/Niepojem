using System;
using UnityEngine;

public static class UpgradeCalculator
{
    public static bool TryGetChances(
        UpgradeSettings settings,
        int currentLevel,
        UpgradeStationLevel stationLevel,
        out float successChance,
        out float failureChance,
        out float downgradeChance)
    {
        successChance = 0f;
        failureChance = 0f;
        downgradeChance = 0f;

        if (settings == null)
            return false;

        if (currentLevel < 0 ||
            currentLevel >= ItemInstance.MaxUpgradeLevel)
            return false;

        return settings.TryGetChances(
            currentLevel,
            stationLevel,
            out successChance,
            out failureChance,
            out downgradeChance);
    }

    public static bool TryRollOutcome(
        UpgradeSettings settings,
        int currentLevel,
        UpgradeStationLevel stationLevel,
        out UpgradeOutcome outcome)
    {
        outcome = UpgradeOutcome.Failure;

        float roll = UnityEngine.Random.value * 100f;

        return TryEvaluateRoll(
            settings,
            currentLevel,
            stationLevel,
            roll,
            out outcome);
    }

    public static bool TryEvaluateRoll(
        UpgradeSettings settings,
        int currentLevel,
        UpgradeStationLevel stationLevel,
        float roll,
        out UpgradeOutcome outcome)
    {
        outcome = UpgradeOutcome.Failure;

        if (float.IsNaN(roll) ||
            float.IsInfinity(roll) ||
            roll < 0f ||
            roll > 100f)
            return false;

        if (!TryGetChances(
            settings,
            currentLevel,
            stationLevel,
            out float successChance,
            out float failureChance,
            out float downgradeChance))
            return false;

        roll = Mathf.Min(roll, 99.99999f);

        if (roll < successChance)
        {
            outcome = UpgradeOutcome.Success;
        }
        else if (roll < successChance + failureChance)
        {
            outcome = UpgradeOutcome.Failure;
        }
        else
        {
            outcome = downgradeChance > 0f
                ? UpgradeOutcome.Downgrade
                : UpgradeOutcome.Failure;
        }

        return true;
    }

    public static int GetResultLevel(
        int currentLevel,
        UpgradeOutcome outcome)
    {
        if (currentLevel < 0 ||
            currentLevel >= ItemInstance.MaxUpgradeLevel)
            return -1;

        if (!Enum.IsDefined(
            typeof(UpgradeOutcome), outcome))
            return -1;

        switch (outcome)
        {
            case UpgradeOutcome.Success:
                return Mathf.Min(
                    currentLevel + 1,
                    ItemInstance.MaxUpgradeLevel);

            case UpgradeOutcome.Failure:
                return currentLevel;

            case UpgradeOutcome.Downgrade:
                return Mathf.Max(0, currentLevel - 1);

            default:
                return -1;
        }
    }

    public static float GetUpgradeMultiplier(int level)
    {
        if (level < 0 ||
            level > ItemInstance.MaxUpgradeLevel)
            return 0f;

        return 1f + level * 0.1f;
    }

    public static UpgradeResult GetUpgradeResult(
        UpgradeOutcome outcome)
    {
        switch (outcome)
        {
            case UpgradeOutcome.Success:
                return UpgradeResult.Success;

            case UpgradeOutcome.Failure:
                return UpgradeResult.Failure;

            case UpgradeOutcome.Downgrade:
                return UpgradeResult.Downgrade;

            default:
                return UpgradeResult.InternalError;
        }
    }
}