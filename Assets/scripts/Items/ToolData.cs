using UnityEngine;

[CreateAssetMenu(
    fileName = "NewTool",
    menuName = "Items/Tool")]
public class ToolData : EquipmentData
{
    [Header("Tool Settings")]
    public ToolType toolType;

    public bool CanGather(MaterialData material)
    {
        if (material == null ||
            !material.IsValidMaterial())
            return false;

        if (!material.TryGetRequiredTool(
            out ToolType requiredTool))
            return false;

        return requiredTool == toolType;
    }

    public bool IsValidTool()
    {
        return ItemDatabase.IsValidItemId(itemId) &&
            itemType == ItemType.Tool &&
            tier >= ItemTier.T1 &&
            tier <= ItemTier.T4 &&
            !SupportsQuality &&
            !stackable &&
            StackLimit == 1 &&
            System.Enum.IsDefined(
                typeof(ToolType),
                toolType
            );
    }

    protected override void OnValidate()
    {
        itemType = ItemType.Tool;

        supportsQuality = false;
        stackable = false;
        maxStackSize = 1;

        if (tier < ItemTier.T1 ||
            tier > ItemTier.T4)
        {
            tier = ItemTier.T1;
        }

        base.OnValidate();
    }
}