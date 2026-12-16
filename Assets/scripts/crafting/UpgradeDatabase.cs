using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "UpgradeDatabase",
    menuName = "Upgrade/Upgrade Database")]
public class UpgradeDatabase : ScriptableObject
{
    [Header("Databases")]

    [SerializeField]
    private ItemDatabase itemDatabase;

    [SerializeField]
    private UpgradeSettings settings;

    [Header("Upgrade Recipes")]

    [SerializeField]
    private List<UpgradeRecipeData> recipes = new();

    public ItemDatabase ItemDatabase =>
        itemDatabase;

    public UpgradeSettings Settings =>
        settings;

    public IReadOnlyList<UpgradeRecipeData> Recipes =>
        recipes;

    public UpgradeRecipeData GetRecipe(string recipeId)
    {
        if (recipes == null ||
            string.IsNullOrWhiteSpace(recipeId))
            return null;

        UpgradeRecipeData result = null;

        foreach (UpgradeRecipeData recipe in recipes)
        {
            if (recipe == null)
                continue;

            if (!string.Equals(
                recipe.recipeId,
                recipeId,
                StringComparison.Ordinal))
                continue;

            if (result != null)
                return null;

            result = recipe;
        }

        return result;
    }

    public UpgradeRecipeData GetRecipeForItem(
        string itemId)
    {
        if (recipes == null ||
            string.IsNullOrWhiteSpace(itemId))
            return null;

        UpgradeRecipeData result = null;

        foreach (UpgradeRecipeData recipe in recipes)
        {
            if (recipe == null ||
                recipe.equipmentItem == null)
                continue;

            if (!string.Equals(
                recipe.equipmentItem.itemId,
                itemId,
                StringComparison.Ordinal))
                continue;

            if (result != null)
                return null;

            result = recipe;
        }

        return result;
    }

    public UpgradeRecipeData GetRecipeForItem(
        ItemInstance item)
    {
        return item == null
            ? null
            : GetRecipeForItem(item.itemId);
    }

    public bool IsRegisteredRecipe(
        UpgradeRecipeData recipe)
    {
        if (recipe == null ||
            itemDatabase == null ||
            !recipe.IsValidRecipe())
            return false;

        if (GetRecipe(recipe.recipeId) != recipe)
            return false;

        if (GetRecipeForItem(
            recipe.equipmentItem.itemId) != recipe)
            return false;

        if (itemDatabase.GetItem(
            recipe.equipmentItem.itemId)
            != recipe.equipmentItem)
            return false;

        foreach (UpgradeIngredient ingredient
                 in recipe.ingredients)
        {
            if (itemDatabase.GetItem(
                ingredient.material.itemId)
                != ingredient.material)
                return false;
        }

        return true;
    }

    public bool IsDatabaseValid()
    {
        return ValidateDatabase(out _);
    }

    public bool ValidateDatabase(out string error)
    {
        error = string.Empty;

        if (itemDatabase == null)
        {
            error = "ItemDatabase is missing.";
            return false;
        }

        if (!itemDatabase.IsDatabaseValid())
        {
            error = "ItemDatabase is invalid.";
            return false;
        }

        if (settings == null)
        {
            error = "UpgradeSettings is missing.";
            return false;
        }

        if (!settings.ValidateSettings(
            out string settingsError))
        {
            error = "UpgradeSettings: " + settingsError;
            return false;
        }

        if (recipes == null ||
            recipes.Count == 0)
        {
            error = "Upgrade recipe list is empty.";
            return false;
        }

        HashSet<string> recipeIds =
            new HashSet<string>(
                StringComparer.Ordinal
            );

        HashSet<string> itemIds =
            new HashSet<string>(
                StringComparer.Ordinal
            );

        for (int i = 0; i < recipes.Count; i++)
        {
            UpgradeRecipeData recipe = recipes[i];

            if (recipe == null)
            {
                error =
                    $"Recipe at index {i} is missing.";

                return false;
            }

            string prefix =
                $"Recipe '{recipe.name}': ";

            if (!recipe.ValidateRecipe(
                out string recipeError))
            {
                error = prefix + recipeError;
                return false;
            }

            if (!recipeIds.Add(recipe.recipeId))
            {
                error = prefix +
                    $"Duplicate recipe ID '{recipe.recipeId}'.";

                return false;
            }

            if (!itemIds.Add(
                recipe.equipmentItem.itemId))
            {
                error = prefix +
                    "Equipment already has an upgrade recipe.";

                return false;
            }

            if (itemDatabase.GetItem(
                recipe.equipmentItem.itemId)
                != recipe.equipmentItem)
            {
                error = prefix +
                    "Equipment is not registered in ItemDatabase.";

                return false;
            }

            for (int ingredientIndex = 0;
                 ingredientIndex < recipe.ingredients.Count;
                 ingredientIndex++)
            {
                UpgradeIngredient ingredient =
                    recipe.ingredients[ingredientIndex];

                if (itemDatabase.GetItem(
                    ingredient.material.itemId)
                    != ingredient.material)
                {
                    error = prefix +
                        $"Material '{ingredient.material.itemId}' " +
                        "is not registered in ItemDatabase.";

                    return false;
                }

                for (int level = 0;
                     level < ItemInstance.MaxUpgradeLevel;
                     level++)
                {
                    int cost =
                        recipe.GetRequiredAmount(
                            settings,
                            level,
                            ingredientIndex
                        );

                    if (cost <= 0)
                    {
                        error = prefix +
                            $"Invalid cost for material " +
                            $"'{ingredient.material.itemId}' " +
                            $"at level +{level}.";

                        return false;
                    }
                }
            }
        }

        return true;
    }

    [ContextMenu("Validate Upgrade Database")]
    private void ValidateAsset()
    {
        if (ValidateDatabase(out string error))
        {
            Debug.Log(
                $"[Upgrade Database] Valid. " +
                $"Recipes: {recipes.Count}",
                this
            );
        }
        else
        {
            Debug.LogError(
                "[Upgrade Database] " + error,
                this
            );
        }
    }
}