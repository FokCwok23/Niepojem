using System;
using UnityEngine;

[Serializable]
public class UpgradeLevelData
{
    [Range(0, 9)]
    public int currentLevel;

    [Range(0f, 100f)]
    public float successChance = 100f;

    [Range(0f, 100f)]
    public float downgradeChance;

    [Min(1)]
    public int baseMaterialCost = 5;

    public int TargetLevel => currentLevel + 1;

    public float FailureChance =>
        Mathf.Max(
            0f,
            100f - successChance - downgradeChance
        );

    public UpgradeLevelData()
    {
    }

    public UpgradeLevelData(
        int currentLevel,
        float successChance,
        float downgradeChance,
        int baseMaterialCost)
    {
        this.currentLevel = currentLevel;
        this.successChance = successChance;
        this.downgradeChance = downgradeChance;
        this.baseMaterialCost = baseMaterialCost;
    }

    public bool IsValid()
    {
        if (currentLevel < 0 ||
            currentLevel >= ItemInstance.MaxUpgradeLevel)
            return false;

        if (float.IsNaN(successChance) ||
            float.IsInfinity(successChance))
            return false;

        if (float.IsNaN(downgradeChance) ||
            float.IsInfinity(downgradeChance))
            return false;

        if (successChance < 0f ||
            successChance > 100f)
            return false;

        if (downgradeChance < 0f ||
            downgradeChance > 100f)
            return false;

        if (successChance + downgradeChance > 100f)
            return false;

        if (currentLevel == 0 &&
            downgradeChance > 0f)
            return false;

        return baseMaterialCost > 0 &&
               baseMaterialCost <= 100000;
    }
}