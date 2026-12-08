using UnityEngine;

[CreateAssetMenu(
    fileName = "NewWeapon",
    menuName = "Items/Weapon")]
public class WeaponData : EquipmentData
{
    [Header("Combat")]
    public WeaponType weaponType;
    public WeaponAttackType attackType;
    public DamageType damageType;

    [Min(0f)]
    public float baseDamage = 10f;

    [Min(0.01f)]
    public float attackSpeed = 1f;

    [Min(0f)]
    public float attackRange = 2f;

    [Header("Critical Hit")]
    [Range(0f, 100f)]
    public float criticalChance = 5f;

    [Min(1f)]
    public float criticalMultiplier = 1.5f;

    [Header("Resource Costs")]
    [Min(0)]
    public int staminaCost;

    [Min(0)]
    public int manaCost;

    [Header("Visuals")]
    public GameObject weaponPrefab;
    public GameObject projectilePrefab;

    public float CalculateBaseDamage(ItemInstance item)
    {
        if (item == null || item.itemId != itemId)
            return 0f;

        return item.CalculateStat(baseDamage);
    }

    public float GetAttackCooldown()
    {
        return 1f / Mathf.Max(0.01f, attackSpeed);
    }
}