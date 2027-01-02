using System;
using UnityEngine;

public enum SkillKind { Active, Passive, Aura }
public enum SkillElement { Physical, Fire, Frost, Lightning, Poison, Holy, Shadow, Magic }
public enum SkillModifierKind
{
    SkillDamagePercent, SkillHealingPercent, SkillCooldownReductionPercent, SkillManaCostReductionPercent,
    StrengthFlat, VitalityFlat, DexterityFlat, PrecisionFlat, IntelligenceFlat, FaithFlat,
    MaxHealthFlat, MaxManaFlat, MaxStaminaFlat, PhysicalPowerPercent, ArmorPenetrationPercent,
    KnockbackResistancePercent, AttackSpeedPercent, CriticalChancePoints, CriticalDamagePoints,
    MagicPowerPercent, HealingPowerPercent, SummonPowerPercent,
    ArmorFlat, FireResistanceFlat, FrostResistanceFlat, LightningResistanceFlat, PoisonResistanceFlat,
    HolyResistanceFlat, ShadowResistanceFlat, MovementSpeedPercent
}

[Serializable]
public sealed class SkillModifier
{
    public SkillModifierKind stat;
    [Tooltip("Percentage points or flat amount, as indicated by the stat.")] public float amount;
}

[Serializable]
public sealed class SkillEffectEntry
{
    public SkillEffectDefinition effect;
    [Min(0)] public float value;
}

[Serializable]
public sealed class SkillTierDefinition
{
    [Header("Progression (base tier determines requirements)")]
    [Min(1)] public int requiredLevel = 1;
    [Min(1)] public int pointCost = 1;
    [Header("Active skill")]
    [Min(0)] public int manaCost;
    [Min(0)] public float cooldown = 1f;
    [Min(0.1f)] public float range = 6f;
    [Min(0.1f)] public float radius = 2f;
    [Range(1, 32)] public int maxTargets = 4;
    public bool requiresLineOfSight = true;
    public SkillEffectEntry[] effects = Array.Empty<SkillEffectEntry>();
    [Header("Equipped passive / enabled aura")]
    public SkillModifier[] modifiers = Array.Empty<SkillModifier>();
    [Range(0, 95)] public float reserveManaPercent;
    public bool affectsParty;
    [Min(0)] public float auraRadius = 6f;
}

[Serializable]
public sealed class SkillRaceVariant
{
    public RaceData race;
    public string displayName;
    public Sprite icon;
    [TextArea] public string description;
    [Tooltip("One entry per base tier. Race variants change effects and parameters, not unlock costs. Empty = base tiers.")]
    public SkillTierDefinition[] tiers = Array.Empty<SkillTierDefinition>();
}

[CreateAssetMenu(menuName = "Skills/Skill Definition", fileName = "Skill")]
public sealed class SkillDefinition : ScriptableObject
{
    [Tooltip("Stable unique ASCII ID, 1–40 characters. Never rename after release.")]
    public string skillId;
    public string displayName;
    [TextArea] public string description;
    public Sprite icon;
    public SkillKind kind;
    // Active skills always require Combat Mode; no per-skill bypass.
    public bool allowInSafeScenes;
    public bool restrictWeapon;
    public WeaponType[] allowedWeapons = Array.Empty<WeaponType>();
    [Tooltip("Active: 3 or 5 tiers. Passive and aura may also have 1 tier.")]
    public SkillTierDefinition[] tiers = Array.Empty<SkillTierDefinition>();
    [Tooltip("Normally three race entries. Unknown race uses the base configuration.")]
    public SkillRaceVariant[] raceVariants = Array.Empty<SkillRaceVariant>();

    public int MaxRank => tiers == null ? 0 : tiers.Length;
    public SkillRaceVariant Variant(string raceId)
    {
        if (raceVariants != null)
            foreach (var v in raceVariants)
                if (v != null && v.race != null && v.race.raceId == raceId) return v;
        return null;
    }
    public string NameFor(string raceId)
    {
        var v = Variant(raceId);
        return v != null && !string.IsNullOrWhiteSpace(v.displayName) ? v.displayName :
            string.IsNullOrWhiteSpace(displayName) ? skillId : displayName;
    }
    public string DescriptionFor(string raceId)
    {
        var v = Variant(raceId);
        return v != null && !string.IsNullOrWhiteSpace(v.description) ? v.description : description;
    }
    public Sprite IconFor(string raceId)
    {
        var v = Variant(raceId);
        return v != null && v.icon != null ? v.icon : icon;
    }
    public SkillTierDefinition BaseTier(int rank) => rank >= 1 && rank <= MaxRank ? tiers[rank - 1] : null;
    public SkillTierDefinition Tier(string raceId, int rank)
    {
        var b = BaseTier(rank);
        if (b == null) return null;
        var v = Variant(raceId);
        if (v != null && v.tiers != null && v.tiers.Length == MaxRank && v.tiers[rank - 1] != null)
            return v.tiers[rank - 1];
        return b;
    }
    public bool AllowsWeapon(WeaponData weapon)
    {
        if (!restrictWeapon) return true;
        if (weapon == null || allowedWeapons == null) return false;
        foreach (var type in allowedWeapons) if (weapon.weaponType == type) return true;
        return false;
    }
}
