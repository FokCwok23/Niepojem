using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "NewUpgradeRecipe",
    menuName = "Upgrade/Upgrade Recipe")]
public class UpgradeRecipeData : ScriptableObject
{
    [Header("Identification")]

    public string recipeId;

    [Header("Equipment")]

    public ItemData equipmentItem;

    [Header("Required Materials")]

    public List<UpgradeIngredient> ingredients = new();

    public bool IsValidRecipe()
    {
        return ValidateRecipe(out _);
    }

    public bool ValidateRecipe(out string error)
    {
        error = string.Empty;

        if (!ItemDatabase.IsValidItemId(recipeId))
        {
            error = "Invalid recipe ID.";
            return false;
        }

        if (equipmentItem == null)
        {
            error = "Equipment item is missing.";
            return false;
        }

        if (!ItemDatabase.IsValidItemId(
            equipmentItem.itemId))
        {
            error = "Invalid equipment item ID.";
            return false;
        }

        switch (equipmentItem.itemType)
        {
            case ItemType.Weapon:
            case ItemType.Armor:
            case ItemType.Accessory:
            case ItemType.Tool:
                break;

            default:

                error =
                    "Item is not upgradeable equipment.";

                return false;
        }

        if (equipmentItem.StackLimit != 1 ||
            equipmentItem.SupportsQuality)
        {
            error = "Invalid equipment configuration.";
            return false;
        }

        if (ingredients == null ||
            ingredients.Count == 0)
        {
            error = "Ingredient list is empty.";
            return false;
        }

        HashSet<string> materialIds =
            new HashSet<string>(
                StringComparer.Ordinal
            );

        for (int i = 0; i < ingredients.Count; i++)
        {
            UpgradeIngredient ingredient =
                ingredients[i];

            if (ingredient == null ||
                !ingredient.IsValid())
            {
                error =
                    $"Invalid ingredient at index {i}.";

                return false;
            }

            string materialId =
                ingredient.material.itemId;

            if (materialId == equipmentItem.itemId)
            {
                error =
                    "Equipment cannot be its own ingredient.";

                return false;
            }

            if (!materialIds.Add(materialId))
            {
                error =
                    $"Duplicate material '{materialId}'.";

                return false;
            }
        }

        return true;
    }

    public int GetRequiredAmount(
        UpgradeSettings settings,
        int currentLevel,
        int ingredientIndex)
    {
        if (settings == null ||
            !IsValidRecipe())
            return 0;

        if (ingredientIndex < 0 ||
            ingredientIndex >= ingredients.Count)
            return 0;

        int baseCost =
            settings.GetMaterialCost(
                currentLevel
            );

        if (baseCost <= 0)
            return 0;

        return ingredients[ingredientIndex]
            .GetRequiredAmount(baseCost);
    }

    public int GetRequiredAmount(
        UpgradeSettings settings,
        int currentLevel,
        string materialId)
    {
        if (ingredients == null ||
            string.IsNullOrWhiteSpace(materialId))
            return 0;

        for (int i = 0; i < ingredients.Count; i++)
        {
            UpgradeIngredient ingredient =
                ingredients[i];

            if (ingredient == null ||
                ingredient.material == null)
                continue;

            if (!string.Equals(
                ingredient.material.itemId,
                materialId,
                StringComparison.Ordinal))
                continue;

            return GetRequiredAmount(
                settings,
                currentLevel,
                i
            );
        }

        return 0;
    }

    public bool MatchesItem(ItemInstance item)
    {
        return item != null &&
               equipmentItem != null &&
               string.Equals(
                   item.itemId,
                   equipmentItem.itemId,
                   StringComparison.Ordinal
               );
    }

    [ContextMenu("Validate Upgrade Recipe")]
    private void ValidateAsset()
    {
        if (ValidateRecipe(out string error))
        {
            Debug.Log(
                "[Upgrade Recipe] Valid.",
                this
            );
        }
        else
        {
            Debug.LogError(
                "[Upgrade Recipe] " + error,
                this
            );
        }
    }
}