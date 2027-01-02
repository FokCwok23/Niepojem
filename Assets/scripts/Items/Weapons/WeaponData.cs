using UnityEngine;
using UnityEngine.Serialization;
using System;
using System.Collections.Generic;

[Serializable]
public sealed class WeaponDamageChannel
{
    public DamageType type;
    [Min(0)] public float baseDamage;
    public SkillStatScaling scaling = new SkillStatScaling();
    [Tooltip("Physical Power for physical; Magic Power for nonphysical. True damage has no power bonus.")]
    public bool applyDerivedPower = true;
    public float Evaluate(CharacterStats stats, PlayerStats runtime)
    {
        float power = runtime == null || !applyDerivedPower || type == DamageType.True ? 0 :
            (type == DamageType.Physical ? runtime.PhysicalPower.Value : runtime.MagicPower.Value);
        float damage = baseDamage + (scaling?.Value(stats) ?? 0) + baseDamage * power / 100f;
        return SkillCatalog.Finite(damage) ? Mathf.Clamp(damage,0,10000000) : 0;
    }
}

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

    [Header("Damage channels — optional; each has its own scaling")]
    public WeaponDamageChannel[] damageChannels = Array.Empty<WeaponDamageChannel>();
    [Tooltip("If a legacy melee variant has no channels, split this share of its damage into the chosen element.")]
    [Range(0,50)] public float legacyMeleeElementPercent = 10;
    public DamageType legacyMeleeElement = DamageType.Fire;
    [Min(0)] public float baseDamage;

    [Header("Per-weapon attack geometry (0 uses PlayerCombat2D defaults)")]
    [Min(0)] public float meleeWidth;
    [Min(0)] public float projectileSpeed;
    [Range(1,8)] public int projectilesPerAttack = 1;
    [Range(0,50)] public float projectileSpreadDegrees;
    public bool splitVolleyDamage = true;
    [Min(0)] public float knockback;
    [Header("Damage Scaling (legacy fallback when channels empty)")]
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

    private float LegacyDamage(CharacterStats stats)
    {
        if (stats == null)
            return 0f;

        float damage = baseDamage +
            stats.strength * strengthScaling +
            stats.dexterity * dexterityScaling +
            stats.intelligence * intelligenceScaling +
            stats.vitality * vitalityScaling +
            stats.precision * precisionScaling +
            stats.faith * faithScaling;

        return SkillCatalog.Finite(damage) ? Mathf.Clamp(damage,0,10000000) : 0;
    }

    public bool IsMelee => weaponType == WeaponType.Sword || weaponType == WeaponType.Lance;
    public DamagePart[] BuildDamageParts(CharacterStats stats, PlayerStats runtime = null, float criticalMultiplier = 1)
    {
        var result = new List<DamagePart>();
        void Add(DamageType type, float value)
        { if(SkillCatalog.Finite(value)&&value>0) result.Add(new DamagePart(type, Mathf.Clamp(value * criticalMultiplier,0,10000000))); }
        if(damageChannels != null && damageChannels.Length>0)
        {
            foreach(var channel in damageChannels) if(channel!=null) Add(channel.type,channel.Evaluate(stats,runtime));
        }
        else
        {
            float total=LegacyDamage(stats);
            float bonusBase=baseDamage>0?baseDamage:total;
            bool melee=weaponType==WeaponType.Sword||weaponType==WeaponType.Lance;
            float physical=runtime!=null?runtime.PhysicalPower.Value:0;
            float magic=runtime!=null?runtime.MagicPower.Value:0;
            if(melee)
            {
                float portion=Mathf.Clamp(legacyMeleeElementPercent,0,50)/100f;
                DamageType element=legacyMeleeElement;
                if(element==DamageType.Physical||element==DamageType.True||element==DamageType.Magic) element=DamageType.Fire;
                Add(DamageType.Physical,(total+bonusBase*physical/100f)*(1-portion));
                Add(element,(total+bonusBase*magic/100f)*portion);
            }
            else
            {
                float power=damageType==DamageType.Physical?physical:damageType==DamageType.True?0:magic;
                Add(damageType,total+bonusBase*power/100f);
            }
        }
        return result.ToArray();
    }
    public float CalculateDamage(CharacterStats stats)
    {
        float total=0; foreach(var part in BuildDamageParts(stats)) total+=part.amount; return total;
    }
    public float GetAttackCooldown()
    {
        return 1f / Mathf.Max(0.01f, attackSpeed);
    }
}