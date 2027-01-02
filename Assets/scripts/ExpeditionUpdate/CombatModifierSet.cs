using System;
using UnityEngine;

// One accumulator for passive, aura, equipment and timed modifiers.
public sealed class CombatModifierSet
{
    readonly float[] values = new float[Enum.GetValues(typeof(SkillModifierKind)).Length];
    public void Add(SkillModifierKind stat, float value)
    {
        int i = (int)stat;
        if(i<0 || i>=values.Length || !SkillCatalog.Finite(value)) return;
        values[i] = Mathf.Clamp(values[i]+Mathf.Clamp(value,-100000,100000),-100000,100000);
    }
    public void Add(SkillModifier[] mods, float factor = 1)
    {
        if(mods==null || !SkillCatalog.Finite(factor)) return;
        foreach(var m in mods) if(m!=null) Add(m.stat,m.amount*factor);
    }
    public float Get(SkillModifierKind stat)
    { int i=(int)stat; return i>=0&&i<values.Length?values[i]:0; }

    public static void CollectEquipment(PlayerEquipment equipment,CombatModifierSet mods, ref CombatResistances resist)
    {
        if(equipment==null||!equipment.IsSpawned||!equipment.IsEquipmentInitialized.Value||equipment.Database==null) return;
        foreach(var slot in PlayerEquipment.GetAllSlots())
        {
            var item=equipment.GetEquippedItem(slot);
            if(item==null || !(item.GetData(equipment.Database) is EquipmentData data)) continue;
            float factor=item.GetTotalMultiplier();
            if(!SkillCatalog.Finite(factor)||factor<0) continue;
            mods.Add(data.combatModifiers,factor);
            resist.Add(data.GetResistances(item));
        }
    }
}

[Serializable]
public struct CombatResistances
{
    public float physical, fire, frost, lightning, poison, holy, shadow, magic;
    public float Get(DamageType type)
    {
        switch(type)
        {
            case DamageType.Physical:return physical;
            case DamageType.Fire:return fire;
            case DamageType.Frost:return frost;
            case DamageType.Lightning:return lightning;
            case DamageType.Poison:return poison;
            case DamageType.Holy:return holy;
            case DamageType.Shadow:return shadow;
            case DamageType.Magic:return magic;
            default:return 0;
        }
    }
    public void Add(CombatResistances b)
    {
        physical+=b.physical;fire+=b.fire;frost+=b.frost;lightning+=b.lightning;
        poison+=b.poison;holy+=b.holy;shadow+=b.shadow;magic+=b.magic;
    }
    public CombatResistances Scale(float value)
    { return new CombatResistances {physical=physical*value,fire=fire*value,frost=frost*value,lightning=lightning*value,
        poison=poison*value,holy=holy*value,shadow=shadow*value,magic=magic*value}; }
    public static CombatResistances Legacy(float armor,float magic)
    { return new CombatResistances{physical=armor,magic=magic,fire=magic,frost=magic,lightning=magic,poison=magic,holy=magic,shadow=magic}; }
}
