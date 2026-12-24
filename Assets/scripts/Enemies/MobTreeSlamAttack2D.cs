using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Melee attack for the tree mob: wind-up (shaking) -> strike (damage once) -> recovery.
/// Drop it on the same GameObject as Mob2D. Add it to the MobAttackPattern2D steps
/// if you want a custom order; otherwise it runs by priority + cooldown.
///
/// Animator bools (set automatically by Mob2D on every client):
///   phase 1 -> windupBool    (default "IsWindup")
///   phase 2 -> attackBool    (default "IsAttacking")
///   phase 3 -> recoveryBool  (default "" = no animation, mob just stands still)
/// Make the Attack clip transition: Any/Idle --IsAttacking--> Attack (bool true).
/// If the GIF is one single clip, set windupBool to "" and use only attackBool,
/// and tune windupTime so the hit lands on the right frame (see hitDelay).
/// </summary>
public class MobTreeSlamAttack2D : MobAction2D
{
    [Header("Targeting")]
    [Tooltip("Horizontal distance at which the mob starts the attack.")]
    [SerializeField] private float startRange = 2.2f;
    [Tooltip("Max vertical difference between mob and player.")]
    [SerializeField] private float maxVerticalDiff = 2.5f;
    [SerializeField] private bool requireLineOfSight = false;

    [Header("Timing (seconds)")]
    [Tooltip("Telegraph before the strike. Mob stands still and shakes.")]
    [SerializeField] private float windupTime = 0.6f;
    [Tooltip("Length of the attack animation (phase 2). Damage is applied hitDelay after it starts.")]
    [SerializeField] private float strikeTime = 0.5f;
    [Tooltip("When inside the strike phase the damage is dealt (match to the hit frame of the clip).")]
    [SerializeField] private float hitDelay = 0.15f;
    [Tooltip("Stand-still time after the strike.")]
    [SerializeField] private float recoveryTime = 0.4f;
    [Tooltip("Keep tracking the player's side during wind-up.")]
    [SerializeField] private bool trackTargetDuringWindup = true;

    [Header("Damage")]
    [SerializeField] private float damage = 20f;
    [SerializeField] private DamageType damageType = DamageType.Physical;

    [Header("Hit Box (relative to the mob, mirrored by facing)")]
    [SerializeField] private Vector2 hitBoxOffset = new Vector2(1.3f, 0.2f);
    [SerializeField] private Vector2 hitBoxSize = new Vector2(2.2f, 2.0f);
    [SerializeField] private bool hitOnlyTag = true;

    [Header("Animator bools")]
    [SerializeField] private string windupBool = "IsWindup";
    [SerializeField] private string attackBool = "IsAttacking";
    [SerializeField] private string recoveryBool = "";

    private string[] phaseBools;
    private Transform target;
    private float timer;
    private int phase;
    private bool hitDone;
    private readonly HashSet<int> hitKeys = new HashSet<int>();

    // phase 1 = windup, 2 = strike, 3 = recovery
    public override string[] PhaseAnimBools =>
        phaseBools ??= new[] { windupBool, attackBool, recoveryBool };

    public override bool ShakeInPhase(int p) => p == 1;

    // Damage is dealt by this action only (also avoids touch damage during the slam)
    public override bool SuppressContactDamage => true;

    public override bool CanStart()
    {
        if (mob == null) return false;

        target = mob.FindNearestPlayer(startRange, t =>
            Mathf.Abs(t.position.y - mob.Pos.y) <= maxVerticalDiff &&
            (!requireLineOfSight || mob.HasLineOfSight(t)));

        return target != null;
    }

    public override void OnBegin()
    {
        mob.StopHorizontal();
        mob.SetWalking(false);
        if (target != null) mob.FaceTowards(target.position);

        hitDone = false;
        hitKeys.Clear();
        EnterPhase(1, windupTime);
    }

    public override void OnUpdate()
    {
        // Keep the mob planted
        mob.StopHorizontal();

        timer -= Time.deltaTime;

        switch (phase)
        {
            case 1: // wind-up
                if (trackTargetDuringWindup && target != null)
                    mob.FaceTowards(target.position);
                if (timer <= 0f) EnterPhase(2, strikeTime);
                break;

            case 2: // strike
                if (!hitDone && strikeTime - timer >= hitDelay)
                {
                    hitDone = true;
                    DealDamage();
                }
                if (timer <= 0f)
                {
                    if (!hitDone) { hitDone = true; DealDamage(); }
                    EnterPhase(3, recoveryTime);
                }
                break;

            case 3: // recovery
                if (timer <= 0f) Finish();
                break;
        }
    }

    public override void OnEnd()
    {
        phase = 0;
        target = null;
        mob.StopHorizontal();
    }

    private void EnterPhase(int p, float duration)
    {
        phase = p;
        timer = duration;
        SetPhase(p);
    }

    private Vector2 HitCenter()
    {
    // W grze: kierunek wg faktycznego obrotu moba.
    // W edytorze: sprite jest bazowo zwrócony w lewo.
    float dir = Application.isPlaying ? (mob.FacingRight ? 1f : -1f) : -1f;

    var c = mob.GetComponent<Collider2D>();
    Vector2 origin = c != null ? (Vector2)c.bounds.center : mob.Pos;

    return origin + new Vector2(Mathf.Abs(hitBoxOffset.x) * dir, hitBoxOffset.y);
    }

    private void DealDamage()
    {
        var hits = Physics2D.OverlapBoxAll(HitCenter(), hitBoxSize, 0f);
        foreach (var h in hits)
        {
            if (hitOnlyTag && !h.CompareTag("Player")) continue;

            int key = h.transform.root.GetInstanceID();
            if (!hitKeys.Add(key)) continue; // one hit per target

            var dmg = h.GetComponentInParent<IDamageable>();
            if (dmg == null || ReferenceEquals(dmg, mob)) continue;

            dmg.TakeDamage(mob.CreateAttackDamage(damage, damageType));
        }
    }

    public override void DrawGizmos()
    {
        if (mob == null) return;

        // Start range
        Gizmos.color = new Color(1f, 0.6f, 0f);
        Vector2 p = mob.Pos;
        Gizmos.DrawLine(new Vector3(p.x - startRange, p.y + 0.6f, 0f),
                        new Vector3(p.x + startRange, p.y + 0.6f, 0f));

        // Hit box
        Gizmos.color = Color.red;
        Gizmos.DrawWireCube(HitCenter(), hitBoxSize);
    }
}
