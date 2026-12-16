using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "NewAlchemyRecipe",
    menuName = "Crafting/Alchemy Recipe")]
public class AlchemyRecipeData : ScriptableObject
{
    public string recipeId;

    public ItemData resultItem;

    [Min(1)]
    public int resultAmount = 1;

    public List<AlchemyIngredient> ingredients = new();

    public bool IsValidRecipe()
    {
        if (!ItemDatabase.IsValidItemId(recipeId))
            return false;

        if (resultItem == null ||
            resultItem.itemType != ItemType.Consumable ||
            resultItem.SupportsQuality ||
            !resultItem.stackable ||
            resultAmount < 1 ||
            resultAmount > 100)
            return false;

        if (ingredients == null ||
            ingredients.Count == 0 ||
            ingredients.Count > 10)
            return false;

        HashSet<string> usedMaterials = new();

        foreach (AlchemyIngredient ingredient in ingredients)
        {
            if (ingredient == null ||
                !ingredient.IsValid())
                return false;

            if (!usedMaterials.Add(
                ingredient.material.itemId))
                return false;
        }

        return true;
    }
}