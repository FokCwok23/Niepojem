using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// EXAMPLE of an additional attack: short-range swipe in front of the mob.
/// Windup -> instant hit (overlap circle in front) -> Recover.
/// Animator bools: IsSwipeWindup, IsSwipeRecover.
/// Give it a higher Priority than ChargeAction2D so it wins at close range.
/// </summary>
public class MeleeSwipeAction2D : MobAction2D
{
    private enum Phase { Windup = 1, Recover = 2 }
    private static readonly string[] anims = { "IsSwipeWindup", "IsSwipeRecover" };

    [Header("Trigger")]
    [SerializeField] private float triggerRange = 1.6f;
    [SerializeField] private float maxHeightDiff = 1.2f;

    [Header("Timing")]
    [SerializeField] private float windupTime = 0.35f;
    [SerializeField] private float recoverTime = 0.5f;

    [Header("Hit")]
    [SerializeField] private float hitOffset = 1.0f;
    [SerializeField] private float hitRadius = 0.9f;
    [SerializeField] private float damage = 15f;
    [SerializeField] private DamageType damageType = DamageType.Physical;

    private Phase phase;
    private Transform target;
    private float timer;

    public override string[] PhaseAnimBools => anims;
    public override bool ShakeInPhase(int p) => p == (int)Phase.Windup;

    public override bool CanStart()
    {
        target = mob.FindNearestPlayer(triggerRange,
            t => Mathf.Abs(t.position.y - rb.position.y) <= maxHeightDiff);
        return target != null;
    }

    public override void OnBegin()
    {
        mob.SetWalking(false);
        mob.StopHorizontal();
        mob.FaceTowards(target.position);
        timer = windupTime;
        phase = Phase.Windup;
        SetPhase((int)phase);
    }

    public override void OnUpdate()
    {
        timer -= Time.deltaTime;
        if (timer > 0f) return;

        if (phase == Phase.Windup)
        {
            Strike();
            timer = recoverTime;
            phase = Phase.Recover;
            SetPhase((int)phase);
        }
        else
        {
            Finish();
        }
    }

    private void Strike()
    {
        Vector2 center = rb.position + Vector2.right * ((mob.FacingRight ? 1f : -1f) * hitOffset);
        var hitOnce = new HashSet<IDamageable>();

        foreach (var c in Physics2D.OverlapCircleAll(center, hitRadius))
        {
            if (!c.CompareTag("Player")) continue;
            var dmg = c.GetComponentInParent<IDamageable>();
            if (dmg != null && hitOnce.Add(dmg))
                dmg.TakeDamage(mob.CreateAttackDamage(damage, damageType));
        }
    }

    public override void DrawGizmos()
    {
        Vector2 pos = mob.Pos;
        Gizmos.color = new Color(1f, 0.3f, 0.3f);
        Gizmos.DrawWireSphere(pos, triggerRange);
        float facing = Application.isPlaying ? (mob.FacingRight ? 1f : -1f) : 1f;
        Gizmos.DrawWireSphere(pos + Vector2.right * (facing * hitOffset), hitRadius);
    }
}
