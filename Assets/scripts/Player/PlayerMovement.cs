using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(PlayerStats))]
public class PlayerMovement : NetworkBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 8f;
    [SerializeField] private float acceleration = 70f;
    [SerializeField] private float deceleration = 90f;
    [SerializeField, Range(0f, 1f)]
    private float airControl = 0.6f;

    [Header("Jump")]
    [SerializeField] private float jumpForce = 15f;
    [SerializeField] private float coyoteTime = 0.1f;
    [SerializeField] private float jumpBufferTime = 0.1f;
    [SerializeField, Range(0f, 1f)]
    private float jumpCutMultiplier = 0.5f;
    [SerializeField] private int extraJumps = 1;
    [SerializeField] private float extraJumpForce = 15f;

    [Header("Jump Stamina Cost")]
    [SerializeField, Min(0)]
    private int jumpStaminaCost = 0;

    [SerializeField, Min(0)]
    private int extraJumpStaminaCost = 3;

    [Header("Gravity")]
    [SerializeField] private float baseGravity = 3f;
    [SerializeField] private float fallGravityMultiplier = 1.8f;
    [SerializeField] private float maxFallSpeed = 20f;

    [Header("Ground Check")]
    [SerializeField] private Transform groundCheck;
    [SerializeField] private float groundCheckRadius = 0.15f;
    [SerializeField] private LayerMask groundLayer;

    [Header("Weapon")]
    [SerializeField] private FloatingSword2D sword;
    [SerializeField] private KeyCode attackKey = KeyCode.Mouse0;

    private bool facingRight = true;

    private Rigidbody2D rb;
    private PlayerStats playerStats;

    private float moveInput;
    private bool isGrounded;
    private bool wasGrounded;
    private float coyoteCounter;
    private float jumpBufferCounter;
    private int extraJumpsLeft;

    public bool IsGrounded => isGrounded;

    // Ustawiane przez PlayerDash - blokuje normalny ruch na czas dasha
    public bool IsDashLocked { get; set; }
    public event System.Action OnJumped;
    public event System.Action<float> OnLanded;   // argument = prędkość uderzenia
    private float lastVelocityY;
    public void SetFacingRight(bool right) => facingRight = right;

    private bool jumpRequestPending;
    private float knockbackUntil;
    public void ApplyCombatKnockback(Vector2 impulse)
    {
        if(!IsOwner||!IsSpawned)return;
        rb.linearVelocity+=impulse;knockbackUntil=Time.time+.15f;
    }

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        playerStats = GetComponent<PlayerStats>();
        if (sword == null)
         sword = GetComponentInChildren<FloatingSword2D>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsOwner)
            return;

        rb.gravityScale = baseGravity;
        extraJumpsLeft = extraJumps;
        jumpRequestPending = false;
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner)
            return;

        if (PauseMenu.IsPaused ||
            !playerStats.IsInitialized.Value ||
            playerStats.IsDead.Value || playerStats.CombatStunned.Value)
        {
            moveInput = 0f;
            jumpBufferCounter = 0f;
            return;
        }

        // Podczas dasha nie obsługujemy skoków ani ground checku
        if (IsDashLocked)
        {
            jumpBufferCounter = 0f;
            wasGrounded = false; // po dashu lądowanie znowu zresetuje extra jumpy
            return;
        }

        moveInput = Input.GetAxisRaw("Horizontal");

        // Ground check

        isGrounded = Physics2D.OverlapCircle(
            groundCheck.position,
            groundCheckRadius,
            groundLayer
        ) != null && rb.linearVelocity.y <= 0.01f;

        // Reset extra jumps after landing

        if (isGrounded && !wasGrounded)
        {
            extraJumpsLeft = extraJumps;
            OnLanded?.Invoke(Mathf.Abs(lastVelocityY));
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

        // Jump request

        if (jumpBufferCounter > 0f &&
            !jumpRequestPending)
        {
            if (coyoteCounter > 0f)
            {
                RequestJump(false);
            }
            else if (extraJumpsLeft > 0)
            {
                RequestJump(true);
            }
        }

        // Variable jump height

        if (Input.GetKeyUp(KeyCode.Space) &&
            rb.linearVelocity.y > 0f)
        {
            rb.linearVelocity = new Vector2(
                rb.linearVelocity.x,
                rb.linearVelocity.y * jumpCutMultiplier
            );
        }
        lastVelocityY = rb.linearVelocity.y;
        wasGrounded = isGrounded;
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsOwner)
            return;

        if (!playerStats.IsInitialized.Value)
            return;

        if (playerStats.IsDead.Value || playerStats.CombatStunned.Value)
        {
            rb.linearVelocity = new Vector2(
                0f,
                rb.linearVelocity.y
            );

            HandleGravity();
            return;
        }

        if (moveInput > 0.01f) facingRight = true;
        else if (moveInput < -0.01f) facingRight = false;

        if (sword != null)
        {
            sword.SetFacing(facingRight);

            if (Input.GetKeyDown(attackKey))
                sword.TryAttack();
        }

        // Podczas dasha ruch i grawitację przejmuje PlayerDash
        if (IsDashLocked)
            return;

        if(Time.time>=knockbackUntil) HandleHorizontalMovement();
        HandleGravity();
    }

    // Request jump

    private void RequestJump(bool isExtraJump)
    {
        int staminaCost = isExtraJump
            ? extraJumpStaminaCost
            : jumpStaminaCost;

        jumpBufferCounter = 0f;

        if (playerStats.CurrentStamina.Value < staminaCost)
            return;

        if (jumpRequestPending)
            return;

        jumpRequestPending = true;

        // Host / Singleplayer

        if (IsServer)
        {
            bool approved = TryConsumeJumpStamina(isExtraJump);

            CompleteJump(approved, isExtraJump);
            return;
        }

        // Multiplayer client

        RequestJumpRpc(isExtraJump);
    }

    // Server validates stamina

    [Rpc(SendTo.Server)]
    private void RequestJumpRpc(
        bool isExtraJump,
        RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        bool approved = TryConsumeJumpStamina(isExtraJump);

        JumpResultRpc(approved, isExtraJump);
    }

    private bool TryConsumeJumpStamina(bool isExtraJump)
    {
        if (!IsServer)
            return false;

        if (!playerStats.IsInitialized.Value ||
            playerStats.IsDead.Value || playerStats.CombatStunned.Value)
            return false;

        int staminaCost = isExtraJump
            ? extraJumpStaminaCost
            : jumpStaminaCost;

        if (staminaCost == 0)
            return true;

        return playerStats.UseStamina(staminaCost);
    }

    // Server sends jump result to owner

    [Rpc(SendTo.Owner)]
    private void JumpResultRpc(
        bool approved,
        bool isExtraJump)
    {
        CompleteJump(approved, isExtraJump);
    }

    private void CompleteJump(
        bool approved,
        bool isExtraJump)
    {
        jumpRequestPending = false;

        if (!approved || !IsOwner)
            return;

        if (playerStats.IsDead.Value || playerStats.CombatStunned.Value)
            return;

        if (!isActiveAndEnabled)
            return;

        if (isExtraJump)
        {
            extraJumpsLeft = Mathf.Max(
                0,
                extraJumpsLeft - 1
            );

            Jump(extraJumpForce);
        }
        else
        {
            coyoteCounter = 0f;

            Jump(jumpForce);
        }

        // Space released before server response

        if (!Input.GetKey(KeyCode.Space))
        {
            rb.linearVelocity = new Vector2(
                rb.linearVelocity.x,
                rb.linearVelocity.y * jumpCutMultiplier
            );
        }
    }

    private void Jump(float force)
    {
        rb.linearVelocity = new Vector2(
            rb.linearVelocity.x,
            force
        );

        jumpBufferCounter = 0f;
        isGrounded = false;
        OnJumped?.Invoke();
    }

    private void HandleHorizontalMovement()
    {
        float targetSpeed = moveInput * moveSpeed * playerStats.MovementMultiplier.Value;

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