using UnityEngine;

[CreateAssetMenu(menuName="Combat/Summon Definition",fileName="Summon")]
public sealed class SummonDefinition : ScriptableObject
{
    public GameObject prefab;
    [Min(1)] public float health=10;
    [Min(0)] public float baseDamage=1;
    public DamageType damageType=DamageType.Physical;
    public SkillStatScaling scaling=new();
    [Min(.05f)] public float duration=15;
    [Min(.1f)] public float speed=6, attackRate=1, attackRange=1.5f, detectionRange=8, followDistance=2;
    [Range(1,8)] public int maxPerCaster=1;
    public CombatResistances resistances;
}
