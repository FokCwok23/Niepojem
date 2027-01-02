using UnityEngine;

[CreateAssetMenu(menuName="Skills/Effects/Projectile",fileName="ProjectileEffect")]
public sealed class ProjectileSkillEffect : SkillEffectDefinition
{
    public GameObject projectilePrefab;
    public SkillElement element;
    public SkillStatScaling scaling=new();
    [Min(1)] public float speed=20;
    [Range(1,8)] public int count=1;
    [Range(0,90)] public float spread;
    public bool splitDamage=true;
    public bool canCrit;
    [Range(0,100)]public float baseCritChance;
    [Min(1)]public float baseCritMultiplier=1.5f;
    public CombatStatusDefinition onHitStatus;
    [Min(0)] public float statusMagnitude=1;
    public override string Describe(float value) => $"{element} projectile • Base {value:0.##} • {count} shot(s)\nScaling: {scaling?.Describe()}";
    public override bool CanExecute(SkillCastContext c,float value)
    {
        if(!base.CanExecute(c,value))return false;
        var combat=c.Book.GetComponent<PlayerCombat2D>();
        return combat!=null&&combat.ValidProjectile(projectilePrefab!=null?projectilePrefab:combat.DefaultProjectile)&&
            (onHitStatus==null||onHitStatus.Valid)&&SkillCatalog.Finite(speed)&&SkillCatalog.Finite(spread)&&
            SkillCatalog.Finite(value+(scaling?.Value(c.Stats.GetTotalStats())??0));
    }
    public override void Execute(SkillCastContext c,float value)
    {
        if(!CanExecute(c,value))return;
        var combat=c.Book.GetComponent<PlayerCombat2D>();
        var prefab=projectilePrefab!=null?projectilePrefab:combat.DefaultProjectile;
        var type=GenericSkillEffect.ToType(element);
        float power=type==DamageType.Physical?c.Stats.PhysicalPower.Value:c.Stats.MagicPower.Value;
        float total=Mathf.Clamp((value+(scaling?.Value(c.Stats.GetTotalStats())??0)+value*power/100f)*
            Mathf.Max(0,1+c.Stats.CombatModifier(SkillModifierKind.SkillDamagePercent)/100f),0,100000);
        bool crit=canCrit&&Random.value*100<Mathf.Clamp(baseCritChance+c.Stats.CriticalChance.Value,0,100);
        if(crit)total=Mathf.Clamp(total*Mathf.Clamp(baseCritMultiplier+c.Stats.CriticalDamage.Value/100,1,100),0,100000);
        int shots=Mathf.Clamp(count,1,8);
        for(int i=0;i<shots;i++)
        {
            float angle=shots==1?0:Mathf.Lerp(-spread/2,spread/2,(float)i/(shots-1));
            Vector2 aim=Quaternion.Euler(0,0,angle)*c.Direction;
            combat.SpawnSkillProjectile(prefab,aim,c.Tier.range,speed,
                new DamageInfo(total/(splitDamage?shots:1),type,c.Caster,crit),c.Book.TargetLayers,c.Book.TerrainLayers,onHitStatus,statusMagnitude);
        }
    }
}
