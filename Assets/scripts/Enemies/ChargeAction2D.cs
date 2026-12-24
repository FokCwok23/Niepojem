using UnityEngine;

/// <summary>
/// Windup -> Charge (locked direction, speed curve) -> Stun (hit a wall) or Recover (hit player / missed).
/// Animator bools: IsWindingUp, IsCharging, IsStunned.
/// </summary>
public class ChargeAction2D : MobAction2D
{
    private enum Phase { Windup = 1, Charge = 2, Stun = 3, Recover = 4 }
    private static readonly string[] anims = { "IsWindingUp", "IsCharging", "IsStunned", null };

    [Header("Detection")]
    [SerializeField] private float detectRadius = 6f;
    [SerializeField] private float minChargeDistance = 1.5f;
    [SerializeField] private float maxHeightDiff = 1.5f;
    [SerializeField] private bool checkLineOfSight = false;

    [Header("Windup")]
    [SerializeField] private float windupTime = 0.8f;
    [SerializeField] private float windupRandomness = 0.2f;

    [Header("Charge")]
    [SerializeField] private float chargeSpeed = 8f;
    [Tooltip("Speed multiplier (Y) over charge progress (X: 0 = start, 1 = end).")]
    [SerializeField] private AnimationCurve speedProfile = new AnimationCurve(
        new Keyframe(0f, 0.25f), new Keyframe(0.12f, 1f),
        new Keyframe(0.55f, 1f), new Keyframe(1f, 0.15f));
    [SerializeField] private float maxChargeDistance = 10f;
    [SerializeField] private float overshoot = 1.3f;

    [Header("After charge")]
    [SerializeField] private float stunTime = 1.5f;
    [SerializeField] private float recoverTime = 1.0f;
    [SerializeField] private float decelerationTime = 0.4f;

    [Header("Damage")]
    [SerializeField] private float damage = 20f;
    [SerializeField] private DamageType damageType = DamageType.Physical;

    private Phase phase;
    private Transform target;
    private float timer;
    private float chargeDirX, chargeDist, traveled;
    private bool hasHit;

    public override string[] PhaseAnimBools => anims;
    public override bool ShakeInPhase(int p) => p == (int)Phase.Windup;
    public override bool SuppressContactDamage => phase == Phase.Charge;

    public override bool CanStart()
    {
        target = mob.FindNearestPlayer(detectRadius);
        if (target == null) return false;
        if (Mathf.Abs(target.position.y - rb.position.y) > maxHeightDiff) return false;
        if (mob.HorizontalDistance(target.position) < minChargeDistance) return false;
        if (checkLineOfSight && !mob.HasLineOfSight(target)) return false;
        return true;
    }

    public override void OnBegin()
    {
        mob.SetWalking(false);
        mob.StopHorizontal();
        mob.FaceTowards(target.position);
        timer = windupTime + Random.Range(-windupRandomness, windupRandomness);
        SetPhaseLocal(Phase.Windup);
    }

    public override void OnUpdate()
    {
        switch (phase)
        {
            case Phase.Windup:
                if (target == null) { Finish(); return; }   // target left / died
                mob.FaceTowards(target.position);
                timer -= Time.deltaTime;
                if (timer <= 0f) EnterCharge();
                break;

            case Phase.Stun:
            case Phase.Recover:
                float vx = Mathf.MoveTowards(rb.linearVelocity.x, 0f,
                    (chargeSpeed / Mathf.Max(decelerationTime, 0.01f)) * Time.deltaTime);
                rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
                timer -= Time.deltaTime;
                if (timer <= 0f) Finish();
                break;
        }
    }

    public override void OnFixedUpdate()
    {
        if (phase != Phase.Charge) return;

        float progress = Mathf.Clamp01(traveled / Mathf.Max(chargeDist, 0.01f));
        float speed = chargeSpeed * Mathf.Max(speedProfile.Evaluate(progress), 0.05f);
        rb.linearVelocity = new Vector2(chargeDirX * speed, rb.linearVelocity.y);

        traveled += speed * Time.fixedDeltaTime;
        if (traveled >= chargeDist) EnterRest(Phase.Recover, recoverTime);
    }

    public override void OnMobCollisionEnter(Collision2D col)
    {
        if (phase != Phase.Charge) return;

        // Ignore the ground (all contact normals pointing up)
        bool isGround = true;
        foreach (var c in col.contacts)
            if (c.normal.y < 0.5f) { isGround = false; break; }
        if (isGround) return;

        if (col.collider.CompareTag("Player"))
        {
            if (!hasHit)
            {
                hasHit = true;
                var dmg = col.collider.GetComponentInParent<IDamageable>();
                if (dmg != null) dmg.TakeDamage(mob.CreateAttackDamage(damage, damageType));
            }
            EnterRest(Phase.Recover, recoverTime);
        }
        else
        {
            mob.StopHorizontal();
            EnterRest(Phase.Stun, stunTime);
        }
    }

    public override void OnEnd() => phase = 0;

    private void EnterCharge()
    {
        // Direction locked ONCE here; the boar does not track the player afterwards
        float dx = target.position.x - rb.position.x;
        chargeDirX = Mathf.Sign(dx);
        chargeDist = Mathf.Min(Mathf.Abs(dx) * overshoot, maxChargeDistance);
        traveled = 0f;
        hasHit = false;
        SetPhaseLocal(Phase.Charge);
    }

    private void EnterRest(Phase p, float time)
    {
        timer = time;
        SetPhaseLocal(p);
    }

    private void SetPhaseLocal(Phase p)
    {
        phase = p;
        SetPhase((int)p);
    }

    public override void DrawGizmos()
    {
        Vector2 pos = mob.Pos;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(pos, detectRadius);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(pos, minChargeDistance);
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.75f);
        Gizmos.DrawLine(new Vector3(pos.x - 1.5f, pos.y + maxHeightDiff), new Vector3(pos.x + 1.5f, pos.y + maxHeightDiff));
        Gizmos.DrawLine(new Vector3(pos.x - 1.5f, pos.y - maxHeightDiff), new Vector3(pos.x + 1.5f, pos.y - maxHeightDiff));

        if (Application.isPlaying && phase == Phase.Charge)
        {
            Gizmos.color = new Color(1f, 0.2f, 0.2f);
            Gizmos.DrawLine(pos, pos + Vector2.right * (chargeDirX * Mathf.Max(chargeDist - traveled, 0f)));
        }
    }
}
