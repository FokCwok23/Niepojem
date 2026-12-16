public static class PlayerEquipmentToolExtensions
{
    public static bool TryGetToolSlot(
        ToolType toolType,
        out EquipmentSlot slot)
    {
        slot = default;

        switch (toolType)
        {
            case ToolType.Pickaxe:
                slot = EquipmentSlot.Pickaxe;
                return true;

            case ToolType.Axe:
                slot = EquipmentSlot.Axe;
                return true;

            case ToolType.Sickle:
                slot = EquipmentSlot.Sickle;
                return true;

            default:
                return false;
        }
    }

    public static ItemInstance GetEquippedTool(
        this PlayerEquipment equipment,
        ToolType toolType)
    {
        if (equipment == null ||
            !equipment.IsSpawned ||
            !equipment.IsEquipmentInitialized.Value)
            return null;

        if (!TryGetToolSlot(toolType, out EquipmentSlot slot))
            return null;

        return equipment.GetEquippedItem(slot);
    }

    public static ToolData GetEquippedToolData(
        this PlayerEquipment equipment,
        ToolType toolType)
    {
        ItemInstance item =
            equipment.GetEquippedTool(toolType);

        if (item == null)
            return null;

        return item.GetData(equipment.Database) as ToolData;
    }

    public static bool HasEquippedTool(
        this PlayerEquipment equipment,
        ToolType toolType)
    {
        return equipment.GetEquippedToolData(toolType) != null;
    }

    public static int GetToolUpgradeLevel(
        this PlayerEquipment equipment,
        ToolType toolType)
    {
        ItemInstance item =
            equipment.GetEquippedTool(toolType);

        return item != null
            ? item.upgradeLevel
            : 0;
    }

    public static int GetHighestToolUpgrade(
        this PlayerEquipment equipment)
    {
        if (equipment == null)
            return 0;

        int pickaxe =
            equipment.GetToolUpgradeLevel(ToolType.Pickaxe);

        int axe =
            equipment.GetToolUpgradeLevel(ToolType.Axe);

        int sickle =
            equipment.GetToolUpgradeLevel(ToolType.Sickle);

        return System.Math.Max(
            pickaxe,
            System.Math.Max(axe, sickle)
        );
    }
}