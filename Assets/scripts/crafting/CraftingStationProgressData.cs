using System;

[Serializable]
public class CraftingStationProgressData
{
    public string stationId;

    public CraftingStationType stationType;

    public CraftingStationLevel level =
        CraftingStationLevel.Level0;

    public bool blueprintUnlocked;

    public bool isBuilt;

    public bool npcUnlocked;

    public bool IsValid()
    {
        if (string.IsNullOrWhiteSpace(stationId))
            return false;

        if (!Enum.IsDefined(
            typeof(CraftingStationType),
            stationType))
            return false;

        if (!Enum.IsDefined(
            typeof(CraftingStationLevel),
            level))
            return false;

        if (isBuilt && !blueprintUnlocked)
            return false;

        if (!isBuilt &&
            level != CraftingStationLevel.Level0)
            return false;

        return true;
    }
}