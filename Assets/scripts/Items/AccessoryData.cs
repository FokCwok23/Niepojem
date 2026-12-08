using UnityEngine;

[CreateAssetMenu(
    fileName = "NewAccessory",
    menuName = "Items/Accessory")]
public class AccessoryData : EquipmentData
{
    [Header("Accessory Type")]
    public AccessoryType accessoryType;

    public bool CanEquipInSlot(EquipmentSlot slot)
    {
        switch (accessoryType)
        {
            case AccessoryType.Necklace:
                return slot == EquipmentSlot.Necklace;

            case AccessoryType.Ring:
                return slot == EquipmentSlot.Ring1 ||
                       slot == EquipmentSlot.Ring2;

            default:
                return false;
        }
    }
}