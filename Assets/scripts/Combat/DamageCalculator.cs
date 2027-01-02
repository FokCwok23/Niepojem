using UnityEngine;

public static class DamageCalculator
{
    public static float CalculateRaw(DamageInfo damage, CombatResistances resist)
    {
        float Calc(DamageType type,float amount)
        {
            if(!SkillCatalog.Finite(amount)||amount<=0) return 0;
            amount=Mathf.Min(amount,10000000);
            if(type==DamageType.True) return amount;
            float resistance=resist.Get(type);
            resistance=SkillCatalog.Finite(resistance)?Mathf.Clamp(resistance,0,100000):0;
            if(type==DamageType.Physical)
                resistance*=1-Mathf.Clamp(SkillCatalog.Finite(damage.armorPenetrationPercent)?damage.armorPenetrationPercent:0,0,90)/100f;
            return amount*100f/(100f+resistance);
        }
        float total=0;
        if(damage.parts!=null&&damage.parts.Length>0)
            foreach(var part in damage.parts) total+=Calc(part.type,part.amount);
        else total=Calc(damage.damageType,damage.amount);
        return SkillCatalog.Finite(total)?Mathf.Clamp(total,0,10000000):0;
    }
    public static int CalculateDamage(DamageInfo damage,CombatResistances resistance)
    {
        float value=CalculateRaw(damage,resistance);
        return value>0?Mathf.Max(1,Mathf.RoundToInt(value)):0;
    }
    public static int CalculateDamage(DamageInfo damage,float armor,float magicResistance) =>
        CalculateDamage(damage,CombatResistances.Legacy(armor,magicResistance));
}
