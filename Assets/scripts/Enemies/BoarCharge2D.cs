using Unity.Netcode;
using UnityEngine;
 
/// <summary>
/// Charging boar enemy (2D side-view, Netcode for GameObjects).
/// All logic runs on the server only. Clients just see the synced transform,
/// the facing direction and the wind-up shake.
///
/// Required on the same GameObject: NetworkObject, NetworkTransform,
/// Rigidbody2D, Collider2D.
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class BoarCharge2D : NetworkBehaviour
{
    private enum State { Idle, Windup, Charge, Stun, Recover }
 
    [Header("Targeting")]
    [SerializeField] private LayerMask obstacleMask;        // walls, crates (do NOT include players)
 
    [Header("Detection")]
    [SerializeField] private float detectRadius = 6f;       // Unity units, not pixels
    [SerializeField] private float minChargeDistance = 1.5f;
 
    [Header("Windup")]
    [SerializeField] private float windupTime = 0.8f;
    [SerializeField] private float windupRandomness = 0.2f;
    [SerializeField] private float shakeAmount = 0.03f;
    [Tooltip("Child object with the SpriteRenderer (used for shake and flipping).")]
    [SerializeField] private Transform visual;
 
    [Header("Charge")]
    [SerializeField] private float chargeSpeed = 8f;
    [Tooltip("Speed multiplier (Y) over charge progress (X: 0 = start, 1 = end of dash). " +
             "Default: fast burst, short peak, then slowing down.")]
    [SerializeField] private AnimationCurve speedProfile = new AnimationCurve(
        new Keyframe(0f, 0.25f),
        new Keyframe(0.12f, 1f),
        new Keyframe(0.55f, 1f),
        new Keyframe(1f, 0.15f));
    [SerializeField] private float maxChargeDistance = 10f;
    [SerializeField] private float overshoot = 1.3f;        // x distance to target at charge start
    [SerializeField] private float chargeCooldown = 3f;
 
    [Header("After charge")]
    [SerializeField] private float stunTime = 1.5f;         // hit a wall
    [SerializeField] private float recoverTime = 1.0f;      // missed or hit the player
    [SerializeField] private float decelerationTime = 0.4f;
 
    [Header("Damage")]
    [SerializeField] private float damage = 20f;
    [SerializeField] private DamageType damageType = DamageType.Physical;
 
    [Header("Optional")]
    [Tooltip("Animator bool parameters (set on every client): IsAggro, IsWindingUp, IsCharging, IsStunned.")]
    [SerializeField] private Animator animator;
 
    // Synced to clients (server writes, everyone reads)
    private readonly NetworkVariable<bool> facingRight = new NetworkVariable<bool>(true);
    private readonly NetworkVariable<bool> isWindingUp = new NetworkVariable<bool>(false);
    private readonly NetworkVariable<bool> isCharging = new NetworkVariable<bool>(false);
    private readonly NetworkVariable<bool> isStunned = new NetworkVariable<bool>(false);
    // True while the boar is hunting a target: from the start of Windup until the dash ends
    private readonly NetworkVariable<bool> isAggro = new NetworkVariable<bool>(false);
 
    public bool IsAggro => isAggro.Value;
    public bool IsCharging => isCharging.Value;
 
    private Rigidbody2D rb;
    private State state = State.Idle;
    private Transform target;
    private float timer;
    private float cooldownTimer;
    private float chargeDirX;
    private float chargeDist;
    private float traveled;
    private float currentSpeed;
    private bool hasHit;
    private Vector3 visualBasePos;
    private bool visualIsRoot;      // true when no child sprite is assigned
 
    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
 
        if (visual == null) visual = transform;
        visualIsRoot = visual == transform;
        visualBasePos = visual.localPosition;
    }
 
    public override void OnNetworkSpawn()
    {
        // Clients do not simulate physics; NetworkTransform moves the boar for them.
        if (!IsServer)
            rb.simulated = false;
    }
 
    private void Update()
    {
        // Runs on everyone: visuals only
        UpdateVisuals();
 
        if (!IsServer || !IsSpawned) return;
 
        if (cooldownTimer > 0f) cooldownTimer -= Time.deltaTime;
 
        switch (state)
        {
            case State.Idle:    UpdateIdle();   break;
            case State.Windup:  UpdateWindup(); break;
            case State.Stun:
            case State.Recover: UpdateRest();   break;
        }
    }
 
    private void FixedUpdate()
    {
        if (!IsServer || !IsSpawned) return;
 
        if (state == State.Charge)
            FixedUpdateCharge();
    }
 
    // ---------- VISUALS (all machines) ----------
    private void UpdateVisuals()
    {
        // Animator driven by synced state, so every client sees the same animations
        if (animator != null)
        {
            animator.SetBool("IsAggro", isAggro.Value);
            animator.SetBool("IsWindingUp", isWindingUp.Value);
            animator.SetBool("IsCharging", isCharging.Value);
            animator.SetBool("IsStunned", isStunned.Value);
        }
 
        // Never move the physics root: shake only works with a separate child sprite
        if (visualIsRoot) return;
 
        // Shake during windup = telegraph for the player
        if (isWindingUp.Value)
            visual.localPosition = visualBasePos + (Vector3)(Random.insideUnitCircle * shakeAmount);
        else
            visual.localPosition = visualBasePos;
    }
 
    // Flip runs AFTER the Animator, so animation clips that key the scale cannot override it
    private void LateUpdate()
    {
        Vector3 s = visual.localScale;
        // The base sprite faces LEFT, so it is flipped only when the boar looks right
        s.x = Mathf.Abs(s.x) * (facingRight.Value ? -1f : 1f);
        visual.localScale = s;
    }
 
    // ---------- IDLE ----------
    private void UpdateIdle()
    {
        if (cooldownTimer > 0f) return;
 
        target = FindNearestPlayer();
        if (target == null) return;
 
        float dist = HorizontalDistance(target.position);
        if (dist < minChargeDistance) return;
        if (!HasLineOfSight(target)) return;
 
        EnterWindup();
    }
 
    // ---------- WINDUP ----------
    private void EnterWindup()
    {
        state = State.Windup;
        timer = windupTime + Random.Range(-windupRandomness, windupRandomness);
        isWindingUp.Value = true;
        isAggro.Value = true;
        FaceTowards(target.position);
    }
 
    private void UpdateWindup()
    {
        // Target left or died: give up
        if (target == null)
        {
            isWindingUp.Value = false;
            isAggro.Value = false;
            state = State.Idle;
            return;
        }
 
        // Turn towards the target ONLY here
        FaceTowards(target.position);
 
        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            isWindingUp.Value = false;
            EnterCharge();
        }
    }
 
    // ---------- CHARGE ----------
    private void EnterCharge()
    {
        // Direction is locked ONCE here, the boar does not track the player afterwards
        float dx = target.position.x - rb.position.x;
 
        chargeDirX = Mathf.Sign(dx);
        chargeDist = Mathf.Min(Mathf.Abs(dx) * overshoot, maxChargeDistance);
 
        traveled = 0f;
        currentSpeed = 0f;
        hasHit = false;
        state = State.Charge;
        isCharging.Value = true;
    }
 
    private void FixedUpdateCharge()
    {
        float progress = Mathf.Clamp01(traveled / Mathf.Max(chargeDist, 0.01f));
        // Floor keeps the boar from stalling before the dash distance is reached
        currentSpeed = chargeSpeed * Mathf.Max(speedProfile.Evaluate(progress), 0.05f);
 
        // Keep vertical velocity so gravity still works (older Unity: rb.velocity)
        rb.linearVelocity = new Vector2(chargeDirX * currentSpeed, rb.linearVelocity.y);
 
        traveled += currentSpeed * Time.fixedDeltaTime;
        if (traveled >= chargeDist)
            EnterRecover(recoverTime);
    }
 
    private void OnCollisionEnter2D(Collision2D col)
    {
        if (!IsServer || state != State.Charge) return;
 
        // Ignore the ground (all contact normals pointing up)
        bool isGround = true;
        foreach (var c in col.contacts)
        {
            if (c.normal.y < 0.5f) { isGround = false; break; }
        }
        if (isGround) return;
 
        if (col.collider.CompareTag("Player"))
        {
            if (!hasHit)
            {
                hasHit = true;
                HitPlayer(col.collider);
            }
            EnterRecover(recoverTime);
        }
        else
        {
            EnterStun();
        }
    }
 
    private void HitPlayer(Collider2D playerCol)
    {
        // Works even if the collider is on a child and the receiver is on the root
        IDamageable damageable = playerCol.GetComponentInParent<IDamageable>();
        if (damageable == null) return;
 
        // If DamageInfo takes an int, change to: new DamageInfo((int)damage, damageType)
        damageable.TakeDamage(new DamageInfo(damage, damageType));
    }
 
    // ---------- STUN / RECOVER ----------
    private void EnterStun()
    {
        state = State.Stun;
        timer = stunTime;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        isCharging.Value = false;
        isAggro.Value = false;
        isStunned.Value = true;
    }
 
    private void EnterRecover(float time)
    {
        state = State.Recover;
        timer = time;
        cooldownTimer = chargeCooldown;
        isCharging.Value = false;
        isAggro.Value = false;
    }
 
    private void UpdateRest()
    {
        // Smooth slow-down on the horizontal axis
        float vx = Mathf.MoveTowards(
            rb.linearVelocity.x,
            0f,
            (chargeSpeed / Mathf.Max(decelerationTime, 0.01f)) * Time.deltaTime);
        rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
 
        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            if (state == State.Stun) cooldownTimer = chargeCooldown;
            isStunned.Value = false;
            state = State.Idle;
        }
    }
 
    // ---------- HELPERS ----------
    private Transform FindNearestPlayer()
    {
        Transform best = null;
        float bestDist = detectRadius;
 
        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;
 
            Transform t = client.PlayerObject.transform;
            float d = HorizontalDistance(t.position);
            if (d <= bestDist)
            {
                bestDist = d;
                best = t;
            }
        }
        return best;
    }
 
    private float HorizontalDistance(Vector3 p)
    {
        return Mathf.Abs(p.x - rb.position.x);
    }
 
    private bool HasLineOfSight(Transform t)
    {
        return !Physics2D.Linecast(rb.position, t.position, obstacleMask);
    }
 
    private void FaceTowards(Vector3 pos)
    {
        float dir = pos.x - transform.position.x;
        if (Mathf.Abs(dir) < 0.01f) return;
        facingRight.Value = dir > 0f;
    }
 
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectRadius);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, minChargeDistance);
    }
}
 