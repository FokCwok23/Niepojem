using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Components;

[CreateAssetMenu(menuName="Skills/Effects/Summon",fileName="SummonEffect")]
public sealed class SummonSkillEffect : SkillEffectDefinition
{
    public SummonDefinition definition;
    public override string Describe(float value) => definition!=null?$"{definition.name} • {definition.duration:0.#}s • HP {definition.health:0.#} • base DMG {definition.baseDamage+value:0.##}":"Unconfigured summon";
    public override bool CanExecute(SkillCastContext c,float value)
    {
        if(!base.CanExecute(c,value)||definition==null||definition.prefab==null||!c.Visible(c.Point))return false;
        var d=definition;
        return d.prefab.GetComponent<SummonedAlly2D>()!=null&&d.prefab.GetComponent<NetworkObject>()!=null&&
            d.prefab.GetComponent<NetworkTransform>()!=null&&SkillCatalog.Finite(d.health)&&d.health>0&&
            SkillCatalog.Finite(d.baseDamage)&&SkillCatalog.Finite(d.duration)&&d.duration>0&&
            SkillCatalog.Finite(d.speed)&&SkillCatalog.Finite(d.attackRange)&&SkillCatalog.Finite(d.attackRate)&&
            SkillCatalog.Finite(d.followDistance)&&SkillCatalog.Finite(d.detectionRange)&&
            SkillCatalog.Finite(value+(d.scaling?.Value(c.Stats.GetTotalStats())??0))&&
            SummonedAlly2D.Count(c.Book)<Mathf.Clamp(d.maxPerCaster,1,8);
    }
    public override void Execute(SkillCastContext c,float value)
    {
        if(!CanExecute(c,value))return;
        GameObject obj=null;
        try
        {
            obj=Instantiate(definition.prefab,new Vector3(c.Point.x,c.Point.y,c.Caster.transform.position.z),Quaternion.identity);
            obj.GetComponent<SummonedAlly2D>().Prepare(c.Book,definition,value);
            obj.GetComponent<NetworkObject>().Spawn(true);
            if(!obj.GetComponent<NetworkObject>().IsSpawned)Destroy(obj);
        }
        catch(System.Exception ex)
        {
            Debug.LogError("[Summon] Register your prefab in GameNetworkPrefabs. "+ex);
            if(obj!=null)
            {
                var net=obj.GetComponent<NetworkObject>();
                if(net!=null&&net.IsSpawned)net.Despawn(true);else Destroy(obj);
            }
        }
    }
}
