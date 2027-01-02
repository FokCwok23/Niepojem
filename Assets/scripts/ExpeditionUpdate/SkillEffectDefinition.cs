using UnityEngine;

// Derive a reusable ScriptableObject effect for complex skills. Effects run on host only.
// Never trust the client with amount, targets, prefabs, status or damage.
public abstract class SkillEffectDefinition : ScriptableObject
{
    public virtual bool CanExecute(SkillCastContext context, float value) =>
        context != null && context.Book != null && context.Book.IsServer && SkillCatalog.Finite(value) && value >= 0;
    public virtual string Describe(float value) => name + ": " + value.ToString("0.##");
    public abstract void Execute(SkillCastContext context, float value);
}

public sealed class SkillCastContext
{
    public readonly PlayerSkillBook Book;
    public readonly SkillDefinition Skill;
    public readonly SkillTierDefinition Tier;
    public readonly Vector2 Direction;
    public readonly Vector2 Point;
    public GameObject Caster => Book.gameObject;
    public PlayerStats Stats => Book.Stats;
    public Vector2 Origin => Book.transform.position;

    public SkillCastContext(PlayerSkillBook book, SkillDefinition skill, SkillTierDefinition tier, Vector2 direction, Vector2 point)
    { Book = book; Skill = skill; Tier = tier; Direction = direction; Point = point; }

    public bool Visible(Vector2 point)
    {
        if (!Tier.requiresLineOfSight) return true;
        Vector2 direction = point - Origin;
        float distance = direction.magnitude;
        if (distance <= .001f) return true;
        foreach (var hit in Physics2D.RaycastAll(Origin, direction / distance, distance, Book.TerrainLayers))
            if (CombatHitRules2D.IsTerrain(hit.collider, Book.TerrainLayers)) return false;
        return true;
    }
}
