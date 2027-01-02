using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

[RequireComponent(typeof(NetworkObject),typeof(NetworkTransform))]
[DisallowMultipleComponent]
public sealed class CombatArrow2D : NetworkBehaviour
{
    [SerializeField, Min(0f)] private float radius = .045f;
    private PlayerCombat2D attacker;
    private Vector2 direction;
    private float speed, remainingRange;
    private int sourceScene;
    private DamageInfo damage;
    private LayerMask targetLayers, terrainLayers;
    private bool initialized;
    private CombatStatusDefinition onHitStatus;
    private float statusMagnitude;
    private readonly List<RaycastHit2D> hits = new List<RaycastHit2D>(16);

    // Server-only data, prepared before NetworkObject.Spawn. No client RPC on projectile.
    internal void Initialize(PlayerCombat2D source, Vector2 aim, float flightSpeed, float range,
        DamageInfo hit, LayerMask targets, LayerMask terrain, int sceneHandle,CombatStatusDefinition status=null,float magnitude=1)
    {
        attacker = source;
        direction = aim.normalized;
        speed = flightSpeed;
        remainingRange = range;
        damage = hit;
        sourceScene = sceneHandle;
        targetLayers = targets;
        terrainLayers = terrain;
        onHitStatus=status;statusMagnitude=magnitude;
        initialized = true;
    }

    private void FixedUpdate()
    {
        if (!IsServer || !IsSpawned) return;
        if (!initialized || attacker == null || !attacker.ServerCanContinue(sourceScene) || remainingRange <= 0f)
        { NetworkObject.Despawn(true); return; }

        float distance = Mathf.Min(remainingRange,speed * Time.fixedDeltaTime);
        Vector2 origin = transform.position;
        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(targetLayers.value | terrainLayers.value);
        filter.useTriggers = true;
        hits.Clear();
        Physics2D.CircleCast(origin,Mathf.Clamp(radius,0f,.5f),direction,filter,hits,distance);
        float nearest = float.PositiveInfinity;
        IDamageable selected = null;
        bool stop = false;
        // Choose closest valid blocker or enemy, regardless of query result ordering.
        foreach (var entry in hits)
        {
            if (entry.collider == null || entry.distance > nearest) continue;
            bool wall = CombatHitRules2D.IsTerrain(entry.collider,terrainLayers);
            IDamageable target = null;
            bool hurt = !wall && CombatHitRules2D.LayerInMask(entry.collider.gameObject.layer,targetLayers) &&
                CombatHitRules2D.TryTarget(entry.collider,attacker.gameObject,out target);
            if (!wall && !hurt) continue;
            if (entry.distance == nearest && !wall) continue; // terrain wins ties
            nearest = entry.distance; stop = true; selected = hurt ? target : null;
        }
        if (stop)
        {
            Vector2 point = origin + direction * Mathf.Max(0f,nearest);
            transform.position = new Vector3(point.x,point.y,transform.position.z);
            if(selected!=null&&!selected.IsDead)
            {
                selected.TakeDamage(damage);
                if(onHitStatus!=null&&!selected.IsDead&&selected is Component target)
                    CombatStatusRuntime.Apply(target,onHitStatus,attacker.gameObject,statusMagnitude);
            }
            NetworkObject.Despawn(true);
            return;
        }
        Vector2 next = origin + direction * distance;
        transform.position = new Vector3(next.x,next.y,transform.position.z);
        remainingRange -= distance;
        if (remainingRange <= 0f) NetworkObject.Despawn(true);
    }
}
