using UnityEngine;

[CreateAssetMenu(
    fileName = "NewMaterial",
    menuName = "Items/Material")]
public class MaterialData : ItemData
{
    [Header("Material Settings")]
    public MaterialType materialType;

    public bool RequiresTool =>
        materialType != MaterialType.Trophy;

    public bool TryGetRequiredTool(
        out ToolType toolType)
    {
        toolType = ToolType.Pickaxe;

        switch (materialType)
        {
            case MaterialType.Ore:
                toolType = ToolType.Pickaxe;
                return true;

            case MaterialType.Wood:
                toolType = ToolType.Axe;
                return true;

            case MaterialType.Plant:
                toolType = ToolType.Sickle;
                return true;

            default:
                return false;
        }
    }

    public bool IsValidMaterial()
    {
        return ItemDatabase.IsValidItemId(itemId) &&
            itemType == ItemType.Material &&
            tier >= ItemTier.T1 &&
            tier <= ItemTier.T6 &&
            SupportsQuality &&
            stackable &&
            StackLimit > 1 &&
            System.Enum.IsDefined(
                typeof(MaterialType),
                materialType
            );
    }

    protected override void OnValidate()
    {
        itemType = ItemType.Material;

        supportsQuality = true;
        stackable = true;

        if (maxStackSize <= 1)
            maxStackSize = 100;

        if (tier < ItemTier.T1 ||
            tier > ItemTier.T6)
            tier = ItemTier.T1;

        base.OnValidate();
    }
}