
using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerMovement : NetworkBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 8f;
    [SerializeField] private float acceleration = 70f;
    [SerializeField] private float deceleration = 90f;
    [SerializeField, Range(0f, 1f)] private float airControl = 0.6f;

    [Header("Jump")]
    [SerializeField] private float jumpForce = 12f;
    [SerializeField] private float coyoteTime = 0.1f;
    [SerializeField] private float jumpBufferTime = 0.1f;
    [SerializeField, Range(0f, 1f)] private float jumpCutMultiplier = 0.5f;
    [SerializeField] private int extraJumps = 1;
    [SerializeField] private float extraJumpForce = 10f;

    [Header("Gravity")]
    [SerializeField] private float baseGravity = 3f;
    [SerializeField] private float fallGravityMultiplier = 1.8f;
    [SerializeField] private float maxFallSpeed = 20f;

    [Header("Ground Check")]
    [SerializeField] private Transform groundCheck;
    [SerializeField] private float groundCheckRadius = 0.15f;
    [SerializeField] private LayerMask groundLayer;

    private Rigidbody2D rb;

    private float moveInput;
    private bool isGrounded;
    private bool wasGrounded;
    private float coyoteCounter;
    private float jumpBufferCounter;
    private int extraJumpsLeft;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsOwner)
            return;

        rb.gravityScale = baseGravity;
        extraJumpsLeft = extraJumps;
    }

    private void Update()
    {
        // Sterowanie wyłącznie własnym graczem
        if (!IsSpawned || !IsOwner)
    return;

if (PauseMenu.IsPaused)
{
    moveInput = 0f;
    return;
}

        moveInput = Input.GetAxisRaw("Horizontal");

        isGrounded = Physics2D.OverlapCircle(
            groundCheck.position,
            groundCheckRadius,
            groundLayer
        ) != null && rb.linearVelocity.y <= 0.01f;

        // Reset dodatkowych skoków po lądowaniu
        if (isGrounded && !wasGrounded)
        {
            extraJumpsLeft = extraJumps;
        }

        // Coyote time
        if (isGrounded)
        {
            coyoteCounter = coyoteTime;
        }
        else
        {
            coyoteCounter -= Time.deltaTime;
        }

        // Jump buffer
        if (Input.GetKeyDown(KeyCode.Space))
        {
            jumpBufferCounter = jumpBufferTime;
        }
        else
        {
            jumpBufferCounter -= Time.deltaTime;
        }

        // Skok podstawowy i dodatkowy
        if (jumpBufferCounter > 0f)
        {
            if (coyoteCounter > 0f)
            {
                Jump(jumpForce);
                coyoteCounter = 0f;
            }
            else if (extraJumpsLeft > 0)
            {
                Jump(extraJumpForce);
                extraJumpsLeft--;
            }
        }

        // Skrócenie skoku po puszczeniu spacji
        if (Input.GetKeyUp(KeyCode.Space) &&
            rb.linearVelocity.y > 0f)
        {
            rb.linearVelocity = new Vector2(
                rb.linearVelocity.x,
                rb.linearVelocity.y * jumpCutMultiplier
            );
        }

        wasGrounded = isGrounded;
    }

    private void FixedUpdate()
    {
        // Fizyka wyłącznie własnego gracza
        if (!IsSpawned || !IsOwner)
            return;

        HandleHorizontalMovement();
        HandleGravity();
    }

    private void Jump(float force)
    {
        rb.linearVelocity = new Vector2(
            rb.linearVelocity.x,
            force
        );

        jumpBufferCounter = 0f;
        isGrounded = false;
    }

    private void HandleHorizontalMovement()
    {
        float targetSpeed = moveInput * moveSpeed;

        float rate = Mathf.Abs(targetSpeed) > 0.01f
            ? acceleration
            : deceleration;

        if (!isGrounded)
            rate *= airControl;

        float movement = Mathf.MoveTowards(
            rb.linearVelocity.x,
            targetSpeed,
            rate * Time.fixedDeltaTime
        );

        rb.linearVelocity = new Vector2(
            movement,
            rb.linearVelocity.y
        );
    }

    private void HandleGravity()
    {
        rb.gravityScale = rb.linearVelocity.y < 0f
            ? baseGravity * fallGravityMultiplier
            : baseGravity;

        if (rb.linearVelocity.y < -maxFallSpeed)
        {
            rb.linearVelocity = new Vector2(
                rb.linearVelocity.x,
                -maxFallSpeed
            );
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (groundCheck != null)
        {
            Gizmos.color = Color.green;

            Gizmos.DrawWireSphere(
                groundCheck.position,
                groundCheckRadius
            );
        }
    }
}
