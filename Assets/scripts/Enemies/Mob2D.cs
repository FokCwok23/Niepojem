using System;
using System.Linq;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
 
/// <summary>
/// Generic 2D side-view mob (Netcode for GameObjects). Server-authoritative.
/// Handles: patrol, temperament (hostile / neutral / passive), fleeing, idle behaviours
/// (eating grass, looking around...), contact damage, facing, visuals/animator sync,
/// and dispatching MobAction2D components (attacks, jumps...) found on the same GameObject.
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
    public enum Temperament { Hostile, Neutral, Passive }
 
    /// <summary>
    /// Optional animation played while the mob stands still (e.g. eating grass).
    /// Drives an Animator bool with the given name.
    /// </summary>
    [Serializable]
    public class IdleBehaviour
    {
        [Tooltip("Animator bool set to true while this idle plays (e.g. IsEating).")]
        public string animBool = "IsEating";
        [Tooltip("Relative chance of being picked compared to other idles.")]
        public float weight = 1f;
        public float minDuration = 3f;
        public float maxDuration = 6f;
        [Tooltip("Length (s) of the outro clip (e.g. EatEnd). When the idle ends naturally the mob stands still this long before walking.")]
        public float exitDuration = 0.5f;
    }
 
    [Header("Environment")]
    [SerializeField] private LayerMask obstacleMask;      // walls, crates, ledges (NOT players)
    [SerializeField] private LayerMask groundMask;
    [SerializeField] private float groundCheckDistance = 0.25f;
 
    [Header("Temperament")]
    [Tooltip("Hostile = always attacks. Neutral = passive until damaged. Passive = never attacks, flees when damaged.")]
    [SerializeField] private Temperament temperament = Temperament.Hostile;
    [Tooltip("Neutral: seconds the mob stays hostile after being damaged. 0 = for the rest of its life.")]
    [SerializeField] private float provokedDuration = 0f;
 
    [Header("Flee (Passive)")]
    [Tooltip("Passive: seconds the mob flees after taking damage (every hit refreshes it).")]
    [SerializeField] private float fleeDuration = 4f;
    [Tooltip("Multiplier of walkSpeed while fleeing.")]
    [SerializeField] private float fleeSpeedMultiplier = 2f;
    [Tooltip("Horizontal radius in which the mob looks for the player to run away from.")]
    [SerializeField] private float fleeSenseRadius = 30f;
 
    [Header("Patrol")]
    [SerializeField] private float walkSpeed = 1.5f;
    [SerializeField] private float patrolRange = 4f;
    [SerializeField] private float patrolPause = 2f;
 
    [Header("Idle Behaviours (while standing still)")]
    [Tooltip("Random extra animations when the mob stands still, e.g. grazing. Leave empty for none.")]
    [SerializeField] private IdleBehaviour[] idleBehaviours;
    [Tooltip("Random delay (min, max seconds) of standing still before the next idle behaviour may start.")]
    [SerializeField] private Vector2 idleDelayRange = new Vector2(1.5f, 5f);
    [Tooltip("Chance (0-1) that an idle behaviour starts once the delay is over. Otherwise the delay restarts.")]
    [Range(0f, 1f)]
    [SerializeField] private float idleChance = 0.7f;
    [Tooltip("A player closer than this (horizontally) interrupts / prevents idles (a startled deer). 0 = ignore players.")]
    [SerializeField] private float idleInterruptRadius = 0f;
 
    [Header("Health")]
    [SerializeField] private float maxHp = 50f;
    [Header("Combat resistances by type")]
    [SerializeField] private CombatResistances resistances;
    [SerializeField,Range(0,100)] private float knockbackResistance;
    private float knockedUntil;
    private CombatStatusRuntime Status => GetComponent<CombatStatusRuntime>();
    private bool Stunned => Status!=null&&Status.Stunned;
    private float StatusSpeed => Status!=null?Status.SpeedMultiplier:1f;

    [Header("Quest Identity (optional)")]
    [Tooltip("Stable quest target ID, e.g. tree_slam. Empty = no kill quest credit.")]
    [SerializeField] private string questEnemyId;
    [SerializeField] private QuestEnemyRank questEnemyRank = QuestEnemyRank.Enemy;

    [Header("Depth Scaling")]
    [Tooltip("Only T3 Depth changes this mob's HP and damage. Leave enabled for ordinary enemies.")]
    [SerializeField] private bool scaleStatsInDepthMode = true;
    [SerializeField] private bool debugDepthScaling;
 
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
    [SerializeField,Min(0)] private float attackKnockback;
 
    [Header("Visuals")]
    [Tooltip("Child with the SpriteRenderer (used for shake and flipping).")]
    [SerializeField] private Transform visual;
    [SerializeField] private float shakeAmount = 0.03f;
    [Tooltip("Animator bools: IsWalking, idle bools (IdleBehaviours) + bools declared by actions (PhaseAnimBools).")]
    [SerializeField] private Animator animator;
 
    [Header("Gizmos")]
    [SerializeField] private bool alwaysDrawGizmos = false;
 
    // ---- synced state ----
    private readonly NetworkVariable<bool> facingRight = new NetworkVariable<bool>(true);
    private readonly NetworkVariable<bool> isWalking = new NetworkVariable<bool>(false);
    private readonly NetworkVariable<int> actionIndex = new NetworkVariable<int>(-1);
    private readonly NetworkVariable<int> actionPhase = new NetworkVariable<int>(0);
    private readonly NetworkVariable<int> idleIndex = new NetworkVariable<int>(-1);
    private readonly NetworkVariable<float> hp = new NetworkVariable<float>(1f);
    // Server writes the scaled maximum; clients need the same value for HP bars.
    private readonly NetworkVariable<float> syncedMaxHp = new NetworkVariable<float>(1f);
    private readonly NetworkVariable<bool> isDead = new NetworkVariable<bool>(false);
 
    // ---- public API for actions ----
    public Rigidbody2D Body => rb != null ? rb : (rb = GetComponent<Rigidbody2D>());
    public LayerMask ObstacleMask => obstacleMask;
    public bool FacingRight => facingRight.Value;
    public int ActionPhase => actionPhase.Value;
    public float Hp => hp.Value;
    public float MaxHp => IsSpawned ? syncedMaxHp.Value : maxHp;
    // Server-side snapshot used by death loot. Source is the actual floor, not the run depth.
    public DepthScalingSnapshot DepthScaling => depthScaling;
    public DamageInfo CreateAttackDamage(float baseDamage, DamageType type)
    {
        float multiplier = scaleStatsInDepthMode ? depthScaling.DamageMultiplier : 1f;
        return new DamageInfo(baseDamage * multiplier, type, gameObject) { radialKnockback = attackKnockback };
    }
    public bool IsDead => isDead.Value;
    public Temperament CurrentTemperament => temperament;
    /// <summary>Index of the currently playing idle behaviour, -1 = none.</summary>
    public int IdleIndex => idleIndex.Value;
    /// <summary>Server-side: can the mob attack / hurt on touch right now.</summary>
    public bool CanAttack =>
        temperament == Temperament.Hostile ||
        (temperament == Temperament.Neutral && provoked);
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
    private DepthScalingSnapshot depthScaling = DepthScalingSnapshot.Identity;
    private bool depthStatsReady;
    private float jumpCooldownTimer;
    private Vector3 visualBasePos;
    private Vector2 lastShakeOffset;
 
    private float spawnX;
    private float patrolTargetX;
    private float patrolTimer;
    private float stuckTimer;
    private float stuckCheckX;
    private readonly Dictionary<int, float> nextContactHitTime = new Dictionary<int, float>();
 
    // temperament / flee (server)
    private bool provoked;
    private float provokedTimer;
    private float fleeTimer;
    private float fleeDir = 1f;
 
    // idle (server)
    private float idleTimer;      // remaining duration of the current idle
    private float idleNextTimer;  // time until the next idle may start
    private float idleExitTimer;  // mob stays still while the outro clip plays
 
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
        depthStatsReady = false;
        depthScaling = DepthScalingSnapshot.Identity;
        TryInitializeDepthStats();
        ResetIdleDelay();
    }

    // Scene-placed enemies may spawn before RoomManager/EncounterMapGenerator.
    // Do not attack or take damage until the host's floor is known. Initialization
    // is once per network spawn, so HP is never refilled by subsequent updates.
    private bool TryInitializeDepthStats()
    {
        if (depthStatsReady) return true;
        if (!ExpeditionDepthScaling.TryCapture(this, out depthScaling)) return false;
        float multiplier = scaleStatsInDepthMode ? depthScaling.HealthMultiplier : 1f;
        syncedMaxHp.Value = maxHp * multiplier;
        hp.Value = syncedMaxHp.Value;
        depthStatsReady = true;
        if (debugDepthScaling)
            Debug.Log($"[Depth Scaling] {name}: HP {maxHp:0.##} -> {hp.Value:0.##}; stats enabled {scaleStatsInDepthMode}; {depthScaling}", this);
        return true;
    }
 
    private void Update()
    {
        UpdateVisuals(); // all machines
 
        if (!IsServer || !IsSpawned || !TryInitializeDepthStats()) return;
 
        if (isDead.Value) return;
        if(Stunned || Time.time<knockedUntil)
        {
            var interrupted=ActiveAction;
            if(interrupted!=null)EndAction(interrupted);
            EndIdle();isWalking.Value=false;
            if(Stunned && Time.time>=knockedUntil)StopHorizontal();
            return;
        }
 
        float dt = Time.deltaTime;
        if (jumpCooldownTimer > 0f) jumpCooldownTimer -= dt;
 
        if (provoked && provokedDuration > 0f)
        {
            provokedTimer -= dt;
            if (provokedTimer <= 0f) provoked = false;
        }
 
        pattern.Tick(dt);
        foreach (var a in actions) a.TickCooldown(dt);
 
        var active = ActiveAction;
        if (active != null)
        {
            active.OnUpdate();
            return;
        }
 
        if (fleeTimer > 0f)
        {
            fleeTimer -= dt;
            Flee();
            if (fleeTimer <= 0f) EndFlee();
            return;
        }
 
        if (CanAttack && TryStartAction()) return;
        Patrol();
    }
 
    private void FixedUpdate()
    {
        if (!IsServer || !IsSpawned || !depthStatsReady || Stunned || Time.time<knockedUntil) return;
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
        EndIdle();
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
        float vx = dirX != 0f ? Mathf.Sign(dirX) * walkSpeed * StatusSpeed : rb.linearVelocity.x;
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
        if (!IsServer || !IsSpawned || !TryInitializeDepthStats() || isDead.Value) return;
 
        var effective=resistances;
        var set=new CombatModifierSet();
        if(Status!=null)Status.Collect(set);
        effective.physical+=set.Get(SkillModifierKind.ArmorFlat);
        effective.fire+=set.Get(SkillModifierKind.FireResistanceFlat);
        effective.frost+=set.Get(SkillModifierKind.FrostResistanceFlat);
        effective.lightning+=set.Get(SkillModifierKind.LightningResistanceFlat);
        effective.poison+=set.Get(SkillModifierKind.PoisonResistanceFlat);
        effective.holy+=set.Get(SkillModifierKind.HolyResistanceFlat);
        effective.shadow+=set.Get(SkillModifierKind.ShadowResistanceFlat);
        float finalDamage=DamageCalculator.CalculateRaw(info,effective);
        if(finalDamage<=0)return;
        EndIdle();
 
        if (temperament == Temperament.Neutral)
        {
            provoked = true;
            provokedTimer = provokedDuration;
        }
        else if (temperament == Temperament.Passive)
        {
            StartFlee();
        }
 
        hp.Value = Mathf.Max(0f, hp.Value - finalDamage);
        if (hp.Value <= 0f) Die(info.source);
        else if(info.knockback.sqrMagnitude>0&&SkillCatalog.Finite(info.knockback.x)&&SkillCatalog.Finite(info.knockback.y))
        {
            Vector2 push=Vector2.ClampMagnitude(info.knockback,30)*(1-Mathf.Clamp01((knockbackResistance+set.Get(SkillModifierKind.KnockbackResistancePercent))/100f));
            if(push.sqrMagnitude>.0001f)
            {
                var interrupted=ActiveAction;if(interrupted!=null)EndAction(interrupted);
                rb.linearVelocity+=push;knockedUntil=Time.time+.15f;
            }
        }
    }
 
    private void Die(GameObject lethalSource)
    {
        fleeTimer = 0f;
        EndIdle();
 
        var active = ActiveAction;
        if (active != null) EndAction(active);
 
        isDead.Value = true;
        isWalking.Value = false;
        StopHorizontal();
        // The real lethal hit is the only source of quest kill credit.
        // Never credit despawn, an environmental death, or a client claim.
        try
        {
            QuestManager.Instance?.ReportMobKill(this, lethalSource, questEnemyId, questEnemyRank);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception, this);
        }
        Died?.Invoke(this);
        if (NetworkObject.IsSpawned) NetworkObject.Despawn();
    }
 
    // ---------- FLEE ----------
    private void StartFlee()
    {
        fleeTimer = fleeDuration;
        EndIdle();
 
        Transform threat = FindNearestPlayer(fleeSenseRadius);
        fleeDir = threat != null
            ? (rb.position.x >= threat.position.x ? 1f : -1f)
            : (facingRight.Value ? -1f : 1f); // no player in range: run opposite to where it looks
    }
 
    private void Flee()
    {
        // Direction refreshed continuously so the mob doesn't run "into" the player after being passed
        Transform threat = FindNearestPlayer(fleeSenseRadius);
        if (threat != null)
            fleeDir = rb.position.x >= threat.position.x ? 1f : -1f;
 
        rb.linearVelocity = new Vector2(fleeDir * walkSpeed * fleeSpeedMultiplier * StatusSpeed, rb.linearVelocity.y);
        facingRight.Value = fleeDir > 0f;
        isWalking.Value = true;
        TryHopObstacle(fleeDir);
    }
 
    private void EndFlee()
    {
        StopHorizontal();
        isWalking.Value = false;
        // Patrol continues where the mob stopped instead of dragging it back to the old spawn
        spawnX = rb.position.x;
        patrolTargetX = spawnX;
        stuckCheckX = spawnX;
        stuckTimer = 0f;
        ResetIdleDelay();
    }
 
    // ---------- IDLE BEHAVIOURS ----------
    private void ResetIdleDelay()
    {
        idleNextTimer = UnityEngine.Random.Range(idleDelayRange.x, Mathf.Max(idleDelayRange.x, idleDelayRange.y));
    }
 
    /// <summary>Server. Ticks idle logic while standing still. Returns true while an idle is playing.</summary>
    private bool TickIdle(float dt)
    {
        if (idleBehaviours == null || idleBehaviours.Length == 0) return false;
 
        bool playerNear = idleInterruptRadius > 0f && FindNearestPlayer(idleInterruptRadius) != null;
 
        if (idleIndex.Value >= 0)
        {
            idleTimer -= dt;
            if (idleTimer <= 0f)
            {
                EndIdle(true); // natural end: wait for the outro clip
                return true;
            }
            if (playerNear || !IsGrounded())
            {
                EndIdle();     // forced interrupt: no waiting
                return false;
            }
            return true;
        }
 
        if (playerNear || !IsGrounded()) return false;
 
        idleNextTimer -= dt;
        if (idleNextTimer > 0f) return false;
 
        if (UnityEngine.Random.value > idleChance)
        {
            ResetIdleDelay();
            return false;
        }
 
        return StartIdle();
    }
 
    private bool StartIdle()
    {
        float total = 0f;
        foreach (var b in idleBehaviours)
            if (!string.IsNullOrEmpty(b.animBool)) total += Mathf.Max(0f, b.weight);
        if (total <= 0f) { ResetIdleDelay(); return false; }
 
        float roll = UnityEngine.Random.value * total;
        for (int i = 0; i < idleBehaviours.Length; i++)
        {
            var b = idleBehaviours[i];
            if (string.IsNullOrEmpty(b.animBool)) continue;
            roll -= Mathf.Max(0f, b.weight);
            if (roll > 0f) continue;
 
            idleTimer = UnityEngine.Random.Range(b.minDuration, Mathf.Max(b.minDuration, b.maxDuration));
            idleIndex.Value = i;
            return true;
        }
 
        ResetIdleDelay();
        return false;
    }
 
    /// <summary>Server. Stops the current idle (if any) and restarts the delay to the next one.</summary>
    private void EndIdle(bool playOutro = false)
    {
        if (!IsServer || !IsSpawned) return;
        if (!playOutro) idleExitTimer = 0f;
 
        int i = idleIndex.Value;
        if (i < 0) return;
 
        idleIndex.Value = -1;
        ResetIdleDelay();
        if (playOutro && idleBehaviours != null && i < idleBehaviours.Length)
            idleExitTimer = idleBehaviours[i].exitDuration;
    }
 
    // ---------- PATROL ----------
    private void Patrol()
    {
        // Outro clip (e.g. raising the head) still playing: don't move yet
        if (idleExitTimer > 0f)
        {
            idleExitTimer -= Time.deltaTime;
            StopHorizontal();
            isWalking.Value = false;
            return;
        }
 
        float dx = patrolTargetX - rb.position.x;
 
        if (Mathf.Abs(dx) > 0.1f)
        {
            EndIdle();
 
            rb.linearVelocity = new Vector2(Mathf.Sign(dx) * walkSpeed * StatusSpeed, rb.linearVelocity.y);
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
 
        // Idle behaviour (grazing...) freezes the patrol pause until it is finished
        if (TickIdle(Time.deltaTime)) return;
 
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
        if (!IsServer || !IsSpawned || !TryInitializeDepthStats() || isDead.Value || Stunned) return;
        if (!CanAttack) return;
        var active = ActiveAction;
        if (active != null && active.SuppressContactDamage) return;
        if (!other.CompareTag("Player")) return;
 
        int key = other.transform.root.GetInstanceID();
        if (nextContactHitTime.TryGetValue(key, out float next) && Time.time < next)
            return;
        nextContactHitTime[key] = Time.time + contactDamageInterval;
 
        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null) return;
        damageable.TakeDamage(CreateAttackDamage(contactDamage, contactDamageType));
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
 
            // Idle behaviours: only the active one is true
            if (idleBehaviours != null)
            {
                int idle = idleIndex.Value;
                for (int i = 0; i < idleBehaviours.Length; i++)
                {
                    string n = idleBehaviours[i].animBool;
                    if (string.IsNullOrEmpty(n)) continue;
                    animator.SetBool(n, i == idle);
                }
            }
 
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
 
        // Idle interrupt radius (horizontal)
        if (idleInterruptRadius > 0f)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(new Vector3(pos.x - idleInterruptRadius, pos.y + 0.3f, 0f),
                            new Vector3(pos.x + idleInterruptRadius, pos.y + 0.3f, 0f));
        }
 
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
 