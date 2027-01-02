using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine.SceneManagement;
using System.Collections.Generic;

[RequireComponent(typeof(NetworkObject),typeof(NetworkTransform))]
public sealed class SummonedAlly2D : NetworkBehaviour, IDamageable
{
    private static readonly HashSet<SummonedAlly2D> active=new();
    public readonly NetworkVariable<float> Health=new();
    public readonly NetworkVariable<float> MaxHealth=new();
    private PlayerSkillBook owner;
    private SummonDefinition definition;
    private float damage,life,nextAttack;
    private int scene;
    private bool prepared;
    public bool IsDead=>Health.Value<=0;
    public static int Count(PlayerSkillBook book)
    { int count=0;foreach(var summon in active)if(summon!=null&&summon.owner==book&&summon.IsSpawned)count++;return count; }
    public void Prepare(PlayerSkillBook owner,SummonDefinition definition,float value)
    {
        this.owner=owner;this.definition=definition;
        float multiplier=1+owner.Stats.SummonPower.Value/100f;
        damage=Mathf.Clamp((definition.baseDamage+value+(definition.scaling?.Value(owner.Stats.GetTotalStats())??0))*multiplier,0,100000);
        life=Time.time+Mathf.Clamp(definition.duration,.05f,3600);
        scene=SceneManager.GetActiveScene().handle;prepared=true;
    }
    public override void OnNetworkSpawn()
    {
        if(IsServer&&prepared)
        {
            MaxHealth.Value=Mathf.Clamp(definition.health*(1+owner.Stats.SummonPower.Value/100f),1,100000);
            Health.Value=MaxHealth.Value;active.Add(this);
        }
    }
    public override void OnNetworkDespawn(){active.Remove(this);base.OnNetworkDespawn();}
    private void FixedUpdate()
    {
        if(!IsServer||!IsSpawned)return;
        if(!prepared||owner==null||!owner.Ready||!owner.Stats.IsAlive||Time.time>=life||
            scene!=SceneManager.GetActiveScene().handle||!owner.GetComponent<PlayerCombat2D>().ServerCanContinue(scene))
        {NetworkObject.Despawn(true);return;}
        Vector2 origin=transform.position;
        Vector2 caster=owner.transform.position;
        Vector2 desired=caster;
        float detect=Mathf.Clamp(definition.detectionRange,.1f,50);
        IDamageable enemy=null;float nearest=float.PositiveInfinity;
        if(Vector2.Distance(origin,caster)<detect*2)
        foreach(var collider in Physics2D.OverlapCircleAll(origin,detect,owner.TargetLayers))
        {
            if(!CombatHitRules2D.TryTarget(collider,owner.gameObject,out var target))continue;
            Vector2 point=collider.ClosestPoint(origin);
            float d=Vector2.Distance(origin,point);
            if(d>=nearest||Blocked(origin,point))continue;
            nearest=d;enemy=target;desired=point;
        }
        float keep=enemy!=null?Mathf.Clamp(definition.attackRange,.1f,20):Mathf.Clamp(definition.followDistance,.1f,20);
        Vector2 delta=desired-origin;
        if(delta.magnitude>keep)
        {
            Vector2 next=Vector2.MoveTowards(origin,desired,Mathf.Clamp(definition.speed,.1f,50)*Time.fixedDeltaTime);
            if(!Blocked(origin,next))transform.position=new Vector3(next.x,next.y,transform.position.z);
        }
        else if(enemy!=null&&!enemy.IsDead&&Time.time>=nextAttack)
        {
            nextAttack=Time.time+1/Mathf.Clamp(definition.attackRate,.05f,20);
            // Credit lethal damage to the character, not the summon.
            enemy.TakeDamage(new DamageInfo(damage,definition.damageType,owner.gameObject));
        }
    }
    private bool Blocked(Vector2 a,Vector2 b)
    {
        foreach(var hit in Physics2D.LinecastAll(a,b,owner.TerrainLayers))
            if(CombatHitRules2D.IsTerrain(hit.collider,owner.TerrainLayers))return true;
        return false;
    }
    public void TakeDamage(DamageInfo hit)
    {
        if(!IsServer||!IsSpawned||!prepared||IsDead)return;
        Health.Value=Mathf.Max(0,Health.Value-DamageCalculator.CalculateRaw(hit,definition.resistances));
        if(IsDead)NetworkObject.Despawn(true);
    }
}
