using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using Unity.Collections;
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

    private readonly NetworkVariable<FixedString512Bytes> questBlockReason =
        new NetworkVariable<FixedString512Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public void SetQuestBlockReason(string reason)
    {
        if (!IsServer || !IsSpawned) return;
        string message = reason ?? "";
        if (System.Text.Encoding.UTF8.GetByteCount(message) > 509)
            message = "Quest requirements are not met.";
        questBlockReason.Value = new FixedString512Bytes(message);
        RefreshUI();
    }

    // ==============================
    // SERVER STATE
    // ==============================

    private NetworkList<ulong> readyPlayers;
    private DungeonPortal dungeonPortal;
    private HubReturnPortal returnPortal;
    private CityPortal cityPortal;
    private static readonly HashSet<PortalReadySystem> returnPortals = new HashSet<PortalReadySystem>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetReturnPortals() => returnPortals.Clear();
    private float nextMapTextRefresh;
    private readonly List<ulong> invalidPlayers = new();

    public event System.Action AllPlayersReady;

    // ==============================
    // NETWORK LIFECYCLE
    // ==============================

    private void Awake()
    {
        readyPlayers = new NetworkList<ulong>(null,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        dungeonPortal = GetComponent<DungeonPortal>();
        returnPortal = GetComponent<HubReturnPortal>();
        cityPortal = GetComponent<CityPortal>();
    }

    public string QuestBlockReason => questBlockReason.Value.ToString();

    public bool IsLocalReady => IsSpawned && NetworkManager.Singleton != null &&
        readyPlayers != null && readyPlayers.Contains(NetworkManager.Singleton.LocalClientId);

    public override void OnNetworkSpawn()
    {
        if (returnPortal != null) returnPortals.Add(this);
        ReadyCount.OnValueChanged += OnCountChanged;
        RequiredCount.OnValueChanged += OnCountChanged;
        IsLocked.OnValueChanged += OnLockChanged;
        questBlockReason.OnValueChanged += OnQuestBlockChanged;

        if (IsServer)
        {
            readyPlayers.Clear();

            ReadyCount.Value = 0;
            IsLocked.Value = false;
            questBlockReason.Value = default;

            RefreshRequiredCount();
        }

        RefreshUI();
    }

    public override void OnNetworkDespawn()
    {
        returnPortals.Remove(this);
        ReadyCount.OnValueChanged -= OnCountChanged;
        RequiredCount.OnValueChanged -= OnCountChanged;
        IsLocked.OnValueChanged -= OnLockChanged;
        questBlockReason.OnValueChanged -= OnQuestBlockChanged;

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

        // CityPortal owns W and individual transit. Never enter the party Ready pipeline.
        if (cityPortal != null)
        {
            if (IsClient && Time.unscaledTime >= nextMapTextRefresh)
            {
                nextMapTextRefresh = Time.unscaledTime + .2f;
                RefreshUI();
            }
            return;
        }

        if (IsClient)
        {
            HandleLocalInput();
            if (((dungeonPortal != null && dungeonPortal.UsesMapSelection) || returnPortal != null) &&
                Time.unscaledTime >= nextMapTextRefresh)
            {
                nextMapTextRefresh = Time.unscaledTime + 0.2f;
                RefreshUI();
            }
        }

        if (IsServer && !IsLocked.Value)
            UpdateServerReadyState();
    }

    // ==============================
    // LOCAL INTERACTION
    // ==============================

    private void HandleLocalInput()
    {
        if (IsLocked.Value || PauseMenu.IsPaused || Keyboard.current == null ||
            !Keyboard.current.wKey.wasPressedThisFrame ||
            Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed ||
            DungeonMapSelectionUI.IsOpen || !CanInteractLocally())
            return;

        if (dungeonPortal != null && dungeonPortal.UsesMapSelection)
        {
            // The station owns this input if its range overlaps the portal.
            if (dungeonPortal.CanSelectMapLocally()) return;

            string id = dungeonPortal.SelectedMapId;
            int index = dungeonPortal.FindMap(id);
            if (!IsLocalReady && (index < 0 ||
                !string.IsNullOrEmpty(dungeonPortal.GetMapBlockReason(index))))
                return;

            RequestMapReady(!IsLocalReady, id, dungeonPortal.SelectionRevision);
            return;
        }

        ToggleReadyRpc();
    }

    public bool CanInteractLocally()
    {
        if (!IsSpawned || !IsClient || NetworkManager.Singleton == null)
            return false;
        NetworkObject player = NetworkManager.Singleton.LocalClient?.PlayerObject;
        if (player == null || !player.IsSpawned) return false;
        PlayerStats stats = player.GetComponent<PlayerStats>();
        return stats != null && stats.IsInitialized.Value && stats.IsAlive && IsPlayerInRange(player) &&
            (!ExpeditionScenes.IsSafe(gameObject.scene.name) || SafeLocationTravel.IsPlayerInScene(player, gameObject.scene)) &&
            (returnPortal == null || IsNearestReturnPortal(player));
    }

    internal bool CanClientInteract(ulong clientId)
    {
        return IsServer && IsSpawned && IsValidParticipant(clientId);
    }

    private void RequestMapReady(bool desired, string displayedMapId, uint displayedRevision)
    {
        if (dungeonPortal == null || !dungeonPortal.UsesMapSelection ||
            IsLocked.Value || !CanInteractLocally())
            return;
        if (desired && !ItemDatabase.IsValidItemId(displayedMapId)) return;
        SetMapReadyRpc(new FixedString128Bytes(displayedMapId ?? ""), displayedRevision, desired);
    }

    // ==============================
    // SERVER INTERACTION
    // ==============================

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void SetMapReadyRpc(FixedString128Bytes expectedMapId, uint expectedSelectionRevision, bool desired, RpcParams rpc = default)
    {
        if (!IsServer || !IsSpawned || IsLocked.Value || dungeonPortal == null ||
            !dungeonPortal.UsesMapSelection)
            return;

        ulong clientId = rpc.Receive.SenderClientId;
        if (!IsValidParticipant(clientId)) return;

        // A delayed confirmation for a previous map must never ready a player for a new one.
        if (desired && (expectedSelectionRevision != dungeonPortal.SelectionRevision ||
            expectedMapId.ToString() != dungeonPortal.SelectedMapId ||
            !dungeonPortal.CanReadyForSelectedMap(out _)))
        {
            SetQuestBlockReason("Map selection or requirements changed. Confirm again.");
            return;
        }

        SetReady(clientId, desired);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ToggleReadyRpc(RpcParams rpcParams = default)
    {
        if (!IsServer || !IsSpawned || IsLocked.Value || cityPortal != null ||
            (dungeonPortal != null && dungeonPortal.UsesMapSelection))
            return;

        ulong clientId = rpcParams.Receive.SenderClientId;
        if (!IsValidParticipant(clientId)) return;
        SetReady(clientId, !readyPlayers.Contains(clientId));
    }

    private void SetReady(ulong clientId, bool desired)
    {
        if (desired && returnPortal != null && !returnPortal.CanReadyForObjective(out string reason))
        {
            SetQuestBlockReason(reason);
            return;
        }
        SetQuestBlockReason("");
        bool existing = readyPlayers.Contains(clientId);
        if (desired && !existing)
            readyPlayers.Add(clientId);
        else if (!desired && existing)
            readyPlayers.Remove(clientId);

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

        return IsPlayerInRange(player) &&
            (!ExpeditionScenes.IsSafe(gameObject.scene.name) || SafeLocationTravel.IsPlayerInScene(player, gameObject.scene)) &&
            (returnPortal == null || IsNearestReturnPortal(player));
    }

    // ==============================
    // DISTANCE VALIDATION
    // ==============================

    private bool IsNearestReturnPortal(NetworkObject player)
    {
        if (returnPortal == null) return true;
        float own = Vector2.Distance(player.transform.position, transform.position);
        foreach (var other in returnPortals)
        {
            if (other == null || other == this || !other.IsSpawned ||
                other.gameObject.scene != gameObject.scene || !other.IsPlayerInRange(player)) continue;
            float distance = Vector2.Distance(player.transform.position, other.transform.position);
            if (distance < own || (distance == own && other.NetworkObjectId < NetworkObjectId))
                return false;
        }
        return true;
    }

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

    private void OnQuestBlockChanged(FixedString512Bytes previous, FixedString512Bytes current)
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

        if (cityPortal != null)
        {
            readyText.text = cityPortal.GetLocalPrompt();
            readyText.color = Color.white;
            return;
        }

        if (IsLocked.Value)
        {
            readyText.text = "Preparing...";
            readyText.color = Color.yellow;
            return;
        }

        string prefix = "";
        if (dungeonPortal != null && dungeonPortal.UsesMapSelection)
        {
            int index = dungeonPortal.FindMap(dungeonPortal.SelectedMapId);
            if (index < 0)
            {
                readyText.text = "Choose a map at the Expedition Station";
                readyText.color = Color.yellow;
                return;
            }

            string reason = dungeonPortal.GetMapBlockReason(index);
            if (!string.IsNullOrEmpty(reason))
            {
                readyText.text = reason;
                readyText.color = Color.red;
                return;
            }

            prefix = dungeonPortal.GetMap(index).DisplayName +
                (IsLocalReady ? "\nW - Cancel ready\n" : "\nW - Ready\n");
        }
        if (returnPortal != null)
            prefix = returnPortal.DestinationLabel + "\n" +
                (IsLocalReady ? "W - Cancel ready\n" : "W - Ready\n");
        readyText.text = prefix + $"Ready: {ReadyCount.Value}/{RequiredCount.Value}";
        if (questBlockReason.Value.Length > 0)
        {
            readyText.text += "\n" + questBlockReason.Value.ToString();
            readyText.color = Color.red;
            return;
        }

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