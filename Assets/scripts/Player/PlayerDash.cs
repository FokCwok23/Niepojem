using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(PlayerMovement))]
public class PlayerDash : NetworkBehaviour
{
    [Header("Input")]
    [SerializeField] private KeyCode dashLeftKey = KeyCode.Q;
    [SerializeField] private KeyCode dashRightKey = KeyCode.E;

    [Header("Dash")]
    [SerializeField] private float dashSpeed = 26f;
    [SerializeField] private float dashDuration = 0.18f;          // jak długo trwa jeden dash
    [SerializeField, Range(0f, 1f)]
    private float exitVelocityMultiplier = 0.3f;                  // ile prędkości poziomej zostaje po dashu
    [SerializeField] private float cooldown = 0.4f;               // liczony od końca dasha

    [Header("Stamina")]
    [SerializeField, Min(0)] private int staminaCost = 5;        // jednorazowy koszt dasha

    [Header("Spin")]
    [Tooltip("Najlepiej osobny child z grafiką. Jeśli puste, kręci się cały obiekt gracza.")]
    [SerializeField] private Transform rotateTarget;

    private Rigidbody2D rb;
    private PlayerStats playerStats;
    private PlayerMovement movement;

    // Stan serwera (0 = brak dasha, 1 = w prawo, -1 = w lewo)
    private readonly NetworkVariable<int> dashDirNet = new(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);
    private bool serverDashing;
    private float serverDashTimer;

    // Stan właściciela
    private bool localDashing;
    private bool requestPending;
    private int dashDirection = 1;
    private float localDashTimer;
    private float cooldownTimer;

    // Obrót
    private bool spinning;
    private bool spinFinishing;
    private float spinAngle;
    private float spinTarget;
    private float spinSign = 1f;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        playerStats = GetComponent<PlayerStats>();
        movement = GetComponent<PlayerMovement>();

        if (rotateTarget == null)
            rotateTarget = transform;
    }

    public override void OnNetworkDespawn()
    {
        movement.IsDashLocked = false;
        ResetSpin();
    }

    private void Update()
    {
        if (!IsSpawned)
            return;

        if (IsOwner)
            HandleOwnerInput();

        if (IsServer)
            HandleServerDash();

        UpdateSpin();
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsOwner || !localDashing)
            return;

        // Czysto poziomy dash, bez grawitacji
        rb.gravityScale = 0f;
        rb.linearVelocity = new Vector2(dashDirection * dashSpeed, 0f);
    }

    // ---------------- OWNER ----------------

    private void HandleOwnerInput()
    {
        cooldownTimer -= Time.deltaTime;

        if (PauseMenu.IsPaused ||
            !playerStats.IsInitialized.Value ||
            playerStats.IsDead.Value || playerStats.CombatStunned.Value)
        {
            if (localDashing)
                EndDash(true);
            return;
        }

        if (localDashing)
        {
            localDashTimer -= Time.deltaTime;

            if (localDashTimer <= 0f)
                EndDash(false); // serwer ma własny timer

            return;
        }

        if (requestPending || cooldownTimer > 0f)
            return;

        int dir = 0;

        if (Input.GetKeyDown(dashLeftKey))
            dir = -1;
        else if (Input.GetKeyDown(dashRightKey))
            dir = 1;

        if (dir == 0)
            return;

        if (playerStats.CurrentStamina.Value < staminaCost)
            return;

        dashDirection = dir;
        requestPending = true;
        RequestDashRpc(dir);
    }

    private void BeginDash()
    {
        localDashing = true;
        localDashTimer = dashDuration;
        movement.IsDashLocked = true;
        movement.SetFacingRight(dashDirection > 0);
    }

    private void EndDash(bool notifyServer)
    {
        localDashing = false;
        movement.IsDashLocked = false;
        cooldownTimer = cooldown;

        rb.linearVelocity = new Vector2(
            rb.linearVelocity.x * exitVelocityMultiplier,
            rb.linearVelocity.y
        );

        if (notifyServer)
            StopDashRpc();
    }

    // ---------------- RPC ----------------

    [Rpc(SendTo.Server)]
    private void RequestDashRpc(int direction, RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        bool ok =
            (direction == 1 || direction == -1) &&
            !serverDashing &&
            playerStats.IsInitialized.Value &&
            !playerStats.IsDead.Value && !playerStats.CombatStunned.Value &&
            playerStats.CurrentStamina.Value >= staminaCost &&
            (staminaCost == 0 || playerStats.UseStamina(staminaCost));

        if (ok)
        {
            serverDashing = true;
            serverDashTimer = dashDuration;
            dashDirNet.Value = direction;
        }

        DashResultRpc(ok);
    }

    [Rpc(SendTo.Owner)]
    private void DashResultRpc(bool approved)
    {
        requestPending = false;

        if (approved)
            BeginDash();
    }

    [Rpc(SendTo.Server)]
    private void StopDashRpc(RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        ServerStopDash();
    }

    // Serwer przerwał dash (śmierć)
    [Rpc(SendTo.Owner)]
    private void DashEndedRpc()
    {
        if (localDashing)
            EndDash(false);
    }

    // ---------------- SERVER ----------------

    private void HandleServerDash()
    {
        if (!serverDashing)
            return;

        if (playerStats.IsDead.Value || playerStats.CombatStunned.Value)
        {
            ServerStopDash();
            DashEndedRpc();
            return;
        }

        serverDashTimer -= Time.deltaTime;

        if (serverDashTimer <= 0f)
            ServerStopDash();
    }

    private void ServerStopDash()
    {
        serverDashing = false;
        dashDirNet.Value = 0;
    }

    // ---------------- SPIN (wszyscy klienci) ----------------

    private void UpdateSpin()
    {
        if (rotateTarget == null)
            return;

        bool wantSpin = IsOwner ? localDashing : dashDirNet.Value != 0;

        // Jeden pełny obrót trwa tyle co dash
        float speed = 360f / Mathf.Max(0.01f, dashDuration);

        if (wantSpin)
        {
            int dir = IsOwner ? dashDirection : dashDirNet.Value;

            if (!spinning)
            {
                spinning = true;
                spinAngle = 0f;
                spinSign = dir >= 0 ? 1f : -1f; // w prawo = zgodnie z zegarem, w lewo = przeciwnie
            }

            spinFinishing = false;
            spinAngle += speed * Time.deltaTime;
        }
        else if (spinning)
        {
            // Dokończ obrót do pełnych 360°
            if (!spinFinishing)
            {
                spinFinishing = true;
                spinTarget = Mathf.Ceil(spinAngle / 360f) * 360f;
            }

            spinAngle = Mathf.Min(spinAngle + speed * Time.deltaTime, spinTarget);

            if (spinAngle >= spinTarget)
            {
                ResetSpin();
                return;
            }
        }
        else
        {
            return;
        }

        rotateTarget.localRotation = Quaternion.Euler(0f, 0f, -spinAngle * spinSign);
    }

    private void ResetSpin()
    {
        spinning = false;
        spinFinishing = false;
        spinAngle = 0f;

        if (rotateTarget != null)
            rotateTarget.localRotation = Quaternion.identity;
    }
}