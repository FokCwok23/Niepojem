using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "AlchemyDatabase",
    menuName = "Crafting/Alchemy Database")]
public class AlchemyDatabase : ScriptableObject
{
    [SerializeField]
    private ItemDatabase itemDatabase;

    [SerializeField]
    private List<AlchemyRecipeData> recipes = new();

    public ItemDatabase ItemDatabase => itemDatabase;

    public IReadOnlyList<AlchemyRecipeData> Recipes =>
        recipes;

    public AlchemyRecipeData GetRecipe(string recipeId)
    {
        AlchemyRecipeData result = null;

        if (recipes == null)
            return null;

        foreach (AlchemyRecipeData recipe in recipes)
        {
            if (recipe == null ||
                recipe.recipeId != recipeId)
                continue;

            if (result != null)
                return null;

            result = recipe;
        }

        return result;
    }

    public bool IsDatabaseValid()
    {
        if (itemDatabase == null ||
            !itemDatabase.IsDatabaseValid() ||
            recipes == null ||
            recipes.Count == 0)
            return false;

        HashSet<string> ids = new();

        foreach (AlchemyRecipeData recipe in recipes)
        {
            if (recipe == null ||
                !recipe.IsValidRecipe() ||
                !ids.Add(recipe.recipeId))
                return false;

            if (itemDatabase.GetItem(
                recipe.resultItem.itemId) != recipe.resultItem)
                return false;

            foreach (AlchemyIngredient ingredient
                     in recipe.ingredients)
            {
                if (itemDatabase.GetItem(
                    ingredient.material.itemId) !=
                    ingredient.material)
                    return false;
            }
        }

        return true;
    }

    [ContextMenu("Validate Alchemy Database")]
    private void ValidateDatabase()
    {
        if (IsDatabaseValid())
            Debug.Log("[Alchemy] Database valid.");
        else
            Debug.LogError("[Alchemy] Invalid database.");
    }
}