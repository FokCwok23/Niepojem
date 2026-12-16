using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "UpgradeSettings",
    menuName = "Upgrade/Upgrade Settings")]
public class UpgradeSettings : ScriptableObject
{
    [SerializeField]
    private List<UpgradeLevelData> levels =
        CreateDefaultLevels();

    [SerializeField]
    private List<UpgradeStationBonusData> stationBonuses =
        CreateDefaultStationBonuses();

    public IReadOnlyList<UpgradeLevelData> Levels =>
        levels;

    public IReadOnlyList<UpgradeStationBonusData>
        StationBonuses => stationBonuses;

    private static List<UpgradeLevelData>
        CreateDefaultLevels()
    {
        return new List<UpgradeLevelData>
        {
            new UpgradeLevelData(0, 100f, 0f, 5),
            new UpgradeLevelData(1, 100f, 0f, 10),
            new UpgradeLevelData(2, 90f, 0f, 15),
            new UpgradeLevelData(3, 80f, 0f, 20),
            new UpgradeLevelData(4, 70f, 5f, 30),
            new UpgradeLevelData(5, 60f, 10f, 40),
            new UpgradeLevelData(6, 50f, 15f, 55),
            new UpgradeLevelData(7, 40f, 20f, 75),
            new UpgradeLevelData(8, 30f, 25f, 100),
            new UpgradeLevelData(9, 20f, 30f, 150)
        };
    }

    private static List<UpgradeStationBonusData>
        CreateDefaultStationBonuses()
    {
        return new List<UpgradeStationBonusData>
        {
            new UpgradeStationBonusData(
                UpgradeStationLevel.Level0, 0f, 0f),

            new UpgradeStationBonusData(
                UpgradeStationLevel.Level1, 0f, 0f),

            new UpgradeStationBonusData(
                UpgradeStationLevel.Level2, 10f, 10f),

            new UpgradeStationBonusData(
                UpgradeStationLevel.Level3, 20f, 20f)
        };
    }

    public UpgradeLevelData GetLevelData(
        int currentLevel)
    {
        if (levels == null)
            return null;

        UpgradeLevelData result = null;

        foreach (UpgradeLevelData data in levels)
        {
            if (data == null ||
                data.currentLevel != currentLevel)
                continue;

            if (result != null)
                return null;

            result = data;
        }

        return result;
    }

    public UpgradeStationBonusData GetStationBonus(
        UpgradeStationLevel stationLevel)
    {
        if (stationBonuses == null)
            return null;

        UpgradeStationBonusData result = null;

        foreach (UpgradeStationBonusData data
                 in stationBonuses)
        {
            if (data == null ||
                data.stationLevel != stationLevel)
                continue;

            if (result != null)
                return null;

            result = data;
        }

        return result;
    }

    public int GetMaxUpgradeLevel(
        UpgradeStationLevel stationLevel)
    {
        UpgradeStationBonusData data =
            GetStationBonus(stationLevel);

        if (data == null || !data.IsValid())
            return 0;

        return data.MaxUpgradeLevel;
    }

    public bool CanUpgradeAtStation(
        int currentLevel,
        UpgradeStationLevel stationLevel)
    {
        return currentLevel >= 0 &&
               currentLevel <
                   ItemInstance.MaxUpgradeLevel &&
               currentLevel <
                   GetMaxUpgradeLevel(stationLevel);
    }

    public bool TryGetChances(
        int currentLevel,
        UpgradeStationLevel stationLevel,
        out float successChance,
        out float failureChance,
        out float downgradeChance)
    {
        successChance = 0f;
        failureChance = 0f;
        downgradeChance = 0f;

        UpgradeLevelData data =
            GetLevelData(currentLevel);

        UpgradeStationBonusData bonus =
            GetStationBonus(stationLevel);

        if (data == null ||
            !data.IsValid() ||
            bonus == null ||
            !bonus.IsValid())
            return false;

        // Block upgrades above station limit.

        if (!CanUpgradeAtStation(
            currentLevel,
            stationLevel))
            return false;

        successChance = Mathf.Clamp(
            data.successChance +
            bonus.successBonus,
            0f,
            100f
        );

        downgradeChance = Mathf.Clamp(
            data.downgradeChance -
            bonus.downgradeReduction,
            0f,
            100f - successChance
        );

        if (currentLevel == 0)
            downgradeChance = 0f;

        failureChance = Mathf.Max(
            0f,
            100f -
            successChance -
            downgradeChance
        );

        return true;
    }

    public int GetMaterialCost(
        int currentLevel)
    {
        UpgradeLevelData data =
            GetLevelData(currentLevel);

        if (data == null ||
            !data.IsValid())
            return 0;

        return data.baseMaterialCost;
    }

    public bool IsValidSettings()
    {
        return ValidateSettings(out _);
    }

    public bool ValidateSettings(
        out string error)
    {
        error = string.Empty;

        if (levels == null ||
            levels.Count !=
                ItemInstance.MaxUpgradeLevel)
        {
            error = "Invalid upgrade level count.";
            return false;
        }

        HashSet<int> registeredLevels = new();

        foreach (UpgradeLevelData data in levels)
        {
            if (data == null ||
                !data.IsValid())
            {
                error = "Invalid upgrade level data.";
                return false;
            }

            if (!registeredLevels.Add(
                data.currentLevel))
            {
                error = "Duplicate upgrade level.";
                return false;
            }
        }

        for (int i = 0;
             i < ItemInstance.MaxUpgradeLevel;
             i++)
        {
            if (!registeredLevels.Contains(i) ||
                GetMaterialCost(i) <= 0)
            {
                error = $"Invalid level +{i}.";
                return false;
            }
        }

        if (stationBonuses == null ||
            stationBonuses.Count != 4)
        {
            error =
                "Exactly four station levels are required.";

            return false;
        }

        HashSet<UpgradeStationLevel> stationLevels =
            new();

        foreach (UpgradeStationBonusData data
                 in stationBonuses)
        {
            if (data == null ||
                !data.IsValid() ||
                !stationLevels.Add(data.stationLevel))
            {
                error =
                    "Invalid or duplicate station level.";

                return false;
            }
        }

        foreach (UpgradeStationLevel stationLevel
                 in Enum.GetValues(
                     typeof(UpgradeStationLevel)))
        {
            if (!stationLevels.Contains(stationLevel))
            {
                error =
                    $"Missing station {stationLevel}.";

                return false;
            }

            int max =
                GetMaxUpgradeLevel(stationLevel);

            if (max < 1 ||
                max > ItemInstance.MaxUpgradeLevel)
            {
                error =
                    "Invalid station upgrade limit.";

                return false;
            }

            for (int i = 0; i < max; i++)
            {
                if (!TryGetChances(
                    i,
                    stationLevel,
                    out _,
                    out _,
                    out _))
                {
                    error =
                        $"Invalid chances for +{i}.";

                    return false;
                }
            }
        }

        return true;
    }

    [ContextMenu("Validate Upgrade Settings")]
    private void ValidateAsset()
    {
        if (ValidateSettings(out string error))
        {
            Debug.Log(
                "[Upgrade Settings] Valid.",
                this
            );
        }
        else
        {
            Debug.LogError(
                "[Upgrade Settings] " + error,
                this
            );
        }
    }

    [ContextMenu("Restore Default Settings")]
    private void RestoreDefaults()
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(
            this,
            "Restore Upgrade Settings"
        );
#endif

        levels = CreateDefaultLevels();

        stationBonuses =
            CreateDefaultStationBonuses();

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }
}