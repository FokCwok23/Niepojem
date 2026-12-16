public static class CraftingResultMessages
{
    public static string GetMessage(
        CraftingResult result)
    {
        switch (result)
        {
            case CraftingResult.Success:
                return "Crafting successful!";

            case CraftingResult.InvalidPlayer:
                return "Invalid player.";

            case CraftingResult.InvalidStation:
                return "You are too far from the station.";

            case CraftingResult.InvalidIngredients:
                return "Invalid ingredients.";

            case CraftingResult.DifferentTiers:
                return "Essences must have the same tier.";

            case CraftingResult.DuplicateEssences:
                return "Use three different essences.";

            case CraftingResult.RecipeNotFound:
                return "Unknown combination.";

            case CraftingResult.NotEnoughMaterials:
                return "Not enough essences.";

            case CraftingResult.InventoryFull:
                return "Inventory is full.";

            case CraftingResult.InventoryLocked:
                return "Inventory is currently locked.";

            case CraftingResult.InvalidDatabase:
                return "Invalid crafting database.";

            case CraftingResult.InventoryChanged:
                return "Inventory changed. Try again.";

            default:
                return "Crafting failed.";
        }
    }
}