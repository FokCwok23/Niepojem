using UnityEngine;
using System;

[CreateAssetMenu(menuName="Combat/Status Definition",fileName="Status")]
public sealed class CombatStatusDefinition : ScriptableObject
{
    public string statusId;
    public string displayName;
    public Sprite icon;
    [Min(.05f)] public float duration=5;
    [Range(1,10)] public int maxStacks=1;
    public bool refreshDuration=true;
    [Min(.1f)] public float tickInterval=1;
    public DamageType periodicDamageType=DamageType.Poison;
    [Min(0)] public float periodicDamage;
    [Min(0)] public float periodicHealing;
    [Range(0,95)] public float slowPercent;
    public bool stun;
    public SkillModifier[] modifiers=Array.Empty<SkillModifier>();
    public string Label => string.IsNullOrWhiteSpace(displayName)?statusId:displayName;
    public bool Valid => SkillCatalog.ValidId(statusId)&&SkillCatalog.Finite(duration)&&duration>0&&
        SkillCatalog.Finite(tickInterval)&&tickInterval>0&&SkillCatalog.Finite(periodicDamage)&&periodicDamage>=0&&
        SkillCatalog.Finite(periodicHealing)&&periodicHealing>=0&&SkillCatalog.Finite(slowPercent);
}
