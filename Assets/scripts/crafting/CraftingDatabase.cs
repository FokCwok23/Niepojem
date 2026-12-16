using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "CraftingDatabase",
    menuName = "Crafting/Crafting Database")]
public class CraftingDatabase : ScriptableObject
{
    [Header("References")]
    [SerializeField] private ItemDatabase itemDatabase;

    [Header("Recipes")]
    [SerializeField]
    private List<CraftingRecipeData> recipes = new();

    public ItemDatabase ItemDatabase =>
        itemDatabase;

    public IReadOnlyList<CraftingRecipeData> Recipes =>
        recipes;

    public CraftingRecipeData GetRecipe(string recipeId)
    {
        if (!global::ItemDatabase.IsValidItemId(recipeId) ||
            recipes == null)
            return null;

        CraftingRecipeData result = null;

        foreach (CraftingRecipeData recipe in recipes)
        {
            if (recipe == null ||
                recipe.recipeId != recipeId)
                continue;

            if (result != null)
                return null;

            result = recipe;
        }

        return IsRegisteredRecipe(result)
            ? result
            : null;
    }

    public CraftingRecipeData FindRecipe(
        EssenceData first,
        EssenceData second,
        EssenceData third)
    {
        if (!EssenceCombinationValidator.IsValid(
            first, second, third) ||
            recipes == null)
            return null;

        CraftingRecipeData result = null;

        foreach (CraftingRecipeData recipe in recipes)
        {
            if (recipe == null ||
                !recipe.Matches(first, second, third))
                continue;

            if (result != null)
                return null;

            result = recipe;
        }

        return IsRegisteredRecipe(result)
            ? result
            : null;
    }

    public CraftingRecipeData GetRecipeForItem(
        string itemId)
    {
        if (recipes == null)
            return null;

        CraftingRecipeData result = null;

        foreach (CraftingRecipeData recipe in recipes)
        {
            if (recipe == null ||
                recipe.resultItem == null ||
                recipe.resultItem.itemId != itemId)
                continue;

            if (result != null)
                return null;

            result = recipe;
        }

        return IsRegisteredRecipe(result)
            ? result
            : null;
    }

    public List<CraftingRecipeData> GetRecipesByTier(
        ItemTier tier)
    {
        List<CraftingRecipeData> result = new();

        if (recipes == null)
            return result;

        foreach (CraftingRecipeData recipe in recipes)
        {
            if (IsRegisteredRecipe(recipe) &&
                recipe.Tier == tier)
            {
                result.Add(recipe);
            }
        }

        return result;
    }

    private bool IsRegisteredRecipe(
        CraftingRecipeData recipe)
    {
        if (itemDatabase == null ||
            recipe == null ||
            !recipe.IsValidRecipe())
            return false;

        if (itemDatabase.GetItem(
            recipe.resultItem.itemId) != recipe.resultItem)
            return false;

        for (int i = 0; i < 3; i++)
        {
            EssenceData essence =
                recipe.GetIngredient(i);

            if (essence == null ||
                itemDatabase.GetItem(
                    essence.itemId) != essence ||
                itemDatabase.GetItem(
                    essence.SourceMaterial.itemId) !=
                    essence.SourceMaterial)
                return false;
        }

        return true;
    }

    public bool IsDatabaseValid()
    {
        if (itemDatabase == null ||
            !itemDatabase.IsDatabaseValid() ||
            recipes == null ||
            recipes.Count == 0)
            return false;

        HashSet<string> recipeIds =
            new(StringComparer.Ordinal);

        HashSet<string> combinations =
            new(StringComparer.Ordinal);

        HashSet<string> resultIds =
            new(StringComparer.Ordinal);

        foreach (CraftingRecipeData recipe in recipes)
        {
            if (!IsRegisteredRecipe(recipe))
            {
                Debug.LogError(
                    "[CraftingDatabase] Invalid recipe!"
                );

                return false;
            }

            if (!recipeIds.Add(recipe.recipeId))
            {
                Debug.LogError(
                    "[CraftingDatabase] Duplicate recipe ID: " +
                    recipe.recipeId
                );

                return false;
            }

            if (!combinations.Add(
                recipe.GetCombinationKey()))
            {
                Debug.LogError(
                    "[CraftingDatabase] Duplicate combination: " +
                    recipe.recipeId
                );

                return false;
            }

            if (!resultIds.Add(recipe.resultItem.itemId))
            {
                Debug.LogError(
                    "[CraftingDatabase] Duplicate result item: " +
                    recipe.resultItem.itemId
                );

                return false;
            }
        }

        return true;
    }

    [ContextMenu("Validate Crafting Database")]
    private void ValidateDatabase()
    {
        if (IsDatabaseValid())
        {
            Debug.Log(
                "[CraftingDatabase] Valid database. Recipes: " +
                recipes.Count
            );
        }
        else
        {
            Debug.LogError(
                "[CraftingDatabase] Validation failed!"
            );
        }
    }
}