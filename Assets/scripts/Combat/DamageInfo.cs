using System;
using UnityEngine;

[Serializable]
public struct DamagePart
{
    public DamageType type;
    public float amount;
    public DamagePart(DamageType type,float amount) { this.type=type;this.amount=amount; }
}

public struct DamageInfo
{
    public float amount;
    public DamageType damageType;
    public GameObject source;
    public bool isCritical;
    public float armorPenetrationPercent;
    public Vector2 knockback;
    public float radialKnockback;
    // Optional multi-channel hit. Each component is reduced independently, rounded once at receiver.
    public DamagePart[] parts;

    public DamageInfo(float amount,DamageType damageType,GameObject source=null,bool isCritical=false)
    {
        this.amount=amount;this.damageType=damageType;this.source=source;this.isCritical=isCritical;parts=null;knockback=Vector2.zero;radialKnockback=0;
        var stats=source!=null?source.GetComponent<PlayerStats>():null;
        armorPenetrationPercent=stats!=null?stats.ArmorPenetration.Value:0;
    }
    public DamageInfo(DamagePart[] parts,GameObject source,bool critical)
        : this(0,parts!=null&&parts.Length>0?parts[0].type:DamageType.Physical,source,critical)
    {
        this.parts=parts;
        if(parts!=null) foreach(var p in parts)
            if(SkillCatalog.Finite(p.amount)&&p.amount>0) amount+=Mathf.Min(10000000,p.amount);
    }
}
