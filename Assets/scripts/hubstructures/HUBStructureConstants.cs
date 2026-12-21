using System;
using System.Text;

public static class HUBStructureConstants
{
    public const int MinLevel = 0;
    public const int MaxLevel = 3;

    public const int RuinsLevel = -1;

    public const int VisualCount = 5;

    public const int MaxIdBytes = 125;

    public const float DefaultInteractionRange = 3f;

    public const float MinInteractionRange = 0.5f;

    public const float MaxInteractionRange = 10f;

    public static bool IsValidId(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        if (id != id.Trim())
            return false;

        if (Encoding.UTF8.GetByteCount(id) > MaxIdBytes)
            return false;

        foreach (char character in id)
        {
            bool validCharacter =
                character >= 'a' && character <= 'z' ||
                character >= '0' && character <= '9' ||
                character == '_';

            if (!validCharacter)
                return false;
        }

        return true;
    }

    public static bool IsValidStructureType(
        HUBStructureType type)
    {
        return Enum.IsDefined(
            typeof(HUBStructureType),
            type
        );
    }

    public static bool IsValidBuiltLevel(int level)
    {
        return level >= MinLevel &&
               level <= MaxLevel;
    }

    public static bool IsValidVisualLevel(
        HUBStructureLevel level)
    {
        int value = (int)level;

        return value >= RuinsLevel &&
               value <= MaxLevel;
    }

    public static bool IsValidStationLevel(
        CraftingStationLevel level)
    {
        return IsValidBuiltLevel((int)level);
    }

    public static bool IsValidInteractionRange(
        float range)
    {
        return !float.IsNaN(range) &&
               !float.IsInfinity(range) &&
               range >= MinInteractionRange &&
               range <= MaxInteractionRange;
    }

    public static HUBStructureLevel GetVisualLevel(
        bool isBuilt,
        CraftingStationLevel level)
    {
        if (!isBuilt)
            return HUBStructureLevel.Ruins;

        if (!IsValidStationLevel(level))
        {
            throw new ArgumentOutOfRangeException(
                nameof(level)
            );
        }

        return (HUBStructureLevel)(int)level;
    }

    public static int GetVisualIndex(
        HUBStructureLevel level)
    {
        if (!IsValidVisualLevel(level))
            return -1;

        return (int)level + 1;
    }

    public static bool CanUpgrade(
        bool isBuilt,
        int currentLevel)
    {
        return isBuilt &&
               IsValidBuiltLevel(currentLevel) &&
               currentLevel < MaxLevel;
    }
}