using UnityEngine;

[CreateAssetMenu(
    fileName = "NewArmor",
    menuName = "Items/Armor")]
public class ArmorData : EquipmentData
{
    [Header("Armor Type")]
    public ArmorType armorType;

    [Header("Equipment Visuals")]
    public Sprite equippedSprite;

    public Vector2 equippedOffset = Vector2.zero;

    public float equippedRotation = 0f;

    public Vector2 equippedScale = Vector2.one;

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

            default:
                throw new System.ArgumentOutOfRangeException(
                    nameof(armorType)
                );
        }
    }
}