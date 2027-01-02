using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public enum GenericSkillOperation { Damage, Heal, RestoreMana, RestoreStamina }
public enum GenericSkillTarget { Self, EnemyCircleCaster, EnemyCircleCursor, EnemyForward, PartyCircleCaster, PartyCircleCursor }

[Serializable]
public sealed class SkillStatScaling
{
    public float strength, vitality, dexterity, precision, intelligence, faith;
    public string Describe() => $"STR {strength:0.##}, VIT {vitality:0.##}, DEX {dexterity:0.##}, PRC {precision:0.##}, INT {intelligence:0.##}, FTH {faith:0.##}";
    public float Value(CharacterStats s) => s == null ? 0 :
        s.strength * strength + s.vitality * vitality + s.dexterity * dexterity +
        s.precision * precision + s.intelligence * intelligence + s.faith * faith;
}

// These are generic effect operations, not authored skills. As the combat pipeline grows,
// replace only this adapter or provide custom derived effects (projectiles, summon, statuses).
[CreateAssetMenu(menuName = "Skills/Effects/Generic Effect", fileName = "GenericSkillEffect")]
public sealed class GenericSkillEffect : SkillEffectDefinition
{
    public GenericSkillOperation operation;
    public GenericSkillTarget target;
    public SkillElement element;
    public SkillStatScaling scaling = new SkillStatScaling();
    [Range(1,180)] public float forwardAngle = 35f;
    [Min(0)] public float knockback;
    public bool canCrit;
    [Range(0,100)] public float baseCritChance;
    [Min(1)] public float baseCritMultiplier=1.5f; 
    public static DamageType ToType(SkillElement element)
    {
        switch(element)
        {
            case SkillElement.Physical:return DamageType.Physical;
            case SkillElement.Fire:return DamageType.Fire;
            case SkillElement.Frost:return DamageType.Frost;
            case SkillElement.Lightning:return DamageType.Lightning;
            case SkillElement.Poison:return DamageType.Poison;
            case SkillElement.Holy:return DamageType.Holy;
            case SkillElement.Shadow:return DamageType.Shadow;
            default:return DamageType.Magic;
        }
    }

    public override string Describe(float value) => $"{operation} {value:0.##} ({target})"+(operation==GenericSkillOperation.Damage?" "+element:"")+
        "\nScaling: "+(scaling?.Describe()??"none");
    public override bool CanExecute(SkillCastContext c, float value)
    {
        if (!base.CanExecute(c, value)) return false;
        bool enemy = target == GenericSkillTarget.EnemyCircleCaster || target == GenericSkillTarget.EnemyCircleCursor || target == GenericSkillTarget.EnemyForward;
        return (operation == GenericSkillOperation.Damage) == enemy &&
            SkillCatalog.Finite(value + (scaling?.Value(c.Stats.GetTotalStats()) ?? 0)) &&
            (target != GenericSkillTarget.EnemyCircleCursor && target != GenericSkillTarget.PartyCircleCursor || c.Visible(c.Point));
    }

