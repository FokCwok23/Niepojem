public static class UpgradeAttemptMessages
{
    public static string GetMessage(
        UpgradeAttemptResult attempt)
    {
        if (attempt.materialsConsumed)
        {
            if (attempt.IsSuccessful)
            {
                return
                    "Upgrade successful! +" +
                    attempt.previousLevel +
                    " -> +" +
                    attempt.currentLevel;
            }

            if (attempt.IsDowngraded)
            {
                return
                    "Upgrade failed! Item downgraded to +" +
                    attempt.currentLevel;
            }

            return
                "Upgrade failed. Item remains at +" +
                attempt.currentLevel;
        }

        switch (attempt.result)
        {
            case UpgradeResult.InvalidPlayer:
                return "Invalid player.";

            case UpgradeResult.InvalidStation:
                return "You are too far from the station.";

            case UpgradeResult.InvalidItem:
                return "Invalid equipment item.";

            case UpgradeResult.InvalidRecipe:
                return "Upgrade recipe not found.";

            case UpgradeResult.InvalidDatabase:
                return "Invalid upgrade database.";

            case UpgradeResult.NotEnoughMaterials:
                return "Not enough materials.";

            case UpgradeResult.MaxUpgradeReached:
                return "Maximum upgrade level reached.";

            case UpgradeResult.InventoryLocked:
                return "Inventory is currently unavailable.";

            case UpgradeResult.InternalError:
                return "An internal upgrade error occurred.";

            default:
                return "Upgrade could not be completed.";
        }
    }
}