using UnityEngine;

[CreateAssetMenu(
    fileName = "NewArmor",
    menuName = "Items/Armor")]
public class ArmorData : EquipmentData
{
    [Header("Armor Type")]
    public ArmorType armorType;

    [Header("Visuals")]
    public Sprite equippedSprite;

    public EquipmentSlot GetEquipmentSlot()
    {
        switch (armorType)
        {
            case ArmorType.Helmet:
                return EquipmentSlot.Helmet;

            case ArmorType.Chestplate:
                return EquipmentSlot.Chestplate;

            case ArmorType.Leggings:
                return EquipmentSlot.Leggings;

            case ArmorType.Boots:
                return EquipmentSlot.Boots;

            default:
                throw new System.ArgumentOutOfRangeException(
                    nameof(armorType)
                );
        }
    }
}