using UnityEngine;

public class WeaponDataTester : MonoBehaviour
{
    [SerializeField] private WeaponData weapon;

    [Header("Test Character Stats")]
    [SerializeField] private CharacterStats characterStats =
        new CharacterStats(20, 10, 10, 10, 10, 10);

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

                CharacterStats bonuses =
                    weapon.GetStatBonuses(item);

                CharacterStats finalStats =
                    characterStats + bonuses;

                float damage =
                    weapon.CalculateDamage(finalStats);

                Debug.Log(
                    $"{weapon.itemName} | {rarity} +{upgrade} | " +
                    $"Bonus STR: {bonuses.strength} | " +
                    $"Bonus DEX: {bonuses.dexterity} | " +
                    $"Bonus INT: {bonuses.intelligence} | " +
                    $"Bonus VIT: {bonuses.vitality} | " +
                    $"Bonus PRC: {bonuses.precision} | " +
                    $"Bonus FTH: {bonuses.faith} | " +
                    $"Total STR: {finalStats.strength} | " +
                    $"DMG: {damage:F1}"
                );
            }
        }
    }
}