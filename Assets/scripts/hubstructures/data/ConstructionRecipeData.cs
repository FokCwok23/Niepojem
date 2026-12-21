using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "NewConstructionRecipe",
    menuName = "HUB/Construction Recipe",
    order = 1)]
public class ConstructionRecipeData : ScriptableObject
{
    [Header("Identity")]
    [SerializeField]
    private string recipeId;

    [Header("Target Structure")]
    [SerializeField]
    private HUBStructureData structure;

    [Header("Operation")]
    [SerializeField]
    private ConstructionOperationType operation =
        ConstructionOperationType.Restoration;

    [SerializeField]
    private HUBStructureLevel requiredLevel =
        HUBStructureLevel.Ruins;

    [SerializeField]
    private HUBStructureLevel targetLevel =
        HUBStructureLevel.Level0;

    [Header("Ingredients")]
    [SerializeField]
    private List<ConstructionIngredient> ingredients =
        new List<ConstructionIngredient>();

    // ==============================
    // PUBLIC PROPERTIES
    // ==============================

    public string RecipeId => recipeId;

    public HUBStructureData Structure => structure;

    public ConstructionOperationType Operation =>
        operation;

    public HUBStructureLevel RequiredLevel =>
        requiredLevel;

    public HUBStructureLevel TargetLevel =>
        targetLevel;

    public IReadOnlyList<ConstructionIngredient>
        Ingredients => ingredients;

    public bool IsRestoration =>
        operation == ConstructionOperationType.Restoration;

    public bool IsUpgrade =>
        operation == ConstructionOperationType.Upgrade;

    public string StructureId =>
        structure != null
            ? structure.StructureId
            : string.Empty;

    // ==============================
    // DISPLAY
    // ==============================

    public string GetDisplayName()
    {
        if (structure == null)
            return "Invalid Construction Recipe";

        if (IsRestoration)
        {
            return $"Restore {structure.DisplayName}";
        }

        return $"Upgrade {structure.DisplayName} " +
               $"to Level {(int)targetLevel}";
    }

    // ==============================
    // STATE REQUIREMENTS
    // ==============================

    public bool MatchesState(
        bool isBuilt,
        CraftingStationLevel currentLevel)
    {
        if (structure == null)
            return false;

        if (IsRestoration)
        {
            return !isBuilt &&
                   requiredLevel == HUBStructureLevel.Ruins &&
                   targetLevel == HUBStructureLevel.Level0;
        }

        if (!IsUpgrade || !isBuilt)
            return false;

        int level = (int)currentLevel;

        if (!structure.CanUpgradeFrom(level))
            return false;

        return level == (int)requiredLevel &&
               (int)targetLevel == level + 1;
    }

    // ==============================
    // MATERIAL COST
    // ==============================

    public int GetRequiredAmount(
        int ingredientIndex,
        CraftingStationLevel constructionLevel,
        bool constructionTableAvailable)
    {
        if (ingredients == null)
            return 0;

        if (ingredientIndex < 0 ||
            ingredientIndex >= ingredients.Count)
            return 0;

        ConstructionIngredient ingredient =
            ingredients[ingredientIndex];

        if (ingredient == null)
            return 0;

        return ingredient.GetRequiredAmount(
            constructionLevel,
            constructionTableAvailable
        );
    }

    public int GetRequiredAmount(
        string materialId,
        CraftingStationLevel constructionLevel,
        bool constructionTableAvailable)
    {
        if (string.IsNullOrWhiteSpace(materialId))
            return 0;

        if (ingredients == null)
            return 0;

        foreach (ConstructionIngredient ingredient
                 in ingredients)
        {
            if (ingredient == null ||
                ingredient.material == null)
                continue;

            if (!string.Equals(
                ingredient.material.itemId,
                materialId,
                StringComparison.Ordinal))
                continue;

            return ingredient.GetRequiredAmount(
                constructionLevel,
                constructionTableAvailable
            );
        }

        return 0;
    }

    // ==============================
    // VALIDATION
    // ==============================

    public bool IsValid()
    {
        return Validate(out _);
    }

    public bool Validate(out string error)
    {
        error = string.Empty;

        if (!HUBStructureConstants.IsValidId(recipeId))
        {
            error = "Invalid construction recipe ID.";
            return false;
        }

        if (structure == null)
        {
            error = "Missing target structure.";
            return false;
        }

        if (!structure.Validate(out string structureError))
        {
            error =
                $"Invalid structure: {structureError}";

            return false;
        }

        if (!Enum.IsDefined(
            typeof(ConstructionOperationType),
            operation))
        {
            error = "Invalid construction operation.";
            return false;
        }

        if (!HUBStructureConstants.IsValidVisualLevel(
            requiredLevel))
        {
            error = "Invalid required level.";
            return false;
        }

        if (!structure.IsValidLevel((int)targetLevel))
        {
            error = "Invalid target level.";
            return false;
        }

        if (IsRestoration)
        {
            if (requiredLevel != HUBStructureLevel.Ruins ||
                targetLevel != HUBStructureLevel.Level0)
            {
                error =
                    "Restoration must be Ruins -> Level 0.";

                return false;
            }
        }

        if (IsUpgrade)
        {
            if (!structure.CanUpgradeFrom(
                (int)requiredLevel))
            {
                error =
                    "Structure cannot upgrade from this level.";

                return false;
            }

            if ((int)targetLevel !=
                (int)requiredLevel + 1)
            {
                error =
                    "Upgrade must increase level by exactly one.";

                return false;
            }
        }

        if (ingredients == null ||
            ingredients.Count == 0)
        {
            error = "Recipe has no ingredients.";
            return false;
        }

        HashSet<string> materialIds =
            new HashSet<string>(
                StringComparer.Ordinal
            );

        for (int i = 0; i < ingredients.Count; i++)
        {
            ConstructionIngredient ingredient =
                ingredients[i];

            if (ingredient == null)
            {
                error = $"Ingredient {i} is null.";
                return false;
            }

            if (!ingredient.Validate(
                out string ingredientError))
            {
                error =
                    $"Ingredient {i}: {ingredientError}";

                return false;
            }

            string materialId =
                ingredient.material.itemId;

            if (!materialIds.Add(materialId))
            {
                error =
                    $"Duplicate material: {materialId}";

                return false;
            }
        }

        return true;
    }

    // ==============================
    // EDITOR
    // ==============================

    [ContextMenu("Validate Construction Recipe")]
    private void ValidateRecipe()
    {
        if (Validate(out string error))
        {
            Debug.Log(
                $"[ConstructionRecipe] VALID: {recipeId}",
                this
            );
        }
        else
        {
            Debug.LogError(
                $"[ConstructionRecipe] INVALID: " +
                $"{recipeId}. {error}",
                this
            );
        }
    }
}