    public override void Execute(SkillCastContext c, float value)
    {
        if (!CanExecute(c, value)) return;
        float amount = Mathf.Clamp(value + (scaling?.Value(c.Stats.GetTotalStats()) ?? 0), 0, 100000);
        if (operation == GenericSkillOperation.Damage)
        {
            DamageType type = ToType(element);
            amount=Mathf.Clamp((amount + value*(type==DamageType.Physical?c.Stats.PhysicalPower.Value:c.Stats.MagicPower.Value)/100f)
                *Mathf.Max(0,1+c.Stats.CombatModifier(SkillModifierKind.SkillDamagePercent)/100f),0,100000);
            bool crit=canCrit&&UnityEngine.Random.value*100<Mathf.Clamp(baseCritChance+c.Stats.CriticalChance.Value,0,100);
            if(crit)amount=Mathf.Clamp(amount*Mathf.Clamp(baseCritMultiplier+c.Stats.CriticalDamage.Value/100f,1,100),0,100000);
            Vector2 center = target == GenericSkillTarget.EnemyCircleCursor ? c.Point : c.Origin;
            float radius = target == GenericSkillTarget.EnemyForward ? Mathf.Clamp(c.Tier.range,.1f,100f) : Mathf.Clamp(c.Tier.radius,.1f,100f);
            var results = new List<(IDamageable damageable, float distance, int instance)>();
            var seen = new HashSet<IDamageable>();
            foreach (var collider in Physics2D.OverlapCircleAll(center, radius, c.Book.TargetLayers))
            {
                if (!CombatHitRules2D.TryTarget(collider, c.Caster, out var damageable) || seen.Contains(damageable)) continue;
                var component = damageable as Component;
                if (component == null) continue;
                Vector2 pos = collider.ClosestPoint(center);
                if (target == GenericSkillTarget.EnemyForward &&
                    Vector2.Angle(c.Direction, pos - c.Origin) > forwardAngle * .5f) continue;
                if (!c.Visible(pos)) continue;
                seen.Add(damageable);
                results.Add((damageable, (pos - center).sqrMagnitude, component.GetInstanceID()));
            }
            results.Sort((a,b) => { int cmp = a.distance.CompareTo(b.distance); return cmp == 0 ? a.instance.CompareTo(b.instance) : cmp; });
            for (int i = 0; i < Mathf.Min(c.Tier.maxTargets, results.Count); i++)
                if (!results[i].damageable.IsDead && amount > 0)
                {
                    var hit=new DamageInfo(amount,type,c.Caster,crit);
                    var component=results[i].damageable as Component;
                    if(component!=null && SkillCatalog.Finite(knockback))
                        hit.knockback=((Vector2)component.transform.position-c.Origin).normalized*Mathf.Clamp(knockback,0,30);
                    results[i].damageable.TakeDamage(hit);
                }
            return;
        }
        if (operation == GenericSkillOperation.Heal)
            amount = (amount + value*c.Stats.HealingPower.Value/100f) * Mathf.Max(0, 1 + c.Stats.CombatModifier(SkillModifierKind.SkillHealingPercent) / 100f);
        int rounded = Mathf.RoundToInt(Mathf.Clamp(amount, 0, 100000));
        if (rounded <= 0) return;
        if (target == GenericSkillTarget.Self) { Apply(c.Stats, rounded); return; }
        var manager = NetworkManager.Singleton;
        if (manager == null) return;
        Vector2 origin = target == GenericSkillTarget.PartyCircleCursor ? c.Point : c.Origin;
        var allies = new List<PlayerStats>();
        foreach (var client in manager.ConnectedClientsList)
        {
            var stats = client.PlayerObject != null ? client.PlayerObject.GetComponent<PlayerStats>() : null;
            if (stats == null || !stats.IsSpawned || !stats.IsAlive || !stats.IsInitialized.Value ||
                Vector2.Distance(origin, stats.transform.position) > Mathf.Clamp(c.Tier.radius,.1f,100f) || !c.Visible(stats.transform.position)) continue;
            allies.Add(stats);
        }
        allies.Sort((a,b)=>((Vector2)a.transform.position-origin).sqrMagnitude.CompareTo(((Vector2)b.transform.position-origin).sqrMagnitude));
        for (int i = 0; i < Mathf.Min(c.Tier.maxTargets, allies.Count); i++) Apply(allies[i], rounded);
    }

    private void Apply(PlayerStats stats, int amount)
    {
        if (operation == GenericSkillOperation.Heal) stats.Heal(amount);
        if (operation == GenericSkillOperation.RestoreStamina) stats.RestoreStamina(amount);
        if (operation == GenericSkillOperation.RestoreMana)
        {
            var book = stats.GetComponent<PlayerSkillBook>();
            int cap = book != null && book.Ready ? book.UsableManaMax : stats.MaxMana.Value;
            int missing = Mathf.Max(0, cap - stats.CurrentMana.Value);
            if (missing > 0) stats.RestoreMana(Mathf.Min(missing, amount));
        }
    }
}
