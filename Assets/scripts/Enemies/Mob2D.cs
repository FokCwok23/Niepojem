using System;
using System.Linq;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Generic 2D side-view mob (Netcode for GameObjects). Server-authoritative.
/// Handles: patrol, contact damage, facing, visuals/animator sync, and dispatching
/// MobAction2D components (attacks, jumps...) found on the same GameObject.
///
/// To add a new behaviour: write a new MobAction2D subclass and drop it on the prefab.
/// Actions with higher Priority are evaluated first; the first one whose CanStart()
/// is true (and off cooldown) runs. If none, the mob patrols.
///
/// Required on the GameObject: NetworkObject, NetworkTransform, Rigidbody2D, Collider2D.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(MobAttackPattern2D))]
public class Mob2D : NetworkBehaviour, IDamageable
{
    [Header("Environment")]
    [SerializeField] private LayerMask obstacleMask;      // walls, crates, ledges (NOT players)
    [SerializeField] private LayerMask groundMask;
    [SerializeField] private float groundCheckDistance = 0.25f;

    [Header("Patrol")]
    [SerializeField] private float walkSpeed = 1.5f;
    [SerializeField] private float patrolRange = 4f;
    [SerializeField] private float patrolPause = 2f;

    [Header("Health")]
    [SerializeField] private float maxHp = 50f;
    [Tooltip("Seconds between death and Despawn (time for the death animation). Animator bool: IsDead.")]
    [SerializeField] private float despawnDelay = 2f;

    [Header("Jump (built-in, every mob has it)")]
    [Tooltip("Used to hop over low obstacles while patrolling; actions can call TryJump() too.")]
    [SerializeField] private float jumpVelocity = 6.5f;
    [SerializeField] private float jumpCooldown = 1f;
    [SerializeField] private float obstacleCheckDistance = 0.4f;
    [SerializeField] private float ceilingCheckHeight = 1.5f;

    [Header("Contact Damage")]
    [SerializeField] private float contactDamage = 10f;
    [SerializeField] private float contactDamageInterval = 1f;
    [SerializeField] private DamageType contactDamageType = DamageType.Physical;

    [Header("Visuals")]
    [Tooltip("Child with the SpriteRenderer (used for shake and flipping).")]
    [SerializeField] private Transform visual;
    [SerializeField] private float shakeAmount = 0.03f;
    [Tooltip("Animator bool IsWalking + bools declared by actions (PhaseAnimBools).")]
    [SerializeField] private Animator animator;

    [Header("Gizmos")]
    [SerializeField] private bool alwaysDrawGizmos = false;

    // ---- synced state ----
    private readonly NetworkVariable<bool> facingRight = new NetworkVariable<bool>(true);
    private readonly NetworkVariable<bool> isWalking = new NetworkVariable<bool>(false);
    private readonly NetworkVariable<int> actionIndex = new NetworkVariable<int>(-1);
    private readonly NetworkVariable<int> actionPhase = new NetworkVariable<int>(0);
    private readonly NetworkVariable<float> hp = new NetworkVariable<float>(1f);
    private readonly NetworkVariable<bool> isDead = new NetworkVariable<bool>(false);

    // ---- public API for actions ----
    public Rigidbody2D Body => rb != null ? rb : (rb = GetComponent<Rigidbody2D>());
    public LayerMask ObstacleMask => obstacleMask;
    public bool FacingRight => facingRight.Value;
    public int ActionPhase => actionPhase.Value;
    public float Hp => hp.Value;
    public float MaxHp => maxHp;
    public bool IsDead => isDead.Value;
    /// <summary>Server-side event, fired once when HP reaches 0 (drops, score, quest hooks...).</summary>
    public event Action<Mob2D> Died;
    public float JumpHeight
    {
        get
        {
            float g = Mathf.Abs(Physics2D.gravity.y * Body.gravityScale);
            return g > 0.01f ? jumpVelocity * jumpVelocity / (2f * g) : 0f;
        }
    }
    public Vector2 Pos => Application.isPlaying && rb != null ? rb.position : (Vector2)transform.position;
    public MobAction2D ActiveAction
    {
        get
        {
            int i = actionIndex.Value;
            return actions != null && i >= 0 && i < actions.Length ? actions[i] : null;
        }
    }

