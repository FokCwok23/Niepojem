using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

// Configurable generic operation: no authored status/skill assets are provided.
[CreateAssetMenu(menuName="Skills/Effects/Apply Status",fileName="StatusEffect")]
public sealed class StatusSkillEffect : SkillEffectDefinition
{
    public CombatStatusDefinition status;
    public GenericSkillTarget target=GenericSkillTarget.Self;
    public override string Describe(float value) => status!=null?$"{status.Label} • {status.duration:0.#}s • x{value:0.##}":"Unconfigured status";
    public override bool CanExecute(SkillCastContext c,float value)=>base.CanExecute(c,value)&&status!=null&&status.Valid;
    public override void Execute(SkillCastContext c,float value)
    {
        if(!CanExecute(c,value))return;
        if(target==GenericSkillTarget.Self){CombatStatusRuntime.Apply(c.Stats,status,c.Caster,value);return;}
        Vector2 center=target==GenericSkillTarget.EnemyCircleCursor||target==GenericSkillTarget.PartyCircleCursor?c.Point:c.Origin;
        if(!c.Visible(center))return;
        var list=new List<Component>();
        bool party=target==GenericSkillTarget.PartyCircleCaster||target==GenericSkillTarget.PartyCircleCursor;
        if(party)
        {
            foreach(var client in NetworkManager.Singleton.ConnectedClientsList)
            {
                var stats=client.PlayerObject!=null?client.PlayerObject.GetComponent<PlayerStats>():null;
                if(stats!=null&&stats.IsAlive&&stats.IsInitialized.Value&&Vector2.Distance(center,stats.transform.position)<=c.Tier.radius&&c.Visible(stats.transform.position))list.Add(stats);
            }
        }
        else
        {
            var seen=new HashSet<IDamageable>();
            float range=target==GenericSkillTarget.EnemyForward?c.Tier.range:c.Tier.radius;
            foreach(var col in Physics2D.OverlapCircleAll(center,Mathf.Clamp(range,.1f,100),c.Book.TargetLayers))
            {
                if(!CombatHitRules2D.TryTarget(col,c.Caster,out var dmg)||seen.Contains(dmg)||!(dmg is Component obj))continue;
                Vector2 pos=col.ClosestPoint(center);
                if(target==GenericSkillTarget.EnemyForward&&Vector2.Angle(c.Direction,pos-c.Origin)>25)continue;
                if(!c.Visible(pos))continue;
                seen.Add(dmg);list.Add(obj);
            }
        }
        list.Sort((a,b)=>((Vector2)a.transform.position-center).sqrMagnitude.CompareTo(((Vector2)b.transform.position-center).sqrMagnitude));
        for(int i=0;i<Mathf.Min(c.Tier.maxTargets,list.Count);i++)CombatStatusRuntime.Apply(list[i],status,c.Caster,value);
    }
}
