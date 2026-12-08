using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(PlayerStats))]
public class PlayerRevive : NetworkBehaviour
{
    [Header("Revive Settings")]

    [SerializeField, Min(0.1f)]
    private float reviveDuration = 5f;

    [SerializeField, Min(0.1f)]
    private float reviveRange = 2f;

    [SerializeField, Range(0.01f, 1f)]
    private float reviveHealthPercentage = 0.25f;

    [SerializeField]
    private KeyCode reviveKey = KeyCode.E;

    public NetworkVariable<bool> IsReviving = new(false);

    public NetworkVariable<float> ReviveProgress = new(0f);

    private PlayerStats playerStats;
    private PlayerStats reviveTarget;

    private int previousHealth;
    private float reviveTimer;

    private bool localReviveRequested;

    private void Awake()
    {
        playerStats = GetComponent<PlayerStats>();
    }

    private void Update()
    {
        if (!IsSpawned)
            return;

        if (IsOwner)
        {
            HandleReviveInput();
        }

        if (IsServer && IsReviving.Value)
        {
            UpdateRevive();
        }
    }

    // Local player input

    private void HandleReviveInput()
    {
        if (!playerStats.IsInitialized.Value ||
            !playerStats.IsAlive ||
            PauseMenu.IsPaused)
        {
            CancelLocalRevive();
            return;
        }

        if (!Input.GetKey(reviveKey))
        {
            CancelLocalRevive();
            return;
        }

        if (Input.GetKeyDown(reviveKey) &&
            !localReviveRequested)
        {
            PlayerStats target = FindNearestDownedPlayer();

            if (target == null)
                return;

            localReviveRequested = true;

            StartReviveRpc(
                target.NetworkObjectId
            );
        }
    }

    private void CancelLocalRevive()
    {
        if (!localReviveRequested)
            return;

        localReviveRequested = false;

        CancelReviveRpc();
    }

    // Find nearest downed player

    public PlayerStats FindNearestDownedPlayer()
    {
        PlayerStats[] players =
            FindObjectsByType<PlayerStats>(
                FindObjectsSortMode.None
            );

        PlayerStats nearestPlayer = null;

        float nearestDistance = reviveRange;

        foreach (PlayerStats player in players)
        {
            if (player == playerStats)
                continue;

            if (!player.IsSpawned ||
                !player.IsInitialized.Value ||
                !player.IsDowned)
                continue;

            float distance = Vector2.Distance(
                transform.position,
                player.transform.position
            );

            if (distance <= nearestDistance)
            {
                nearestDistance = distance;
                nearestPlayer = player;
            }
        }

        return nearestPlayer;
    }

    // Request revive

    [Rpc(SendTo.Server)]
    private void StartReviveRpc(
        ulong targetId,
        RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        if (!playerStats.IsInitialized.Value ||
            !playerStats.IsAlive ||
            IsReviving.Value)
            return;

        if (!NetworkManager.Singleton.SpawnManager
            .SpawnedObjects.TryGetValue(
                targetId,
                out NetworkObject targetObject))
            return;

        PlayerStats target =
            targetObject.GetComponent<PlayerStats>();

        if (target == null ||
            target == playerStats ||
            !target.IsInitialized.Value ||
            !target.IsDowned)
            return;

        float distance = Vector2.Distance(
            transform.position,
            target.transform.position
        );

        if (distance > reviveRange)
            return;

        reviveTarget = target;

        previousHealth =
            playerStats.CurrentHealth.Value;

        reviveTimer = 0f;

        ReviveProgress.Value = 0f;
        IsReviving.Value = true;

        Debug.Log("[Revive] Started reviving player.");
    }

    // Server-side revive progress

    private void UpdateRevive()
    {
        if (reviveTarget == null ||
            !reviveTarget.IsSpawned ||
            !reviveTarget.IsDowned ||
            !playerStats.IsAlive)
        {
            StopRevive();
            return;
        }

        // Cancel after receiving damage

        if (playerStats.CurrentHealth.Value <
            previousHealth)
        {
            StopRevive();
            return;
        }

        previousHealth =
            playerStats.CurrentHealth.Value;

        // Cancel when too far away

        float distance = Vector2.Distance(
            transform.position,
            reviveTarget.transform.position
        );

        if (distance > reviveRange)
        {
            StopRevive();
            return;
        }

        // Update progress

        reviveTimer += Time.deltaTime;

        ReviveProgress.Value = Mathf.Clamp01(
            reviveTimer / reviveDuration
        );

        if (reviveTimer >= reviveDuration)
        {
            reviveTarget.Revive(
                reviveHealthPercentage
            );

            Debug.Log("[Revive] Player revived!");

            StopRevive();
        }
    }

    // Cancel request

    [Rpc(SendTo.Server)]
    private void CancelReviveRpc(
        RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        StopRevive();
    }

    private void StopRevive()
    {
        if (!IsServer)
            return;

        reviveTarget = null;
        reviveTimer = 0f;

        IsReviving.Value = false;
        ReviveProgress.Value = 0f;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;

        Gizmos.DrawWireSphere(
            transform.position,
            reviveRange
        );
    }
}