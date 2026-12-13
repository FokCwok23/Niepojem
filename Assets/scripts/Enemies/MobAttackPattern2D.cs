using System;
using System.Collections.Generic;
using UnityEngine;

public enum AttackPatternMode
{
    /// <summary>Steps run in list order, looping. A step that cannot start is skipped after stepWaitTimeout.</summary>
    Sequence,
    /// <summary>Each time, picks randomly (by weight) among steps that can start right now.</summary>
    Random
}

[Serializable]
public class AttackPatternStep
{
    public MobAction2D action;
    [Tooltip("Random mode only: relative chance of being picked.")]
    [Min(0f)] public float weight = 1f;
    [Tooltip("Pause after this step finishes, before the next one may start.")]
    [Min(0f)] public float pauseAfter = 1f;
}

/// <summary>
/// The custom attack pattern of one mob. Every Mob2D has one (it can be left empty).
/// Actions listed here are controlled by the pattern (their own cooldown is ignored,
/// use pauseAfter instead). Actions NOT listed keep running by priority + cooldown.
/// Pattern runs only while a player is within aggroRadius; losing aggro resets the sequence.
/// </summary>
public class MobAttackPattern2D : MonoBehaviour
{
    [SerializeField] private AttackPatternMode mode = AttackPatternMode.Sequence;
    [SerializeField] private float aggroRadius = 8f;
    [Tooltip("Pause before the first attack after a player enters aggro range.")]
    [SerializeField] private float initialDelay = 0.5f;
    [Tooltip("Sequence mode: skip a step that cannot start for this long (e.g. player out of its range).")]
    [SerializeField] private float stepWaitTimeout = 2f;
    [SerializeField] private List<AttackPatternStep> steps = new List<AttackPatternStep>();

    private Mob2D mob;
    private int index;
    private float pauseTimer;
    private float waitTimer;
    private bool wasAggro;
    private AttackPatternStep current;
    private readonly List<AttackPatternStep> pool = new List<AttackPatternStep>();

    internal void Init(Mob2D owner)
    {
        mob = owner;
        pauseTimer = initialDelay;
    }

    public bool Contains(MobAction2D a)
    {
        foreach (var s in steps)
            if (s.action == a) return true;
        return false;
    }

    internal void Tick(float dt)
    {
        if (pauseTimer > 0f) pauseTimer -= dt;
    }

    /// <summary>Returns the action that should start now, or null.</summary>
    internal MobAction2D PickNext()
    {
        current = null;
        if (steps.Count == 0) return null;

        if (mob.FindNearestPlayer(aggroRadius) == null)
        {
            if (wasAggro)
            {
                wasAggro = false;
                index = 0;
                waitTimer = 0f;
                pauseTimer = initialDelay;
            }
            return null;
        }

        wasAggro = true;
        if (pauseTimer > 0f) return null;

        return mode == AttackPatternMode.Sequence ? PickSequence() : PickRandom();
    }

    internal void OnActionFinished(MobAction2D a)
    {
        if (current == null || current.action != a) return;

        pauseTimer = current.pauseAfter;
        if (mode == AttackPatternMode.Sequence)
            index = (index + 1) % steps.Count;
        current = null;
    }

    private MobAction2D PickSequence()
    {
        if (index >= steps.Count) index = 0;
        var step = steps[index];

        if (step.action == null)
        {
            index = (index + 1) % steps.Count;
            return null;
        }

        if (step.action.CanStart())
        {
            waitTimer = 0f;
            current = step;
            return step.action;
        }

        waitTimer += Time.deltaTime;
        if (waitTimer >= stepWaitTimeout)
        {
            waitTimer = 0f;
            index = (index + 1) % steps.Count;
        }
        return null;
    }

    private MobAction2D PickRandom()
    {
        pool.Clear();
        float total = 0f;

        foreach (var s in steps)
        {
            if (s.action == null || s.weight <= 0f || !s.action.CanStart()) continue;
            pool.Add(s);
            total += s.weight;
        }
        if (pool.Count == 0) return null;

        float roll = UnityEngine.Random.value * total;
        AttackPatternStep chosen = pool[pool.Count - 1];
        foreach (var s in pool)
        {
            roll -= s.weight;
            if (roll <= 0f) { chosen = s; break; }
        }

        chosen.action.CanStart(); // refresh the action's internal target after the other checks
        current = chosen;
        return chosen.action;
    }
}
