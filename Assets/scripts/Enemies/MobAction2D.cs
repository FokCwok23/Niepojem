using UnityEngine;

/// <summary>
/// Base class for anything a Mob2D can "do" besides patrolling: attacks, jumps, special moves.
/// Put subclasses on the same GameObject as Mob2D.
///
/// Lifecycle (server only):
///   CanStart() -> OnBegin() -> OnUpdate()/OnFixedUpdate() ... -> Finish() -> OnEnd() -> cooldown
///
/// Phases are ints (1, 2, 3...; 0 = none). Phase N maps to PhaseAnimBools[N-1], so the Animator
/// bool is set on every client automatically. Use null/"" for phases without an animation.
/// </summary>
[RequireComponent(typeof(Mob2D))]
public abstract class MobAction2D : MonoBehaviour
{
    [Header("Action")]
    [Tooltip("Higher = evaluated first.")]
    [SerializeField] private int priority = 0;
    [Tooltip("Seconds after the action FINISHES before it can start again.")]
    [SerializeField] private float cooldown = 3f;

    protected Mob2D mob;
    protected Rigidbody2D rb;

    public int Priority => priority;
    public float CooldownLeft { get; private set; }
    public bool IsReady => CooldownLeft <= 0f;

    // ----- optional metadata -----
    public virtual string[] PhaseAnimBools => System.Array.Empty<string>();
    public virtual bool ShakeInPhase(int phase) => false;
    /// <summary>Return true while the action handles its own damage (mob's touch damage is skipped).</summary>
    public virtual bool SuppressContactDamage => false;

    // ----- to implement -----
    public abstract bool CanStart();
    public abstract void OnBegin();

    // ----- to override when needed (all server-only) -----
    public virtual void OnUpdate() { }
    public virtual void OnFixedUpdate() { }
    public virtual void OnMobCollisionEnter(Collision2D col) { }
    public virtual void OnEnd() { }
    public virtual void DrawGizmos() { }

    // ----- helpers -----
    protected void SetPhase(int phase) => mob.SetActionPhase(phase);
    protected void Finish() => mob.EndAction(this);

    // ----- called by Mob2D -----
    internal void Init(Mob2D owner) { mob = owner; rb = owner.Body; }
    internal void TickCooldown(float dt) { if (CooldownLeft > 0f) CooldownLeft -= dt; }
    internal void StartCooldown() => CooldownLeft = cooldown;
}