    private Rigidbody2D rb;
    private Collider2D col2D;
    private MobAction2D[] actions;
    private MobAttackPattern2D pattern;
    private float jumpCooldownTimer;
    private float deathTimer;
    private Vector3 visualBasePos;
    private Vector2 lastShakeOffset;

    private float spawnX;
    private float patrolTargetX;
    private float patrolTimer;
    private float stuckTimer;
    private float stuckCheckX;
    private readonly Dictionary<int, float> nextContactHitTime = new Dictionary<int, float>();

    // ---------- LIFECYCLE ----------
    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        col2D = GetComponent<Collider2D>();
        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (visual == null) visual = transform;
        visualBasePos = visual.localPosition;

        // Same order on every machine -> actionIndex means the same action everywhere
        actions = GetComponents<MobAction2D>().OrderByDescending(a => a.Priority).ToArray();
        foreach (var a in actions) a.Init(this);

        pattern = GetComponent<MobAttackPattern2D>();
        pattern.Init(this);
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
        {
            rb.simulated = false; // NetworkTransform moves the mob on clients
            return;
        }

        spawnX = rb.position.x;
        patrolTargetX = spawnX;
        stuckCheckX = spawnX;
        hp.Value = maxHp;
    }

    private void Update()
    {
        UpdateVisuals(); // all machines

        if (!IsServer || !IsSpawned) return;

        if (isDead.Value)
        {
            deathTimer -= Time.deltaTime;
            if (deathTimer <= 0f && NetworkObject.IsSpawned) NetworkObject.Despawn();
            return;
        }

        float dt = Time.deltaTime;
        if (jumpCooldownTimer > 0f) jumpCooldownTimer -= dt;
        pattern.Tick(dt);
        foreach (var a in actions) a.TickCooldown(dt);

        var active = ActiveAction;
        if (active != null)
        {
            active.OnUpdate();
            return;
        }

        if (TryStartAction()) return;
        Patrol();
    }

    private void FixedUpdate()
    {
        if (!IsServer || !IsSpawned) return;
        var active = ActiveAction;
        if (active != null) active.OnFixedUpdate();
    }

    // ---------- ACTION DISPATCH ----------
    private bool TryStartAction()
    {
        // 1) Attack pattern (custom order of attacks). Its steps ignore the action's own cooldown.
        var next = pattern.PickNext();
        if (next != null)
        {
            BeginAction(next);
            return true;
        }

        // 2) Everything not in the pattern (e.g. jumps) runs by priority + cooldown
        foreach (var a in actions)
        {
            if (pattern.Contains(a)) continue;
            if (!a.IsReady || !a.CanStart()) continue;
            BeginAction(a);
            return true;
        }
        return false;
    }

    private void BeginAction(MobAction2D a)
    {
        actionPhase.Value = 0;
        actionIndex.Value = Array.IndexOf(actions, a);
        a.OnBegin();
    }

    internal void SetActionPhase(int phase) => actionPhase.Value = phase;

    internal void EndAction(MobAction2D a)
    {
        if (ActiveAction != a) return;
        a.OnEnd();
        a.StartCooldown();
        pattern.OnActionFinished(a);
        actionIndex.Value = -1;
        actionPhase.Value = 0;
    }

    // ---------- HELPERS FOR ACTIONS ----------
    public void Face(bool right) => facingRight.Value = right;

    public void FaceTowards(Vector3 pos)
    {
        float dir = pos.x - transform.position.x;
        if (Mathf.Abs(dir) < 0.01f) return;
        facingRight.Value = dir > 0f;
    }

    public void SetWalking(bool walking) => isWalking.Value = walking;

    public void StopHorizontal() => rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);

    public float HorizontalDistance(Vector3 p) => Mathf.Abs(p.x - rb.position.x);

    public bool HasLineOfSight(Transform t) => !Physics2D.Linecast(rb.position, t.position, obstacleMask);

    public bool IsGrounded()
    {
        if (col2D != null)
        {
            Vector2 bottomCenter = new Vector2(col2D.bounds.center.x, col2D.bounds.min.y + 0.02f);
            float width = Mathf.Max(col2D.bounds.size.x * 0.7f, 0.1f);
            return Physics2D.BoxCast(bottomCenter, new Vector2(width, 0.05f), 0f, Vector2.down,
                                     groundCheckDistance, groundMask).collider != null;
        }
        return Physics2D.Raycast(rb.position, Vector2.down, groundCheckDistance, groundMask).collider != null;
    }

    /// <summary>Nearest player by horizontal distance within radius, optionally filtered.</summary>
    public Transform FindNearestPlayer(float radius, Func<Transform, bool> filter = null)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            return null;

        Transform best = null;
        float bestDist = radius;

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;

            Transform t = client.PlayerObject.transform;
            if (filter != null && !filter(t)) continue;

            float d = HorizontalDistance(t.position);
            if (d <= bestDist)
            {
                bestDist = d;
                best = t;
            }
        }
        return best;
    }

    // ---------- JUMP ----------
    /// <summary>Jump now (server). dirX != 0 also pushes the mob horizontally at walk speed.</summary>
    public bool TryJump(float dirX = 0f)
    {
        if (jumpCooldownTimer > 0f || !IsGrounded()) return false;
        jumpCooldownTimer = jumpCooldown;
        float vx = dirX != 0f ? Mathf.Sign(dirX) * walkSpeed : rb.linearVelocity.x;
        rb.linearVelocity = new Vector2(vx, jumpVelocity);
        return true;
    }

    // Low obstacle ahead (hittable at foot height, free at max jump height) and nothing above -> hop over it
    private void TryHopObstacle(float dir)
    {
        if (jumpCooldownTimer > 0f || col2D == null) return;

        Bounds b = col2D.bounds;
        float reach = b.extents.x + obstacleCheckDistance;
        Vector2 dirV = Vector2.right * dir;
        float maxStep = JumpHeight * 0.9f;

        bool low = Physics2D.Raycast(new Vector2(b.center.x, b.min.y + 0.1f), dirV, reach, obstacleMask).collider != null;
        if (!low) return;
        bool high = Physics2D.Raycast(new Vector2(b.center.x, b.min.y + maxStep), dirV, reach, obstacleMask).collider != null;
        if (high) return; // too tall to jump: the stuck logic will turn the mob around
        if (Physics2D.Raycast(b.center, Vector2.up, ceilingCheckHeight, obstacleMask).collider != null) return;

        TryJump(dir);
    }

    // ---------- HEALTH ----------
    public void TakeDamage(DamageInfo info)
    {
        if (!IsServer || !IsSpawned || isDead.Value) return;

        hp.Value = Mathf.Max(0f, hp.Value - info.amount);
        if (hp.Value <= 0f) Die();
    }

    private void Die()
    {
        var active = ActiveAction;
        if (active != null) EndAction(active);

        isDead.Value = true;
        isWalking.Value = false;
        StopHorizontal();
        deathTimer = despawnDelay;
        Died?.Invoke(this);
    }

    // ---------- PATROL ----------
    private void Patrol()
    {
        float dx = patrolTargetX - rb.position.x;

        if (Mathf.Abs(dx) > 0.1f)
        {
            rb.linearVelocity = new Vector2(Mathf.Sign(dx) * walkSpeed, rb.linearVelocity.y);
            facingRight.Value = dx > 0f;
            isWalking.Value = true;
            TryHopObstacle(Mathf.Sign(dx));

            // Blocked by a wall: if it barely moved in 0.5 s, turn around
            stuckTimer += Time.deltaTime;
            if (stuckTimer > 0.5f)
            {
                if (Mathf.Abs(rb.position.x - stuckCheckX) < 0.1f)
                {
                    patrolTargetX = Mathf.Clamp(rb.position.x - Mathf.Sign(dx),
                                                spawnX - patrolRange, spawnX + patrolRange);
                }
                stuckTimer = 0f;
                stuckCheckX = rb.position.x;
            }
            return;
        }

        StopHorizontal();
        isWalking.Value = false;

        patrolTimer -= Time.deltaTime;
        if (patrolTimer <= 0f)
        {
            patrolTargetX = spawnX + UnityEngine.Random.Range(-patrolRange, patrolRange);
            patrolTimer = UnityEngine.Random.Range(patrolPause * 0.5f, patrolPause * 1.5f);
        }
    }

    // ---------- DAMAGE / COLLISIONS ----------
    private void OnCollisionEnter2D(Collision2D col)
    {
        TryContactDamage(col.collider);
        if (!IsServer || !IsSpawned) return;
        var active = ActiveAction;
        if (active != null) active.OnMobCollisionEnter(col);
    }

    private void OnCollisionStay2D(Collision2D col) => TryContactDamage(col.collider);
    private void OnTriggerStay2D(Collider2D other) => TryContactDamage(other);

    private void TryContactDamage(Collider2D other)
    {
        if (!IsServer || !IsSpawned || isDead.Value) return;
        var active = ActiveAction;
        if (active != null && active.SuppressContactDamage) return;
        if (!other.CompareTag("Player")) return;

        int key = other.transform.root.GetInstanceID();
        if (nextContactHitTime.TryGetValue(key, out float next) && Time.time < next)
            return;
        nextContactHitTime[key] = Time.time + contactDamageInterval;

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null) return;
        damageable.TakeDamage(new DamageInfo(contactDamage, contactDamageType));
    }

    // ---------- VISUALS (all machines) ----------
    private bool IsShaking
    {
        get
        {
            var a = ActiveAction;
            return a != null && a.ShakeInPhase(actionPhase.Value) && shakeAmount > 0f;
        }
    }

    private void UpdateVisuals()
    {
        if (animator != null)
        {
            animator.SetBool("IsWalking", isWalking.Value);
            animator.SetBool("IsDead", isDead.Value);

            var active = ActiveAction;
            int phase = actionPhase.Value;
            foreach (var a in actions)
            {
                var names = a.PhaseAnimBools;
                for (int i = 0; i < names.Length; i++)
                {
                    if (string.IsNullOrEmpty(names[i])) continue;
                    animator.SetBool(names[i], a == active && phase == i + 1);
                }
            }
        }

        if (visual != transform)
        {
            visual.localPosition = IsShaking
                ? visualBasePos + (Vector3)(UnityEngine.Random.insideUnitCircle * shakeAmount)
                : visualBasePos;
        }
    }

    // Runs AFTER the Animator so clips keying the scale cannot override the flip
    private void LateUpdate()
    {
        Vector3 s = visual.localScale;
        s.x = Mathf.Abs(s.x) * (facingRight.Value ? -1f : 1f);
        visual.localScale = s;

        if (lastShakeOffset != Vector2.zero)
        {
            transform.position -= (Vector3)lastShakeOffset;
            lastShakeOffset = Vector2.zero;
        }

        if (visual == transform && IsShaking)
        {
            lastShakeOffset = UnityEngine.Random.insideUnitCircle * shakeAmount;
            transform.position += (Vector3)lastShakeOffset;
        }
    }

    // ---------- GIZMOS ----------
    private void OnDrawGizmos() { if (alwaysDrawGizmos) DrawAllGizmos(); }
    private void OnDrawGizmosSelected() { if (!alwaysDrawGizmos) DrawAllGizmos(); }

    private void DrawAllGizmos()
    {
        Vector2 pos = Pos;

        // Patrol zone
        float baseX = Application.isPlaying ? spawnX : pos.x;
        Gizmos.color = Color.green;
        Gizmos.DrawLine(new Vector3(baseX - patrolRange, pos.y, 0f), new Vector3(baseX + patrolRange, pos.y, 0f));
        Gizmos.DrawWireCube(new Vector3(baseX - patrolRange, pos.y, 0f), Vector3.one * 0.2f);
        Gizmos.DrawWireCube(new Vector3(baseX + patrolRange, pos.y, 0f), Vector3.one * 0.2f);
        if (Application.isPlaying && ActiveAction == null)
            Gizmos.DrawSphere(new Vector3(patrolTargetX, pos.y, 0f), 0.14f);

        // Ground check
        var c = col2D != null ? col2D : GetComponent<Collider2D>();
        if (c != null)
        {
            Vector2 bottom = new Vector2(c.bounds.center.x, c.bounds.min.y + 0.02f);
            Vector2 box = new Vector2(Mathf.Max(c.bounds.size.x * 0.7f, 0.1f), 0.05f);
            Gizmos.color = Application.isPlaying && IsGrounded() ? Color.green : Color.red;
            Gizmos.DrawWireCube(bottom + Vector2.down * groundCheckDistance, box);
        }

        // Per-action gizmos
        var list = Application.isPlaying && actions != null ? actions : GetComponents<MobAction2D>();
        foreach (var a in list)
        {
            if (a == null) continue;
            a.Init(this);
            a.DrawGizmos();
        }
    }
}
