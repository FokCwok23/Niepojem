using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "HUBStructureDatabase",
    menuName = "HUB/Structure Database",
    order = 2)]
public class HUBStructureDatabase : ScriptableObject
{
    [Header("Item Database")]
    [SerializeField]
    private ItemDatabase itemDatabase;

    [Header("Structures")]
    [SerializeField]
    private List<HUBStructureData> structures =
        new List<HUBStructureData>();

    [Header("Construction Recipes")]
    [SerializeField]
    private List<ConstructionRecipeData> recipes =
        new List<ConstructionRecipeData>();

    public ItemDatabase ItemDatabase => itemDatabase;

    public IReadOnlyList<HUBStructureData> Structures =>
        structures;

    public IReadOnlyList<ConstructionRecipeData> Recipes =>
        recipes;

    public HUBStructureData GetStructure(string structureId)
    {
        if (structures == null ||
            !HUBStructureConstants.IsValidId(structureId))
            return null;

        HUBStructureData result = null;

        foreach (HUBStructureData structure in structures)
        {
            if (structure == null ||
                structure.StructureId != structureId)
                continue;

            if (result != null)
                return null;

            result = structure;
        }

        return result;
    }

    public HUBStructureData GetStructure(
        CraftingStationType stationType)
    {
        if (structures == null)
            return null;

        HUBStructureData result = null;

        foreach (HUBStructureData structure in structures)
        {
            if (structure == null ||
                !structure.IsCraftingStation ||
                structure.StationType != stationType)
                continue;

            if (result != null)
                return null;

            result = structure;
        }

        return result;
    }

    public HUBStructureData GetStructureByBlueprint(
        string blueprintId)
    {
        if (structures == null)
            return null;

        HUBStructureData result = null;

        foreach (HUBStructureData structure in structures)
        {
            if (structure == null ||
                !structure.MatchesBlueprint(blueprintId))
                continue;

            if (result != null)
                return null;

            result = structure;
        }

        return result;
    }

    public HUBStructureData GetStructureByNPC(string npcId)
    {
        if (structures == null)
            return null;

        HUBStructureData result = null;

        foreach (HUBStructureData structure in structures)
        {
            if (structure == null ||
                !structure.MatchesNPC(npcId))
                continue;

            if (result != null)
                return null;

            result = structure;
        }

        return result;
    }

    public ConstructionRecipeData GetRecipe(string recipeId)
    {
        if (recipes == null ||
            !HUBStructureConstants.IsValidId(recipeId))
            return null;

        ConstructionRecipeData result = null;

        foreach (ConstructionRecipeData recipe in recipes)
        {
            if (recipe == null ||
                recipe.RecipeId != recipeId)
                continue;

            if (result != null)
                return null;

            result = recipe;
        }

        return result;
    }

    public ConstructionRecipeData GetRecipeForLevel(
        string structureId,
        HUBStructureLevel requiredLevel)
    {
        if (recipes == null ||
            GetStructure(structureId) == null)
            return null;

        ConstructionRecipeData result = null;

        foreach (ConstructionRecipeData recipe in recipes)
        {
            if (recipe == null ||
                recipe.StructureId != structureId ||
                recipe.RequiredLevel != requiredLevel)
                continue;

            if (result != null)
                return null;

            result = recipe;
        }

        return result;
    }

    public ConstructionRecipeData GetRestorationRecipe(
        string structureId)
    {
        ConstructionRecipeData recipe = GetRecipeForLevel(
            structureId,
            HUBStructureLevel.Ruins
        );

        return recipe != null && recipe.IsRestoration
            ? recipe
            : null;
    }

    public ConstructionRecipeData GetUpgradeRecipe(
        string structureId,
        CraftingStationLevel currentLevel)
    {
        if (!HUBStructureConstants.IsValidStationLevel(
            currentLevel))
            return null;

        ConstructionRecipeData recipe = GetRecipeForLevel(
            structureId,
            (HUBStructureLevel)(int)currentLevel
        );

        return recipe != null && recipe.IsUpgrade
            ? recipe
            : null;
    }

    public bool IsDatabaseValid()
    {
        return Validate(out _);
    }

