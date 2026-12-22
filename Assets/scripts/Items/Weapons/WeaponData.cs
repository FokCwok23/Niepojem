using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(
    fileName = "NewWeapon",
    menuName = "Items/Weapon")]
public class WeaponData : EquipmentData
{
    [Header("Combat")]
    public WeaponType weaponType;
    public WeaponAttackType attackType;
    public DamageType damageType;

    [Min(0.01f)]
    public float attackSpeed = 1f;

    [Min(0f)]
    public float attackRange = 2f;

    [Header("Damage Scaling")]
    [Min(0f)] public float strengthScaling;
    [Min(0f)] public float dexterityScaling;
    [Min(0f)] public float intelligenceScaling;
    [Min(0f)] public float vitalityScaling;
    [FormerlySerializedAs("luckScaling")]
    [Min(0f)] public float precisionScaling;
    [Min(0f)] public float faithScaling;

    [Header("Critical Hit")]
    [Range(0f, 100f)]
    public float criticalChance = 5f;

    [Min(1f)]
    public float criticalMultiplier = 1.5f;

    [Header("Resource Costs")]
    [Min(0)] public int staminaCost;
    [Min(0)] public int manaCost;

    [Header("Equipment Visuals")]
    public Sprite equippedSprite;

    public Vector2 equippedOffset = Vector2.zero;

    public float equippedRotation = 0f;

    public Vector2 equippedScale = Vector2.one;

    [Header("Combat Prefabs")]
    public GameObject weaponPrefab;
    public GameObject projectilePrefab;

    public float CalculateDamage(CharacterStats stats)
    {
        if (stats == null)
            return 0f;

        float damage =
            stats.strength * strengthScaling +
            stats.dexterity * dexterityScaling +
            stats.intelligence * intelligenceScaling +
            stats.vitality * vitalityScaling +
            stats.precision * precisionScaling +
            stats.faith * faithScaling;

        return Mathf.Max(0f, damage);
    }

    public float GetAttackCooldown()
    {
        return 1f / Mathf.Max(0.01f, attackSpeed);
    }
}