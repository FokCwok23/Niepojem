using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;
using TMPro;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(NetworkObject))]
public class PortalReadySystem : NetworkBehaviour
{
    [Header("Interaction Settings")]
    [SerializeField, Min(0.1f)]
    private float interactionRange = 3f;

    [Header("UI")]
    [SerializeField] private TMP_Text readyText;

    // ==============================
    // NETWORK STATE
    // ==============================

    public NetworkVariable<int> ReadyCount = new(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    public NetworkVariable<int> RequiredCount = new(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    public NetworkVariable<bool> IsLocked = new(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    // ==============================
    // SERVER STATE
    // ==============================

    private readonly HashSet<ulong> readyPlayers = new();
    private readonly List<ulong> invalidPlayers = new();

    public event System.Action AllPlayersReady;

    // ==============================
    // NETWORK LIFECYCLE
    // ==============================

    public override void OnNetworkSpawn()
    {
        ReadyCount.OnValueChanged += OnCountChanged;
        RequiredCount.OnValueChanged += OnCountChanged;
        IsLocked.OnValueChanged += OnLockChanged;

        if (IsServer)
        {
            readyPlayers.Clear();

            ReadyCount.Value = 0;
            IsLocked.Value = false;

            RefreshRequiredCount();
        }

        RefreshUI();
    }

    public override void OnNetworkDespawn()
    {
        ReadyCount.OnValueChanged -= OnCountChanged;
        RequiredCount.OnValueChanged -= OnCountChanged;
        IsLocked.OnValueChanged -= OnLockChanged;

        readyPlayers.Clear();
        invalidPlayers.Clear();

        base.OnNetworkDespawn();
    }

    // ==============================
    // UPDATE
    // ==============================

    private void Update()
    {
        if (!IsSpawned)
            return;

        if (IsClient)
            HandleLocalInput();

        if (IsServer && !IsLocked.Value)
            UpdateServerReadyState();
    }

    // ==============================
    // LOCAL INTERACTION
    // ==============================

    private void HandleLocalInput()
    {
        if (IsLocked.Value)
            return;

        if (Keyboard.current == null)
            return;

        if (!Keyboard.current.eKey.wasPressedThisFrame)
            return;

        var manager = NetworkManager.Singleton;

        if (manager == null)
            return;

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null)
            return;

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive)
            return;

        if (!IsPlayerInRange(player))
            return;

        ToggleReadyRpc();
    }

    // ==============================
    // SERVER INTERACTION
    // ==============================

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Everyone
    )]
    private void ToggleReadyRpc(
        RpcParams rpcParams = default)
    {
        if (!IsServer ||
            !IsSpawned ||
            IsLocked.Value)
            return;

        ulong clientId =
            rpcParams.Receive.SenderClientId;

        if (!IsValidParticipant(clientId))
            return;

        if (readyPlayers.Contains(clientId))
        {
            readyPlayers.Remove(clientId);

            Debug.Log(
                $"[Portal] Player {clientId} is not ready."
            );
        }
        else
        {
            readyPlayers.Add(clientId);

            Debug.Log(
                $"[Portal] Player {clientId} is ready."
            );
        }

        UpdateServerReadyState();
    }

    // ==============================
    // SERVER READY VALIDATION
    // ==============================

    private void UpdateServerReadyState()
    {
        if (!IsServer || IsLocked.Value)
            return;

        RefreshRequiredCount();

        invalidPlayers.Clear();

        foreach (ulong clientId in readyPlayers)
        {
            if (!IsValidParticipant(clientId))
                invalidPlayers.Add(clientId);
        }

        foreach (ulong clientId in invalidPlayers)
        {
            readyPlayers.Remove(clientId);
        }

        ReadyCount.Value = readyPlayers.Count;

        CheckAllPlayersReady();
    }

    private bool IsValidParticipant(ulong clientId)
    {
        var manager = NetworkManager.Singleton;

        if (manager == null)
            return false;

        if (!manager.ConnectedClients.TryGetValue(
            clientId, out var client))
            return false;

        NetworkObject player = client.PlayerObject;

        if (player == null || !player.IsSpawned)
            return false;

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive)
            return false;

        return IsPlayerInRange(player);
    }

    // ==============================
    // DISTANCE VALIDATION
    // ==============================

    private bool IsPlayerInRange(NetworkObject player)
    {
        if (player == null)
            return false;

        float distance = Vector2.Distance(
            player.transform.position,
            transform.position
        );

        if (float.IsNaN(distance) ||
            float.IsInfinity(distance))
            return false;

        return distance <= interactionRange;
    }

    // ==============================
    // REQUIRED PLAYERS
    // ==============================

    private void RefreshRequiredCount()
    {
        if (!IsServer)
            return;

        var manager = NetworkManager.Singleton;

        if (manager == null)
        {
            RequiredCount.Value = 0;
            return;
        }

        RequiredCount.Value =
            manager.ConnectedClientsList.Count;
    }

    // ==============================
    // ALL PLAYERS READY
    // ==============================

    private void CheckAllPlayersReady()
    {
        if (!IsServer ||
            IsLocked.Value ||
            RequiredCount.Value <= 0)
            return;

        if (ReadyCount.Value != RequiredCount.Value)
            return;

        // Do not lock until a transition handler is connected.

        if (AllPlayersReady == null)
            return;

        IsLocked.Value = true;

        Debug.Log(
            "[Portal] All players are ready!"
        );

        AllPlayersReady.Invoke();
    }

    // ==============================
    // TRANSITION VALIDATION
    // ==============================

    public bool AreAllPlayersStillReady()
    {
        if (!IsServer || !IsSpawned)
            return false;

        var manager = NetworkManager.Singleton;

        if (manager == null)
            return false;

        if (readyPlayers.Count == 0 ||
            readyPlayers.Count !=
                manager.ConnectedClientsList.Count)
            return false;

        foreach (var client in manager.ConnectedClientsList)
        {
            if (!readyPlayers.Contains(client.ClientId) ||
                !IsValidParticipant(client.ClientId))
                return false;
        }

        return true;
    }

    // ==============================
    // RESET READY STATE
    // ==============================

    public void ResetReadyState()
    {
        if (!IsServer || !IsSpawned)
            return;

        readyPlayers.Clear();
        invalidPlayers.Clear();

        ReadyCount.Value = 0;

        RefreshRequiredCount();

        IsLocked.Value = false;

        Debug.Log("[Portal] Ready state reset.");
    }

    // ==============================
    // UI EVENTS
    // ==============================

    private void OnCountChanged(
        int previous,
        int current)
    {
        RefreshUI();
    }

    private void OnLockChanged(
        bool previous,
        bool current)
    {
        RefreshUI();
    }

    // ==============================
    // UI REFRESH
    // ==============================

    private void RefreshUI()
    {
        if (readyText == null)
            return;

        if (IsLocked.Value)
        {
            readyText.text = "Preparing...";
            readyText.color = Color.yellow;
            return;
        }

        readyText.text =
            $"Ready: {ReadyCount.Value}/{RequiredCount.Value}";

        if (RequiredCount.Value > 0 &&
            ReadyCount.Value == RequiredCount.Value)
        {
            readyText.color = Color.green;
        }
        else
        {
            readyText.color = Color.white;
        }
    }

    #if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        // Matches Vector2.Distance on the 2D XY plane
        Handles.color = IsLocked != null && IsLocked.Value ? Color.red : Color.green;
        Handles.DrawWireDisc(transform.position, Vector3.forward, interactionRange);
    }
#endif
}