    public bool Validate(out string error)
    {
        error = string.Empty;

        if (itemDatabase == null ||
            !itemDatabase.IsDatabaseValid())
        {
            error = "Missing or invalid ItemDatabase.";
            return false;
        }

        if (structures == null || structures.Count == 0)
        {
            error = "No structures registered.";
            return false;
        }

        if (recipes == null || recipes.Count == 0)
        {
            error = "No construction recipes registered.";
            return false;
        }

        HashSet<string> structureIds =
            new HashSet<string>(StringComparer.Ordinal);

        HashSet<string> blueprintIds =
            new HashSet<string>(StringComparer.Ordinal);

        HashSet<string> npcIds =
            new HashSet<string>(StringComparer.Ordinal);

        HashSet<CraftingStationType> stationTypes =
            new HashSet<CraftingStationType>();

        foreach (HUBStructureData structure in structures)
        {
            if (structure == null)
            {
                error = "Null structure in database.";
                return false;
            }

            if (!structure.Validate(out string structureError))
            {
                error =
                    $"{structure.name}: {structureError}";

                return false;
            }

            if (!structureIds.Add(structure.StructureId))
            {
                error =
                    $"Duplicate structure ID: " +
                    structure.StructureId;

                return false;
            }

            if (structure.RequiresBlueprint &&
                !blueprintIds.Add(structure.BlueprintId))
            {
                error =
                    $"Duplicate blueprint ID: " +
                    structure.BlueprintId;

                return false;
            }

            if (structure.RequiresNPC &&
                !npcIds.Add(structure.AssignedNpcId))
            {
                error =
                    $"Duplicate NPC ID: " +
                    structure.AssignedNpcId;

                return false;
            }

            if (structure.IsCraftingStation &&
                !stationTypes.Add(structure.StationType))
            {
                error =
                    $"Duplicate station type: " +
                    structure.StationType;

                return false;
            }
        }

        HashSet<string> recipeIds =
            new HashSet<string>(StringComparer.Ordinal);

        HashSet<string> recipeTransitions =
            new HashSet<string>(StringComparer.Ordinal);

        foreach (ConstructionRecipeData recipe in recipes)
        {
            if (recipe == null)
            {
                error = "Null construction recipe.";
                return false;
            }

            if (!recipe.Validate(out string recipeError))
            {
                error = $"{recipe.name}: {recipeError}";
                return false;
            }

            if (!recipeIds.Add(recipe.RecipeId))
            {
                error =
                    $"Duplicate recipe ID: {recipe.RecipeId}";

                return false;
            }

            if (GetStructure(recipe.StructureId) !=
                recipe.Structure)
            {
                error =
                    $"Unregistered structure in " +
                    recipe.RecipeId;

                return false;
            }

            string transition =
                $"{recipe.StructureId}:" +
                $"{(int)recipe.RequiredLevel}";

            if (!recipeTransitions.Add(transition))
            {
                error =
                    $"Duplicate construction transition: " +
                    transition;

                return false;
            }

            foreach (ConstructionIngredient ingredient
                     in recipe.Ingredients)
            {
                ItemData registered = itemDatabase.GetItem(
                    ingredient.material.itemId
                );

                if (registered != ingredient.material)
                {
                    error =
                        $"Unregistered material: " +
                        ingredient.material.itemId;

                    return false;
                }
            }
        }

        foreach (HUBStructureData structure in structures)
        {
            if (GetRestorationRecipe(
                structure.StructureId) == null)
            {
                error =
                    $"Missing restoration recipe: " +
                    structure.StructureId;

                return false;
            }

            for (int level = 0;
                 level < structure.MaxLevel;
                 level++)
            {
                if (GetUpgradeRecipe(
                    structure.StructureId,
                    (CraftingStationLevel)level) == null)
                {
                    error =
                        $"Missing upgrade recipe: " +
                        $"{structure.StructureId}, " +
                        $"level {level}.";

                    return false;
                }
            }
        }

        return true;
    }

    [ContextMenu("Validate Database")]
    private void ValidateDatabase()
    {
        if (Validate(out string error))
        {
            Debug.Log(
                $"[HUBStructureDatabase] VALID. " +
                $"{structures.Count} structures, " +
                $"{recipes.Count} recipes.",
                this
            );
        }
        else
        {
            Debug.LogError(
                $"[HUBStructureDatabase] INVALID: {error}",
                this
            );
        }
    }
}