using UnityEngine;

public class EquipmentDataTester : MonoBehaviour
{
    [Header("Test Equipment")]
    [SerializeField] private WeaponData weapon;
    [SerializeField] private ArmorData armor;
    [SerializeField] private AccessoryData ring;
    [SerializeField] private AccessoryData necklace;

    [ContextMenu("Test Equipment")]
    public void TestEquipment()
    {
        TestItem(weapon);
        TestItem(armor);
        TestItem(ring);
        TestItem(necklace);

        TestSlots();
    }

    private void TestItem(EquipmentData data)
    {
        if (data == null)
        {
            Debug.LogError("Equipment is not assigned!");
            return;
        }

        foreach (ItemRarity rarity in
                 System.Enum.GetValues(typeof(ItemRarity)))
        {
            ItemInstance item = ItemInstance.Create(data);
            item.rarity = rarity;

            foreach (int upgrade in new int[] { 0, 10 })
            {
                item.upgradeLevel = upgrade;

                CharacterStats stats = data.GetStatBonuses(item);

                Debug.Log(
                    $"{data.itemName} | {rarity} +{upgrade} | " +
                    $"STR: {stats.strength} | " +
                    $"DEX: {stats.dexterity} | " +
                    $"INT: {stats.intelligence} | " +
                    $"VIT: {stats.vitality} | " +
                    $"PRC: {stats.precision} | " +
                    $"FTH: {stats.faith} | " +
                    $"ARM: {data.GetArmor(item)} | " +
                    $"MR: {data.GetMagicResistance(item)}"
                );
            }
        }
    }

    private void TestSlots()
    {
        if (armor != null)
        {
            Debug.Log(
                $"Armor slot: {armor.GetEquipmentSlot()}"
            );
        }

        if (ring != null)
        {
            Debug.Log(
                $"Ring -> Ring1: " +
                ring.CanEquipInSlot(EquipmentSlot.Ring1)
            );

            Debug.Log(
                $"Ring -> Ring2: " +
                ring.CanEquipInSlot(EquipmentSlot.Ring2)
            );

            Debug.Log(
                $"Ring -> Necklace: " +
                ring.CanEquipInSlot(EquipmentSlot.Necklace)
            );
        }

        if (necklace != null)
        {
            Debug.Log(
                $"Necklace -> Necklace: " +
                necklace.CanEquipInSlot(EquipmentSlot.Necklace)
            );

            Debug.Log(
                $"Necklace -> Ring1: " +
                necklace.CanEquipInSlot(EquipmentSlot.Ring1)
            );

            Debug.Log(
                $"Necklace -> Ring2: " +
                necklace.CanEquipInSlot(EquipmentSlot.Ring2)
            );
        }
    }
}