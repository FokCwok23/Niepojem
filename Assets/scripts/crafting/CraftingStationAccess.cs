using UnityEngine;

public static class CraftingStationAccess
{
    public static bool CanUse(
        Component station,
        CraftingStationType expectedType)
    {
        return GetResult(
            station,
            expectedType
        ) == CraftingStationAccessResult.Available;
    }

    public static CraftingStationAccessResult GetResult(
        Component station,
        CraftingStationType expectedType)
    {
        if (station == null)
            return CraftingStationAccessResult.InvalidStation;

        CraftingStationState state =
            station.GetComponent<CraftingStationState>();

        if (state == null ||
            !state.IsSpawned ||
            state.StationType != expectedType)
        {
            return CraftingStationAccessResult.InvalidStation;
        }

        return state.GetAccessResult();
    }

    public static bool TryGetLevel(
        Component station,
        CraftingStationType expectedType,
        out CraftingStationLevel level)
    {
        level = CraftingStationLevel.Level0;

        if (!CanUse(station, expectedType))
            return false;

        CraftingStationState state =
            station.GetComponent<CraftingStationState>();

        level = state.Level;

        return CraftingStationBonuses.IsValidLevel(level);
    }

    public static string GetMessage(
        CraftingStationAccessResult result)
    {
        switch (result)
        {
            case CraftingStationAccessResult.Available:
                return "Station available.";

            case CraftingStationAccessResult.BlueprintLocked:
                return "Find the station blueprint.";

            case CraftingStationAccessResult.NotBuilt:
                return "Build this station first.";

            case CraftingStationAccessResult.MissingNPC:
                return "Rescue the required NPC.";

            default:
                return "Station unavailable.";
        }
    }
}