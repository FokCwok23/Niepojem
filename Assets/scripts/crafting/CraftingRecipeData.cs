using UnityEngine;

[CreateAssetMenu(
    fileName = "NewCraftingRecipe",
    menuName = "Crafting/Equipment Recipe")]
public class CraftingRecipeData : ScriptableObject
{
    [Header("Identity")]
    public string recipeId;

    [Header("Ordered Ingredients")]
    public EssenceData firstEssence;
    public EssenceData secondEssence;
    public EssenceData thirdEssence;

    [Header("Result")]
    public ItemData resultItem;

    public ItemTier Tier =>
        firstEssence != null
            ? firstEssence.tier
            : ItemTier.None;

    public bool IsValidRecipe()
    {
        if (!ItemDatabase.IsValidItemId(recipeId))
            return false;

        if (!EssenceCombinationValidator.IsValid(
            firstEssence,
            secondEssence,
            thirdEssence))
            return false;

        if (resultItem == null ||
            !ItemDatabase.IsValidItemId(
                resultItem.itemId))
            return false;

        if (resultItem.tier != Tier)
            return false;

        if (resultItem.itemType != ItemType.Weapon &&
            resultItem.itemType != ItemType.Armor &&
            resultItem.itemType != ItemType.Tool)
            return false;

        return resultItem.StackLimit == 1;
    }

    public bool Matches(
        EssenceData first,
        EssenceData second,
        EssenceData third)
    {
        if (!IsValidRecipe())
            return false;

        return firstEssence == first &&
            secondEssence == second &&
            thirdEssence == third;
    }

    public string GetCombinationKey()
    {
        if (!IsValidRecipe())
            return string.Empty;

        return EssenceCombinationValidator.GetKey(
            firstEssence,
            secondEssence,
            thirdEssence
        );
    }

    public EssenceData GetIngredient(int index)
    {
        switch (index)
        {
            case 0:
                return firstEssence;

            case 1:
                return secondEssence;

            case 2:
                return thirdEssence;

            default:
                return null;
        }
    }
}