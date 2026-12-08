using UnityEngine;

public class WeaponDataTester : MonoBehaviour
{
    [SerializeField] private WeaponData weapon;

    [ContextMenu("Test Weapon")]
    public void TestWeapon()
    {
        if (weapon == null)
        {
            Debug.LogError("Weapon is not assigned!");
            return;
        }

        foreach (ItemRarity rarity in 
                 System.Enum.GetValues(typeof(ItemRarity)))
        {
            ItemInstance item = ItemInstance.Create(weapon);
            item.rarity = rarity;

            foreach (int upgrade in new int[] { 0, 5, 10 })
            {
                item.upgradeLevel = upgrade;

                CharacterStats stats = weapon.GetStatBonuses(item);
                float damage = weapon.CalculateBaseDamage(item);

                Debug.Log(
                    $"{weapon.itemName} | {rarity} +{upgrade} | " +
                    $"STR: {stats.strength} | " +
                    $"DEX: {stats.dexterity} | " +
                    $"INT: {stats.intelligence} | " +
                    $"VIT: {stats.vitality} | " +
                    $"LCK: {stats.luck} | " +
                    $"DMG: {damage:F1}"
                );
            }
        }
    }
}