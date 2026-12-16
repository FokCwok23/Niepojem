using UnityEngine;

[CreateAssetMenu(
    fileName = "NewEssence",
    menuName = "Items/Essence")]
public class EssenceData : ItemData
{
    public const int ConversionCost = 10;

    [Header("Essence Conversion")]
    [SerializeField]
    private ItemData sourceMaterial;

    public ItemData SourceMaterial =>
        sourceMaterial;

    public int RequiredMaterialAmount =>
        ConversionCost;

    // ==============================
    // VALIDATION
    // ==============================

    public bool HasValidSource()
    {
        if (sourceMaterial == null)
            return false;

        if (sourceMaterial == this)
            return false;

        if (sourceMaterial.itemType !=
            ItemType.Material)
            return false;

        if (!sourceMaterial.SupportsQuality)
            return false;

        if (!sourceMaterial.stackable)
            return false;

        if (sourceMaterial.tier < ItemTier.T1 ||
            sourceMaterial.tier > ItemTier.T4)
            return false;

        if (sourceMaterial.tier != tier)
            return false;

        if (!ItemDatabase.IsValidItemId(
            sourceMaterial.itemId))
            return false;

        return true;
    }

    public bool IsValidEssence()
    {
        if (!ItemDatabase.IsValidItemId(itemId))
            return false;

        if (itemType != ItemType.Essence)
            return false;

        if (rarity != ItemRarity.Common)
            return false;

        if (tier < ItemTier.T1 ||
            tier > ItemTier.T4)
            return false;

        if (!SupportsQuality)
            return false;

        if (!stackable || StackLimit <= 1)
            return false;

        if (!HasValidSource())
            return false;

        if (sourceMaterial.itemId == itemId)
            return false;

        return true;
    }

    // ==============================
    // SOURCE CHECK
    // ==============================

    public bool CanConvertMaterial(
        ItemData material)
    {
        if (!IsValidEssence() ||
            material == null)
            return false;

        return material == sourceMaterial;
    }

    // ==============================
    // INSPECTOR
    // ==============================

    protected override void OnValidate()
    {
        itemType = ItemType.Essence;
        rarity = ItemRarity.Common;

        supportsQuality = true;
        stackable = true;

        if (maxStackSize <= 1)
        {
            maxStackSize = 100;
        }

        if (sourceMaterial != null &&
            sourceMaterial.itemType ==
                ItemType.Material)
        {
            tier = sourceMaterial.tier;
        }

        base.OnValidate();
    }
}