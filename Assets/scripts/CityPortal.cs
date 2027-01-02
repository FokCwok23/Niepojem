using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

// Both safe scenes are loaded on the network; only the requesting player travels.
// Keep the two physical layouts separated. MapaHUB stays the active network scene.
[RequireComponent(typeof(NetworkObject), typeof(PortalReadySystem))]
[DisallowMultipleComponent]
public sealed class CityPortal : NetworkBehaviour
{
    [Header("Individual travel")]
    [Tooltip("Destination spawn for players entering THIS location.")]
    [SerializeField] private Transform arrivalPoint;
    [Tooltip("Enable only on the HUB portal, after running the City scene preparation tool.")]
    [SerializeField] private bool enableCityStreaming;
    [HideInInspector, SerializeField] private bool cityLayoutPrepared;
    [Tooltip("Optional local-only background/music roots (no network objects, physics, or cameras).")]
    [SerializeField] private GameObject[] localPresentationRoots;
    private readonly NetworkVariable<bool> cityReady = new(false,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private PortalReadySystem ready;
    private NetworkSceneManager subscribedSceneManager;
    private bool loadingCity;
    private bool loadFailed;
    private float nextLoadAttempt;
    private float loadDeadline;
    private float localNextRequest;
    private bool? presentationVisible;

    public Transform ArrivalPoint => arrivalPoint;
    public bool CityLayoutPrepared => cityLayoutPrepared;
    public string Location => gameObject.scene.name;
    public bool IsHub => Location == ExpeditionScenes.Hub;

    private void Awake() { ready = GetComponent<PortalReadySystem>(); }

    public override void OnNetworkSpawn()
    {
        if (IsServer && IsHub)
        {
            cityReady.Value = false;
            loadingCity = false;
            loadFailed = false;
            SafeLocationTravel.SetCitySceneLoading(false);
            subscribedSceneManager = NetworkManager.Singleton.SceneManager;
            if (subscribedSceneManager != null)
                subscribedSceneManager.OnLoadEventCompleted += OnNetworkSceneLoaded;
        }
    }

    private void Update()
    {
        if (!IsSpawned) return;
        // Never set the active scene to the player's individual location.
        // Old dungeon/save code must keep seeing the shared HUB session.
        Scene active = SceneManager.GetActiveScene();
        Scene hub = SceneManager.GetSceneByName(ExpeditionScenes.Hub);
        if (active.name == ExpeditionScenes.City && hub.IsValid() && hub.isLoaded)
            SceneManager.SetActiveScene(hub);

        if (IsServer && IsHub) TickCityStreaming();
        if (IsClient)
        {
            UpdateLocalPresentation();
            HandleLocalInput();
        }
    }

    private static bool CanStreamNow(NetworkManager nm)
    {
        if (nm == null || !nm.IsListening || nm.ShutdownInProgress ||
            DungeonPortal.EntryInProgress || HubReturnPortal.ReturnInProgress ||
            ExpeditionTravel.IsLoading ||
            (SessionManager.Instance != null && SessionManager.Instance.IsLeaving) ||
            nm.ConnectedClientsList.Count == 0) return false;

        // Don't begin an additive scene event before initial character transfer.
        foreach (var client in nm.ConnectedClientsList)
        {
            var player = client.PlayerObject;
            var stats = player != null ? player.GetComponent<PlayerStats>() : null;
            if (player == null || !player.IsSpawned || stats == null || !stats.IsInitialized.Value)
                return false;
        }
        return true;
    }

    private void TickCityStreaming()
    {
        var nm = NetworkManager.Singleton;
        if (loadingCity)
        {
            if (Time.realtimeSinceStartup >= loadDeadline)
            {
                Debug.LogError("[CityTravel] City scene load timed out. Restart the session.", this);
                loadFailed = true;
                loadingCity = false;
                SafeLocationTravel.SetCitySceneLoading(false);
            }
            return;
        }
        if (!enableCityStreaming || cityReady.Value || loadFailed ||
            Time.unscaledTime < nextLoadAttempt || !CanStreamNow(nm) ||
            SceneManager.GetActiveScene().name != ExpeditionScenes.Hub) return;

        nextLoadAttempt = Time.unscaledTime + 1f;
        if (!ExpeditionScenes.IsInBuild(ExpeditionScenes.City))
        {
            loadFailed = true;
            Debug.LogError("[CityTravel] Add City to Build Profiles exactly once.", this);
            return;
        }
        if (nm.SceneManager == null) return;

        // City should be loaded exclusively by this coordinator during a network game.
        Scene existing = SceneManager.GetSceneByName(ExpeditionScenes.City);
        if (existing.IsValid() && existing.isLoaded)
        {
            loadFailed = true;
            Debug.LogError("[CityTravel] City was already open outside the network load. Start from Menu.", this);
            return;
        }

        loadingCity = true;
        SafeLocationTravel.SetCitySceneLoading(true);
        loadDeadline = Time.realtimeSinceStartup + 90f;
        try
        {
            var result = nm.SceneManager.LoadScene(ExpeditionScenes.City, LoadSceneMode.Additive);
            if (result != SceneEventProgressStatus.Started)
            {
                loadingCity = false;
                SafeLocationTravel.SetCitySceneLoading(false);
                // The initial HUB/network synchronization event may still be in progress.
                nextLoadAttempt = Time.unscaledTime + 2f;
                if (result.ToString() != "SceneEventInProgress")
                {
                    loadFailed = true;
                    Debug.LogError("[CityTravel] Additive load rejected: " + result, this);
                }
            }
        }
        catch (System.Exception exception)
        {
            loadingCity = false;
            loadFailed = true;
            SafeLocationTravel.SetCitySceneLoading(false);
            Debug.LogException(exception, this);
        }
    }

    private void OnNetworkSceneLoaded(string sceneName, LoadSceneMode mode,
        System.Collections.Generic.List<ulong> completed, System.Collections.Generic.List<ulong> timedOut)
    {
        if (!IsServer || !IsHub || !loadingCity ||
            sceneName != ExpeditionScenes.City || mode != LoadSceneMode.Additive) return;
        loadingCity = false;
        SafeLocationTravel.SetCitySceneLoading(false);

        var city = FindForScene(ExpeditionScenes.City);
        if (loadFailed || timedOut.Count != 0 || city == null || !city.CityLayoutPrepared ||
            city.ArrivalPoint == null || ArrivalPoint == null ||
            Vector2.Distance(city.transform.position, transform.position) < 1000f)
        {
            loadFailed = true;
            Debug.LogError("[CityTravel] City not fully prepared or a client timed out. Check scene setup and restart session.", this);
            return;
        }

        cityReady.Value = true;
        Debug.Log("[CityTravel] City loaded additively. Individual travel ready.", this);
    }

    internal static CityPortal FindForScene(string name)
    {
        CityPortal found = null;
        foreach (var portal in FindObjectsByType<CityPortal>(FindObjectsSortMode.None))
        {
            if (portal == null || !portal.IsSpawned || portal.Location != name) continue;
            if (found != null) return null; // Ambiguous configuration.
            found = portal;
        }
        return found;
    }

    internal static bool BothLocationsReady()
    {
        var hub = FindForScene(ExpeditionScenes.Hub);
        var city = FindForScene(ExpeditionScenes.City);
        return hub != null && city != null && hub.cityReady.Value &&
            hub.ArrivalPoint != null && city.ArrivalPoint != null && city.CityLayoutPrepared;
    }

    internal bool CanClientTravel(ulong clientId)
    {
        return IsServer && IsSpawned && ready != null && ready.CanClientInteract(clientId);
    }

    private void HandleLocalInput()
    {
        if (ready == null || !Application.isFocused ||
            PauseMenu.IsPaused || DungeonMapSelectionUI.IsOpen || Keyboard.current == null ||
            !Keyboard.current.wKey.wasPressedThisFrame ||
            Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed ||
            Time.unscaledTime < localNextRequest || !ready.CanInteractLocally() || !BothLocationsReady()) return;

        var player = NetworkManager.Singleton?.LocalClient?.PlayerObject;
        var character = player != null ? player.GetComponent<PlayerCharacter>() : null;
        var transition = player != null ? player.GetComponent<InventoryTransitionLock>() : null;
        if (character == null || transition == null || !transition.CanModifyInventory ||
            character.LocalSafeTravelPending ||
            player.GetComponent<PlayerCombat2D>()?.IsModalUIOpen() == true) return;

        localNextRequest = Time.unscaledTime + .5f;
        RequestTravelRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void RequestTravelRpc(RpcParams rpc = default)
    {
        if (!IsServer || !IsSpawned) return;
        ulong clientId = rpc.Receive.SenderClientId;
        if (!SafeLocationTravel.TryStart(this, clientId, out string reason))
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.ConnectedClients.TryGetValue(clientId, out var client))
                client.PlayerObject?.GetComponent<PlayerCharacter>()?.ReportIndividualTravel(reason);
        }
    }

