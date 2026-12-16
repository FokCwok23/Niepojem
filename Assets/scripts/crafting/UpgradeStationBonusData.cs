using System;
using UnityEngine;

[Serializable]
public class UpgradeStationBonusData
{
    public UpgradeStationLevel stationLevel =
        UpgradeStationLevel.Level0;

    [Range(0f, 100f)]
    public float successBonus;

    [Range(0f, 100f)]
    public float downgradeReduction;

    public int MaxUpgradeLevel =>
        CraftingStationBonuses.GetMaxUpgradeLevel(
            (CraftingStationLevel)stationLevel
        );

    public UpgradeStationBonusData()
    {
    }

    public UpgradeStationBonusData(
        UpgradeStationLevel stationLevel,
        float successBonus,
        float downgradeReduction)
    {
        this.stationLevel = stationLevel;
        this.successBonus = successBonus;
        this.downgradeReduction = downgradeReduction;
    }

    public bool IsValid()
    {
        if (!Enum.IsDefined(
            typeof(UpgradeStationLevel),
            stationLevel))
            return false;

        if (float.IsNaN(successBonus) ||
            float.IsInfinity(successBonus) ||
            float.IsNaN(downgradeReduction) ||
            float.IsInfinity(downgradeReduction))
            return false;

        return successBonus >= 0f &&
               successBonus <= 100f &&
               downgradeReduction >= 0f &&
               downgradeReduction <= 100f;
    }
}