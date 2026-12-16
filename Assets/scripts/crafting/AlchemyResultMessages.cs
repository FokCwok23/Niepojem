public static class AlchemyResultMessages
{
    public static string GetMessage(
        AlchemyResult result)
    {
        switch (result)
        {
            case AlchemyResult.Success:
                return "Brewing successful!";

            case AlchemyResult.InvalidPlayer:
                return "Invalid player.";

            case AlchemyResult.InvalidStation:
                return "You are too far from the table.";

            case AlchemyResult.InvalidRecipe:
                return "Invalid recipe.";

            case AlchemyResult.NotEnoughMaterials:
                return "Not enough materials.";

            case AlchemyResult.InventoryFull:
                return "Inventory is full.";

            case AlchemyResult.InventoryLocked:
                return "Inventory is locked.";

            case AlchemyResult.InvalidDatabase:
                return "Invalid alchemy database.";

            case AlchemyResult.InvalidQuantity:
                return "Invalid quantity.";

            default:
                return "Brewing failed.";
        }
    }
}