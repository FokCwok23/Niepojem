using System;
using UnityEngine;

public enum PrimaryCombatStat { STR, VIT, DEX, PRC, INT, FTH }
[Serializable]
public sealed class DerivedStatRule
{
    public PrimaryCombatStat main;
    public PrimaryCombatStat synergyA, synergyB;
    public float mainWeight = .75f;
    public float synergyWeightA = .125f, synergyWeightB = .125f;
    public float coefficient = .8f;
    public float baseValue = 0f;
    public float maximum = 100f;

    public DerivedStatRule() {}
    public DerivedStatRule(PrimaryCombatStat main, PrimaryCombatStat a, PrimaryCombatStat b, float coefficient, float max, float initial = 0f)
    { this.main=main; synergyA=a; synergyB=b; this.coefficient=coefficient; maximum=max; baseValue=initial; }
    public static float Read(CharacterStats s, PrimaryCombatStat type)
    {
        if (s == null) return 0f;
        switch(type)
        {
            case PrimaryCombatStat.STR: return s.strength;
            case PrimaryCombatStat.VIT: return s.vitality;
            case PrimaryCombatStat.DEX: return s.dexterity;
            case PrimaryCombatStat.PRC: return s.precision;
            case PrimaryCombatStat.INT: return s.intelligence;
            case PrimaryCombatStat.FTH: return s.faith;
            default: return 0;
        }
    }
    public float Evaluate(CharacterStats s)
    {
        float v = baseValue + coefficient * (Read(s,main)*mainWeight + Read(s,synergyA)*synergyWeightA + Read(s,synergyB)*synergyWeightB);
        return SkillCatalog.Finite(v) && SkillCatalog.Finite(maximum) ? Mathf.Clamp(v,0,Mathf.Max(0,maximum)) : 0;
    }
}

[CreateAssetMenu(menuName="Combat/Balance Profile",fileName="CombatBalanceProfile")]
public sealed class CombatBalanceProfile : ScriptableObject
{
    [Header("Natural resources: cap 100, flat item/skill bonus separately")]
    public DerivedStatRule health = new(PrimaryCombatStat.VIT,PrimaryCombatStat.STR,PrimaryCombatStat.FTH,.9f,100,5);
    public DerivedStatRule stamina = new(PrimaryCombatStat.DEX,PrimaryCombatStat.VIT,PrimaryCombatStat.PRC,.9f,100,5);
    public DerivedStatRule mana = new(PrimaryCombatStat.INT,PrimaryCombatStat.FTH,PrimaryCombatStat.PRC,.9f,100,5);
    [Min(0)] public int extraResourceCap = 20;
    [Header("STR")]
    public DerivedStatRule physicalPower = new(PrimaryCombatStat.STR,PrimaryCombatStat.VIT,PrimaryCombatStat.DEX,.8f,300);
    public DerivedStatRule armorPenetration = new(PrimaryCombatStat.STR,PrimaryCombatStat.PRC,PrimaryCombatStat.DEX,.35f,65);
    [Header("VIT")]
    public DerivedStatRule knockbackResistance = new(PrimaryCombatStat.VIT,PrimaryCombatStat.STR,PrimaryCombatStat.DEX,.35f,80);
    [Header("DEX")]
    public DerivedStatRule attackSpeed = new(PrimaryCombatStat.DEX,PrimaryCombatStat.PRC,PrimaryCombatStat.STR,.4f,150);
    [Header("PRC")]
    public DerivedStatRule criticalChance = new(PrimaryCombatStat.PRC,PrimaryCombatStat.DEX,PrimaryCombatStat.FTH,.2f,60);
    public DerivedStatRule criticalDamage = new(PrimaryCombatStat.PRC,PrimaryCombatStat.STR,PrimaryCombatStat.INT,.5f,150);
    [Header("INT")]
    public DerivedStatRule magicPower = new(PrimaryCombatStat.INT,PrimaryCombatStat.FTH,PrimaryCombatStat.PRC,.8f,300);
    [Header("FTH")]
    public DerivedStatRule healingPower = new(PrimaryCombatStat.FTH,PrimaryCombatStat.INT,PrimaryCombatStat.VIT,.8f,300);
    public DerivedStatRule summonPower = new(PrimaryCombatStat.FTH,PrimaryCombatStat.INT,PrimaryCombatStat.VIT,.8f,300);
    // Bonus caps are for balance only. Primary stats have no 100-point limit.
    public static int Resource(DerivedStatRule rule, CharacterStats s, float flatBonus, int cap)
    {
        float raw = rule != null ? rule.Evaluate(s) : 5;
        float bonus = SkillCatalog.Finite(flatBonus) ? Mathf.Clamp(flatBonus,-raw,Mathf.Max(0,cap)) : 0;
        return Mathf.Clamp(Mathf.RoundToInt(raw + bonus),1,100000);
    }
}
