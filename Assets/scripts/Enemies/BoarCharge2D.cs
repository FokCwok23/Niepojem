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
    [SerializeField] private LayerMask obstacleMask;                 // walls, crates, ledges (do NOT include players)
    [SerializeField] private LayerMask groundMask;                   // ground / platforms for jump check
    [SerializeField] private bool checkLineOfSightForCharge = false; // włącz tylko jeśli chcesz, by ściany blokowały wykrycie
    [SerializeField] private float maxChargeHeightDiff = 1.5f;     // max różnica Y, przy której dzik może zacząć dash

    [Header("Detection")]
    [SerializeField] private float detectRadius = 6f;                // Unity units, not pixels
    [SerializeField] private float minChargeDistance = 1.5f;

    [Header("Jump To High Ground")]
    [SerializeField] private bool canJumpToPlayer = true;
    [SerializeField] private float stepCheckDistance = 1.6f;         // szuka murka/półki przed dzikiem
    [SerializeField] private float minJumpHorizontalDistance = 1.2f; // nie skacze tuż na głowę gracza
    [SerializeField] private float jumpDetectRadius = 7.5f;          // osobny check gracza tylko pod skok
    [SerializeField] private float jumpVelocity = 6.5f;
    [SerializeField] private float maxJumpHorizontalSpeed = 4.2f;
    [SerializeField] private float jumpLandingLead = 0.25f;
    [SerializeField] private float jumpMinHeightDiff = 0.8f;
    [SerializeField] private float jumpMaxHeightDiff = 4.5f;
    [SerializeField] private float jumpCooldown = 1.5f;
    [SerializeField] private float groundCheckDistance = 0.25f;
    [SerializeField] private float ceilingCheckHeight = 1.5f;

    [Header("Patrol")]
    [SerializeField] private float walkSpeed = 1.5f;
    [SerializeField] private float patrolRange = 4f;                // how far from the spawn point it wanders
    [SerializeField] private float patrolPause = 2f;                // average wait between walks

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
    [SerializeField] private float overshoot = 1.3f;                // x distance to target at charge start
    [SerializeField] private float chargeCooldown = 3f;

    [Header("After charge")]
    [SerializeField] private float stunTime = 1.5f;                 // hit a wall
    [SerializeField] private float recoverTime = 1.0f;              // missed or hit the player
    [SerializeField] private float decelerationTime = 0.4f;

    [Header("Damage")]
    [SerializeField] private float damage = 20f;
    [SerializeField] private DamageType damageType = DamageType.Physical;

    [Header("Contact Damage")]
    [Tooltip("Damage dealt when the boar simply touches a player (outside of a charge).")]
    [SerializeField] private float contactDamage = 10f;
    [Tooltip("Seconds between contact hits on the same player.")]
    [SerializeField] private float contactDamageInterval = 1f;

    [Header("Optional")]
    [Tooltip("Animator bool parameters (set on every client): IsWalking, IsAggro, IsWindingUp, IsCharging, IsStunned.")]
    [SerializeField] private Animator animator;

    // Synced to clients (server writes, everyone reads)
    private readonly NetworkVariable<bool> facingRight = new NetworkVariable<bool>(true);
    private readonly NetworkVariable<bool> isWindingUp = new NetworkVariable<bool>(false);
    private readonly NetworkVariable<bool> isCharging = new NetworkVariable<bool>(false);
    private readonly NetworkVariable<bool> isStunned = new NetworkVariable<bool>(false);
    // True while the boar is hunting a target: from the start of Windup until the dash ends
    private readonly NetworkVariable<bool> isAggro = new NetworkVariable<bool>(false);
    private readonly NetworkVariable<bool> isWalking = new NetworkVariable<bool>(false);

    public bool IsAggro => isAggro.Value;
    public bool IsCharging => isCharging.Value;

    private Rigidbody2D rb;
    private Collider2D col2D;
    private State state = State.Idle;
    private Transform target;
    private float timer;
    private float cooldownTimer;
    private float jumpCooldownTimer;
    private bool isJumpingToTarget;
    private Transform jumpTarget;
    private float jumpTargetX;
    private float jumpStartTime;
    private float estimatedAirTime;
    private float chargeDirX;
    private float chargeDist;
    private float traveled;
    private float currentSpeed;
    private bool hasHit;
    private Vector3 visualBasePos;
    private float spawnX;
    private float patrolTargetX;
    private float patrolTimer;
    private float stuckTimer;
    private float stuckCheckX;
    private Vector2 lastShakeOffset;
    private readonly System.Collections.Generic.Dictionary<int, float> nextContactHitTime =
        new System.Collections.Generic.Dictionary<int, float>();

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        col2D = GetComponent<Collider2D>();
        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (visual == null) visual = transform;
        visualBasePos = visual.localPosition;
    }

    public override void OnNetworkSpawn()
    {
        // Clients do not simulate physics; NetworkTransform moves the boar for them.
        if (!IsServer)
        {
            rb.simulated = false;
            return;
        }

        spawnX = rb.position.x;
        patrolTargetX = spawnX;
        stuckCheckX = spawnX;
    }

    private void Update()
    {
        // Runs on everyone: visuals only
        UpdateVisuals();

        if (!IsServer || !IsSpawned) return;

        if (cooldownTimer > 0f) cooldownTimer -= Time.deltaTime;
        if (jumpCooldownTimer > 0f) jumpCooldownTimer -= Time.deltaTime;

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
        {
            FixedUpdateCharge();
            return;
        }

        if (state == State.Idle && isJumpingToTarget)
        {
            FixedUpdateJumpTowardsTarget();
        }
    }

    // ---------- VISUALS (all machines) ----------
    private void UpdateVisuals()
    {
        if (animator != null)
        {
            animator.SetBool("IsAggro", isAggro.Value);
            animator.SetBool("IsWindingUp", isWindingUp.Value);
            animator.SetBool("IsCharging", isCharging.Value);
            animator.SetBool("IsWalking", isWalking.Value);
        }

        if (visual != transform)
        {
            if (isWindingUp.Value)
                visual.localPosition = visualBasePos + (Vector3)(Random.insideUnitCircle * shakeAmount);
            else
                visual.localPosition = visualBasePos;
        }
    }

    // Flip runs AFTER the Animator, so animation clips that key the scale cannot override it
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

        if (visual == transform && isWindingUp.Value && shakeAmount > 0f)
        {
            lastShakeOffset = Random.insideUnitCircle * shakeAmount;
            transform.position += (Vector3)lastShakeOffset;
        }
    }

    // ---------- IDLE & JUMP ----------
    private void UpdateIdle()
    {
        if (isJumpingToTarget)
        {
            if (rb.linearVelocity.y <= 0.05f && IsGrounded())
            {
                isJumpingToTarget = false;
                jumpTarget = null;
            }
            else
            {
                return;
            }
        }

        // Dash ma priorytet, gdy gracz jest w zasięgu i na podobnym poziomie Y
        if (cooldownTimer <= 0f && TryFindTarget())
        {
            EnterWindup();
            return;
        }

        Patrol();
        TryJumpTowardsHighTarget();
    }

    // Osobny check gracza używany wyłącznie pod skok na podwyższenie
    private Transform FindJumpTarget()
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            return null;

        Transform best = null;
        float bestDist = jumpDetectRadius;

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;

            Transform t = client.PlayerObject.transform;
            float heightDiff = t.position.y - rb.position.y;
            if (heightDiff < jumpMinHeightDiff || heightDiff > jumpMaxHeightDiff)
                continue;

            float d = HorizontalDistance(t.position);
            if (d < minJumpHorizontalDistance || d > bestDist)
                continue;

            bestDist = d;
            best = t;
        }

        return best;
    }

    private void TryJumpTowardsHighTarget()
    {
        if (!canJumpToPlayer || jumpCooldownTimer > 0f || !isWalking.Value || !IsGrounded())
            return;

        Transform highTarget = FindJumpTarget();
        if (highTarget == null) return;

        float dx = highTarget.position.x - rb.position.x;
        if (Mathf.Abs(dx) < minJumpHorizontalDistance) return;

        float dirToPlayer = Mathf.Sign(dx);
        float currentMoveDir = Mathf.Sign(rb.linearVelocity.x);

        // Skacz tylko, gdy dzik idzie w stronę gracza (nie odskakuje)
        if (Mathf.Abs(rb.linearVelocity.x) < 0.05f || currentMoveDir != dirToPlayer)
            return;

        Vector2 origin = rb.position;
        RaycastHit2D forwardHit = Physics2D.Raycast(origin + Vector2.up * 0.2f, Vector2.right * dirToPlayer, stepCheckDistance, obstacleMask);
        if (forwardHit.collider == null)
            return;

        RaycastHit2D ceilingHit = Physics2D.Raycast(origin, Vector2.up, ceilingCheckHeight, obstacleMask);
        if (ceilingHit.collider != null)
            return;

        facingRight.Value = dirToPlayer > 0f;

        float gravity = Mathf.Abs(Physics2D.gravity.y * rb.gravityScale);
        estimatedAirTime = gravity > 0.01f ? Mathf.Clamp((2f * jumpVelocity) / gravity, 0.25f, 1.4f) : 0.6f;

        jumpTargetX = highTarget.position.x + dirToPlayer * jumpLandingLead;
        jumpStartTime = Time.fixedTime;
        isJumpingToTarget = true;
        jumpTarget = highTarget;
        jumpCooldownTimer = jumpCooldown;
        isWalking.Value = true;

        float remainingX = jumpTargetX - rb.position.x;
        float vx = Mathf.Clamp(remainingX / estimatedAirTime, -maxJumpHorizontalSpeed, maxJumpHorizontalSpeed);
        rb.linearVelocity = new Vector2(vx, jumpVelocity);
    }

    private void FixedUpdateJumpTowardsTarget()
    {
        if (jumpTarget != null)
        {
            float dirToTarget = Mathf.Sign(jumpTarget.position.x - rb.position.x);
            jumpTargetX = jumpTarget.position.x + dirToTarget * jumpLandingLead;
        }

        float elapsed = Time.fixedTime - jumpStartTime;
        float remainingTime = Mathf.Max(estimatedAirTime - elapsed, Time.fixedDeltaTime);
        float remainingX = jumpTargetX - rb.position.x;

        if (Mathf.Abs(remainingX) > 0.08f)
        {
            float desiredVx = Mathf.Clamp(remainingX / remainingTime, -maxJumpHorizontalSpeed, maxJumpHorizontalSpeed);
            if (Mathf.Sign(desiredVx) == Mathf.Sign(remainingX))
            {
                facingRight.Value = desiredVx > 0f;
                rb.linearVelocity = new Vector2(desiredVx, rb.linearVelocity.y);
            }
        }
        else
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        }
    }

    private bool IsGrounded()
    {
        float checkDist = groundCheckDistance;
        if (col2D != null)
        {
            Vector2 bottomCenter = new Vector2(col2D.bounds.center.x, col2D.bounds.min.y + 0.02f);
            float width = Mathf.Max(col2D.bounds.size.x * 0.7f, 0.1f);
            RaycastHit2D hit = Physics2D.BoxCast(bottomCenter, new Vector2(width, 0.05f), 0f, Vector2.down, checkDist, groundMask);
            return hit.collider != null;
        }

        return Physics2D.Raycast(rb.position, Vector2.down, checkDist, groundMask).collider != null;
    }

    private bool TryFindTarget()
    {
        target = FindNearestPlayer();
        if (target == null) return false;

        if (Mathf.Abs(target.position.y - rb.position.y) > maxChargeHeightDiff)
            return false;

        if (HorizontalDistance(target.position) < minChargeDistance) return false;
        if (checkLineOfSightForCharge && !HasLineOfSight(target)) return false;
        return true;
    }

    // Walks to a random point near the spawn, waits a moment, repeats
    private void Patrol()
    {
        float dx = patrolTargetX - rb.position.x;

        if (Mathf.Abs(dx) > 0.1f)
        {
            rb.linearVelocity = new Vector2(Mathf.Sign(dx) * walkSpeed, rb.linearVelocity.y);
            facingRight.Value = dx > 0f;
            isWalking.Value = true;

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

        // Arrived: stand still, then pick a new point
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        isWalking.Value = false;

        patrolTimer -= Time.deltaTime;
        if (patrolTimer <= 0f)
        {
            patrolTargetX = spawnX + Random.Range(-patrolRange, patrolRange);
            patrolTimer = Random.Range(patrolPause * 0.5f, patrolPause * 1.5f);
        }
    }

    // ---------- WINDUP ----------
    private void EnterWindup()
    {
        isJumpingToTarget = false;
        jumpTarget = null;
        state = State.Windup;
        timer = windupTime + Random.Range(-windupRandomness, windupRandomness);
        isWindingUp.Value = true;
        isAggro.Value = true;
        isWalking.Value = false;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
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

    private void OnCollisionStay2D(Collision2D col)
    {
        TryContactDamage(col.collider);
    }

    // Simple contact damage: any touch with a player hurts (with a per-player cooldown).
    private void TryContactDamage(Collider2D other)
    {
        if (!IsServer || !IsSpawned) return;
        if (state == State.Charge) return;          // the charge has its own hit logic
        if (!other.CompareTag("Player")) return;

        int key = other.transform.root.GetInstanceID();
        if (nextContactHitTime.TryGetValue(key, out float next) && Time.time < next)
            return;

        nextContactHitTime[key] = Time.time + contactDamageInterval;

        IDamageable damageable = other.GetComponentInParent<IDamageable>();
        if (damageable == null) return;

        damageable.TakeDamage(new DamageInfo(contactDamage, damageType));
    }

    private void OnCollisionEnter2D(Collision2D col)
    {
        TryContactDamage(col.collider);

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

    // Works too if the boar's collider is a trigger
    private void OnTriggerStay2D(Collider2D other)
    {
        TryContactDamage(other);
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
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            return null;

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
[Header("Gizmos")]
    [SerializeField] private bool alwaysDrawGizmos = false;

    private void OnDrawGizmos()
    {
        if (alwaysDrawGizmos)
            DrawAllGizmos();
    }

    private void OnDrawGizmosSelected()
    {
        if (!alwaysDrawGizmos)
            DrawAllGizmos();
    }

    private void DrawAllGizmos()
    {
        Vector2 pos = Application.isPlaying && rb != null ? rb.position : (Vector2)transform.position;
        float facingSign = Application.isPlaying ? (facingRight.Value ? 1f : -1f) : 1f;

        // 1. Wykrywanie szarży + min dystans
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(pos, detectRadius);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(pos, minChargeDistance);

        // 2. Wykrywanie skoku
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(pos, jumpDetectRadius);

        // 3. Tolerancja Y dla szarży
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.75f);
        Gizmos.DrawLine(new Vector3(pos.x - 1.5f, pos.y + maxChargeHeightDiff, 0f),
                        new Vector3(pos.x + 1.5f, pos.y + maxChargeHeightDiff, 0f));
        Gizmos.DrawLine(new Vector3(pos.x - 1.5f, pos.y - maxChargeHeightDiff, 0f),
                        new Vector3(pos.x + 1.5f, pos.y - maxChargeHeightDiff, 0f));

        // 4. Strefa patrolu
        float basePatrolX = Application.isPlaying ? spawnX : pos.x;
        float leftBound = basePatrolX - patrolRange;
        float rightBound = basePatrolX + patrolRange;
        Gizmos.color = Color.green;
        Gizmos.DrawLine(new Vector3(leftBound, pos.y, 0f), new Vector3(rightBound, pos.y, 0f));
        Gizmos.DrawWireCube(new Vector3(leftBound, pos.y, 0f), Vector3.one * 0.2f);
        Gizmos.DrawWireCube(new Vector3(rightBound, pos.y, 0f), Vector3.one * 0.2f);

        if (Application.isPlaying && state == State.Idle && !isJumpingToTarget)
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 1f);
            Gizmos.DrawSphere(new Vector3(patrolTargetX, pos.y, 0f), 0.14f);
        }

        // 5. Ground check
        if (col2D != null)
        {
            Vector2 bottomCenter = new Vector2(col2D.bounds.center.x, col2D.bounds.min.y + 0.02f);
            float width = Mathf.Max(col2D.bounds.size.x * 0.7f, 0.1f);
            Vector2 boxSize = new Vector2(width, 0.05f);
            bool grounded = Application.isPlaying && Application.isFocused
                ? Physics2D.BoxCast(bottomCenter, boxSize, 0f, Vector2.down, groundCheckDistance, groundMask).collider != null
                : false;

            Gizmos.color = grounded ? Color.green : Color.red;
            Gizmos.DrawWireCube(bottomCenter + Vector2.down * groundCheckDistance, boxSize);
        }

        // 6. Step check (przed dzikiem)
        Vector2 stepOrigin = pos + Vector2.up * 0.2f;
        Vector2 stepEnd = stepOrigin + Vector2.right * (facingSign * stepCheckDistance);
        bool hasStep = Application.isPlaying
            ? Physics2D.Raycast(stepOrigin, Vector2.right * facingSign, stepCheckDistance, obstacleMask).collider != null
            : false;
        Gizmos.color = hasStep ? new Color(1f, 0.6f, 0f) : Color.gray;
        Gizmos.DrawLine(stepOrigin, stepEnd);
        Gizmos.DrawWireSphere(stepEnd, 0.08f);

        // 7. Ceiling check (nad dzikiem)
        Vector2 ceilEnd = pos + Vector2.up * ceilingCheckHeight;
        bool hasCeiling = Application.isPlaying
            ? Physics2D.Raycast(pos, Vector2.up, ceilingCheckHeight, obstacleMask).collider != null
            : false;
        Gizmos.color = hasCeiling ? Color.red : new Color(0.7f, 0.3f, 1f);
        Gizmos.DrawLine(pos, ceilEnd);
        Gizmos.DrawWireSphere(ceilEnd, 0.08f);

        // 8. Aktywny cel / skok / szarża w trakcie gry
        if (Application.isPlaying)
        {
            if (target != null)
            {
                Gizmos.color = Color.magenta;
                Gizmos.DrawLine(pos, target.position);
            }

            if (isJumpingToTarget)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawSphere(new Vector3(jumpTargetX, pos.y, 0f), 0.16f);
                if (jumpTarget != null)
                    Gizmos.DrawLine(pos, jumpTarget.position);
            }

            if (state == State.Charge)
            {
                Gizmos.color = new Color(1f, 0.2f, 0.2f);
                Vector2 chargeEnd = pos + Vector2.right * (chargeDirX * Mathf.Max(chargeDist - traveled, 0f));
                Gizmos.DrawLine(pos, chargeEnd);
            }
        }
    }
}