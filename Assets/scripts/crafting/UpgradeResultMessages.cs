public static class UpgradeResultMessages
{
    public static string GetMessage(UpgradeResult result)
    {
        switch (result)
        {
            case UpgradeResult.Success:
                return "Upgrade successful!";

            case UpgradeResult.Failure:
                return "Upgrade failed. Level unchanged.";

            case UpgradeResult.Downgrade:
                return "Upgrade failed. Item downgraded.";

            case UpgradeResult.InvalidPlayer:
                return "Invalid player.";

            case UpgradeResult.InvalidStation:
                return "Invalid upgrade station.";

            case UpgradeResult.InvalidItem:
                return "This item cannot be upgraded.";

            case UpgradeResult.InvalidDatabase:
                return "Invalid upgrade database.";

            case UpgradeResult.InvalidRecipe:
                return "Upgrade recipe not found.";

            case UpgradeResult.MaxUpgradeReached:
                return "Maximum upgrade level reached.";

            case UpgradeResult.NotEnoughMaterials:
                return "Not enough materials.";

            case UpgradeResult.InventoryLocked:
                return "Inventory is currently locked.";

            case UpgradeResult.ItemChanged:
                return "The selected item has changed.";

            case UpgradeResult.InternalError:
                return "An internal upgrade error occurred.";

            default:
                return "Unknown upgrade result.";
        }
    }

    public static bool IsCompletedAttempt(
        UpgradeResult result)
    {
        return result == UpgradeResult.Success ||
               result == UpgradeResult.Failure ||
               result == UpgradeResult.Downgrade;
    }
}