using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public static class HUBConstructionService
{
    public static bool TryGetCosts(
        HUBStructureDatabase database,
        HUBStructure structure,
        out ConstructionRecipeData recipe,
        out Dictionary<string, int> costs,
        out string error)
    {
        recipe = null;
        costs = new Dictionary<string, int>();
        error = "";

        if (database == null)
        {
            error = "Missing structure database.";
            return false;
        }

        if (structure == null ||
            structure.State == null ||
            !structure.State.IsSpawned ||
            !structure.IsConfigurationValid())
        {
            error = "Invalid structure.";
            return false;
        }

        if (database.GetStructure(structure.StructureId)
            != structure.Data)
        {
            error = "Structure not registered in database.";
            return false;
        }

        if (structure.IsBuilt &&
            !structure.Data.CanUpgradeFrom(
                (int)structure.Level))
        {
            error = "Maximum level reached.";
            return false;
        }

        recipe = structure.IsBuilt
            ? database.GetUpgradeRecipe(
                structure.StructureId,
                structure.Level
            )
            : database.GetRestorationRecipe(
                structure.StructureId
            );

        if (recipe == null)
        {
            error = "Missing construction recipe.";
            return false;
        }

        if (!recipe.Validate(out error))
            return false;

        if (!recipe.MatchesState(
            structure.IsBuilt,
            structure.Level))
        {
            error = "Recipe does not match structure state.";
            return false;
        }

        GetConstructionTableLevel(
            database,
            structure,
            out CraftingStationLevel constructionLevel,
            out bool constructionAvailable
        );

        if (database.ItemDatabase == null)
        {
            error = "Missing item database.";
            return false;
        }

        foreach (ConstructionIngredient ingredient
                 in recipe.Ingredients)
        {
            string itemId = ingredient.material.itemId;

            if (database.ItemDatabase.GetItem(itemId)
                != ingredient.material)
            {
                error = "Material not registered: " + itemId;
                return false;
            }

            int amount = ingredient.GetRequiredAmount(
                constructionLevel,
                constructionAvailable
            );

            if (amount <= 0 || costs.ContainsKey(itemId))
            {
                error = "Invalid construction cost.";
                return false;
            }

            costs.Add(itemId, amount);
        }

        return true;
    }

    private static void GetConstructionTableLevel(
        HUBStructureDatabase database,
        HUBStructure target,
        out CraftingStationLevel level,
        out bool available)
    {
        level = CraftingStationLevel.Level0;
        available = false;

        HUBStructureData tableData =
            database.GetStructure(
                CraftingStationType.ConstructionTable
            );

        if (tableData == null)
            return;

        HUBStructure[] structures =
            Object.FindObjectsByType<HUBStructure>(
                FindObjectsSortMode.None
            );

        foreach (HUBStructure structure in structures)
        {
            if (structure.Data != tableData)
                continue;

            if (structure.gameObject.scene !=
                target.gameObject.scene)
                continue;

            if (!structure.CanUse)
                continue;

            level = structure.Level;
            available = true;
            return;
        }
    }

    public static bool TryConstruct(
        HUBStructureDatabase database,
        HUBStructure structure,
        ConstructionRecipeData expectedRecipe,
        Dictionary<string, int> expectedCosts,
        out string message)
    {
        message = "";

        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsHost ||
            !manager.IsListening ||
            manager.ShutdownInProgress)
        {
            message = "Only the host can construct.";
            return false;
        }

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            !player.IsOwner)
        {
            message = "Player not available.";
            return false;
        }

        if (structure == null ||
            !structure.IsInRange(player.transform))
        {
            message = "Structure is out of range.";
            return false;
        }

        if (!structure.BlueprintUnlocked)
        {
            message = "Blueprint required.";
            return false;
        }

        if (!TryGetCosts(
            database,
            structure,
            out ConstructionRecipeData recipe,
            out Dictionary<string, int> costs,
            out message))
            return false;

        if (recipe != expectedRecipe ||
            !CostsMatch(costs, expectedCosts))
        {
            message = "Construction cost changed. Try again.";
            return false;
        }

        PlayerInventory inventory =
            player.GetComponent<PlayerInventory>();

        if (inventory == null ||
            !inventory.CanModifyInventory)
        {
            message = "Inventory unavailable.";
            return false;
        }

        foreach (var cost in costs)
        {
            if (inventory.GetConstructionMaterialAmount(
                cost.Key) < cost.Value)
            {
                message = "Not enough materials.";
                return false;
            }
        }

        bool success = inventory.TryPayForConstruction(
            structure,
            recipe,
            costs
        );

        message = success
            ? "Construction successful."
            : "Construction failed.";

        return success;
    }

    private static bool CostsMatch(
        Dictionary<string, int> current,
        Dictionary<string, int> expected)
    {
        if (expected == null ||
            current.Count != expected.Count)
            return false;

        foreach (var cost in current)
        {
            if (!expected.TryGetValue(
                cost.Key,
                out int amount))
                return false;

            if (amount != cost.Value)
                return false;
        }

        return true;
    }
}