    public string GetLocalPrompt()
    {
        if (IsHub && !enableCityStreaming) return "City not configured";
        if (!BothLocationsReady()) return "Preparing locations...";
        var player = NetworkManager.Singleton?.LocalClient?.PlayerObject;
        var character = player != null ? player.GetComponent<PlayerCharacter>() : null;
        if (character != null && character.LocalSafeTravelPending) return "Travelling...";
        if (character != null && !string.IsNullOrEmpty(character.LocalSafeTravelFeedback) &&
            ready != null && ready.CanInteractLocally()) return character.LocalSafeTravelFeedback;
        return IsHub ? "W - Travel to City" : "W - Return to HUB";
    }

    private void UpdateLocalPresentation()
    {
        var player = NetworkManager.Singleton?.LocalClient?.PlayerObject;
        if (player == null || !player.IsSpawned) return;
        bool show = SafeLocationTravel.SceneForPlayer(player.GetComponent<PlayerCharacter>()) == gameObject.scene;
        if (presentationVisible.HasValue && presentationVisible.Value == show) return;
        presentationVisible = show;
        if (localPresentationRoots == null) return;
        foreach (var root in localPresentationRoots)
        {
            if (root == null || root == gameObject || root.scene != gameObject.scene ||
                transform.IsChildOf(root.transform) ||
                root.GetComponentInChildren<NetworkObject>(true) != null ||
                root.GetComponentInChildren<Collider2D>(true) != null ||
                root.GetComponentInChildren<Camera>(true) != null)
                continue;
            root.SetActive(show);
        }
    }

    public override void OnNetworkDespawn()
    {
        if (subscribedSceneManager != null)
            subscribedSceneManager.OnLoadEventCompleted -= OnNetworkSceneLoaded;
        subscribedSceneManager = null;
        if (IsServer && IsHub) SafeLocationTravel.SetCitySceneLoading(false);
        loadingCity = false;
        presentationVisible = null;
        base.OnNetworkDespawn();
    }
}
