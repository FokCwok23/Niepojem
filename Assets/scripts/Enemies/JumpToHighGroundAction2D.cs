using UnityEngine;

/// <summary>
/// While patrolling towards a player standing on a higher ledge, jump up onto it.
/// Runs at a lower priority than attacks. Uses Mob2D.ObstacleMask for the step/ceiling checks.
/// </summary>
public class JumpToHighGroundAction2D : MobAction2D
{
    [Header("Detection")]
    [SerializeField] private float jumpDetectRadius = 7.5f;
    [SerializeField] private float minHorizontalDistance = 1.2f;
    [SerializeField] private float minHeightDiff = 0.8f;
    [SerializeField] private float maxHeightDiff = 4.5f;
    [SerializeField] private float stepCheckDistance = 1.6f;
    [SerializeField] private float ceilingCheckHeight = 1.5f;

    [Header("Jump")]
    [SerializeField] private float jumpVelocity = 6.5f;
    [SerializeField] private float maxHorizontalSpeed = 4.2f;
    [SerializeField] private float landingLead = 0.25f;
    [SerializeField] private float maxAirTime = 3f;

    private Transform candidate;
    private Transform jumpTarget;
    private float jumpTargetX;
    private float startTime;
    private float estimatedAirTime;

    public override bool CanStart()
    {
        if (!mob.IsGrounded()) return false;

        candidate = mob.FindNearestPlayer(jumpDetectRadius, t =>
        {
            float h = t.position.y - rb.position.y;
            return h >= minHeightDiff && h <= maxHeightDiff
                && mob.HorizontalDistance(t.position) >= minHorizontalDistance;
        });
        if (candidate == null) return false;

        float dir = Mathf.Sign(candidate.position.x - rb.position.x);
        float vx = rb.linearVelocity.x;

        // Only jump when already walking towards the player (not retreating)
        if (Mathf.Abs(vx) < 0.05f || Mathf.Sign(vx) != dir) return false;

        Vector2 origin = rb.position;
        if (Physics2D.Raycast(origin + Vector2.up * 0.2f, Vector2.right * dir, stepCheckDistance, mob.ObstacleMask).collider == null)
            return false;
        if (Physics2D.Raycast(origin, Vector2.up, ceilingCheckHeight, mob.ObstacleMask).collider != null)
            return false;

        return true;
    }

    public override void OnBegin()
    {
        jumpTarget = candidate;
        float dir = Mathf.Sign(jumpTarget.position.x - rb.position.x);
        mob.Face(dir > 0f);
        mob.SetWalking(true);

        float gravity = Mathf.Abs(Physics2D.gravity.y * rb.gravityScale);
        estimatedAirTime = gravity > 0.01f ? Mathf.Clamp(2f * jumpVelocity / gravity, 0.25f, 1.4f) : 0.6f;

        jumpTargetX = jumpTarget.position.x + dir * landingLead;
        startTime = Time.fixedTime;

        float vx = Mathf.Clamp((jumpTargetX - rb.position.x) / estimatedAirTime,
                               -maxHorizontalSpeed, maxHorizontalSpeed);
        rb.linearVelocity = new Vector2(vx, jumpVelocity);
    }

    public override void OnUpdate()
    {
        float elapsed = Time.fixedTime - startTime;
        bool landed = elapsed > 0.1f && rb.linearVelocity.y <= 0.05f && mob.IsGrounded();
        if (landed || elapsed > maxAirTime) Finish();
    }

    public override void OnFixedUpdate()
    {
        if (jumpTarget != null)
        {
            float dir = Mathf.Sign(jumpTarget.position.x - rb.position.x);
            jumpTargetX = jumpTarget.position.x + dir * landingLead;
        }

        float remainingTime = Mathf.Max(estimatedAirTime - (Time.fixedTime - startTime), Time.fixedDeltaTime);
        float remainingX = jumpTargetX - rb.position.x;

        if (Mathf.Abs(remainingX) > 0.08f)
        {
            float desiredVx = Mathf.Clamp(remainingX / remainingTime, -maxHorizontalSpeed, maxHorizontalSpeed);
            if (Mathf.Sign(desiredVx) == Mathf.Sign(remainingX))
            {
                mob.Face(desiredVx > 0f);
                rb.linearVelocity = new Vector2(desiredVx, rb.linearVelocity.y);
            }
        }
        else
        {
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        }
    }

    public override void OnEnd() => jumpTarget = null;

    public override void DrawGizmos()
    {
        Vector2 pos = mob.Pos;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(pos, jumpDetectRadius);

        float facing = Application.isPlaying ? (mob.FacingRight ? 1f : -1f) : 1f;
        Vector2 stepOrigin = pos + Vector2.up * 0.2f;
        Gizmos.color = new Color(1f, 0.6f, 0f);
        Gizmos.DrawLine(stepOrigin, stepOrigin + Vector2.right * (facing * stepCheckDistance));
        Gizmos.color = new Color(0.7f, 0.3f, 1f);
        Gizmos.DrawLine(pos, pos + Vector2.up * ceilingCheckHeight);

        if (Application.isPlaying && jumpTarget != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawSphere(new Vector3(jumpTargetX, pos.y, 0f), 0.16f);
        }
    }
}
