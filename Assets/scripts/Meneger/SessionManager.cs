using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public class SessionManager : MonoBehaviour
{
    public static SessionManager Instance { get; private set; }

    [Header("Scene Settings")]
    [SerializeField] private string menuScene = "Menu";

    [Header("Exit Save Settings")]
    [SerializeField, Min(5f)]
    private float exitSaveTimeout = 40f;

    private NetworkManager manager;

    private bool isLeaving;
    private bool quitAfterLeaving;
    private bool allowApplicationQuit;
    private bool localDisconnected;

    private readonly List<SafeDisconnect> shutdownPlayers =
        new();

    public bool IsLeaving => isLeaving;

    public bool IsHostShutdownPreparing
    {
        get;
        private set;
    }

    // ==============================
    // UNITY LIFECYCLE
    // ==============================

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;

        DontDestroyOnLoad(gameObject);

        Application.wantsToQuit +=
            OnApplicationWantsToQuit;
    }

    private void Start()
    {
        RefreshNetworkManager();
    }

    private void Update()
    {
        if (manager != NetworkManager.Singleton)
        {
            RefreshNetworkManager();
        }
    }

    private void RefreshNetworkManager()
    {
        if (manager != null)
        {
            manager.OnClientDisconnectCallback -=
                OnClientDisconnected;
        }

        manager = NetworkManager.Singleton;

        if (manager != null)
        {
            manager.OnClientDisconnectCallback +=
                OnClientDisconnected;
        }
    }

    // ==============================
    // LEAVE GAME
    // ==============================

    public void LeaveGame()
    {
        if (isLeaving)
            return;

        RefreshNetworkManager();

        isLeaving = true;
        quitAfterLeaving = false;
        localDisconnected = false;

        StartCoroutine(ReturnToMenu(true));
    }

    // ==============================
    // QUIT GAME
    // ==============================

    public void QuitGame()
    {
        if (isLeaving)
        {
            quitAfterLeaving = true;
            return;
        }

        RefreshNetworkManager();

        isLeaving = true;
        quitAfterLeaving = true;
        localDisconnected = false;

        StartCoroutine(ReturnToMenu(true));
    }

    private bool OnApplicationWantsToQuit()
    {
        if (allowApplicationQuit)
            return true;

        if (NetworkManager.Singleton == null ||
            !NetworkManager.Singleton.IsListening)
            return true;

        QuitGame();

        return false;
    }

    // ==============================
    // CONNECTION CALLBACK
    // ==============================

    private void OnClientDisconnected(ulong clientId)
    {
        if (manager == null ||
            clientId != manager.LocalClientId)
            return;

        localDisconnected = true;

        if (isLeaving)
            return;

        Debug.LogWarning(
            "[SessionManager] Unexpected disconnection. " +
            "Keeping the last successful save."
        );

        isLeaving = true;
        quitAfterLeaving = false;

        StartCoroutine(ReturnToMenu(false));
    }

    // ==============================
    // HUB VALIDATION
    // ==============================

    private bool CanAttemptExitSave()
    {
        if (manager == null ||
            !manager.IsListening ||
            !manager.IsConnectedClient ||
            manager.ShutdownInProgress)
            return false;

        string scene = SceneManager.GetActiveScene().name;
        if (!ExpeditionScenes.IsGameplay(scene)) return false;
        if (DungeonPortal.EntryInProgress || HubReturnPortal.ReturnInProgress || SafeLocationTravel.IsLoading) return false;
        // Host must prepare other players even if its own character is downed.
        if (manager.IsHost) return true;
        var character = GameSession.SelectedCharacter;
        if (character == null || character.isPermanentlyDead) return false;
        return true;
    }

    // ==============================
    // SAVE BEFORE LEAVING
    // ==============================

    private IEnumerator SaveBeforeLeaving()
    {
        if (!CanAttemptExitSave())
        {
            Debug.Log(
                "[SessionManager] Safe exit save skipped."
            );

            yield break;
        }

        if (manager.IsHost)
        {
            yield return PrepareHostShutdown();
        }
        else
        {
            yield return PrepareClientDisconnect();
        }
    }

    // ==============================
    // CLIENT DISCONNECT
    // ==============================

    private IEnumerator PrepareClientDisconnect()
    {
        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null || !player.IsSpawned)
            yield break;

        SafeDisconnect safeDisconnect =
            player.GetComponent<SafeDisconnect>();

        if (safeDisconnect == null)
        {
            Debug.LogError(
                "[SessionManager] Missing SafeDisconnect."
            );

            yield break;
        }

        float deadline =
            Time.realtimeSinceStartup + exitSaveTimeout;

        safeDisconnect.RequestDisconnect();

        while (manager != null &&
               manager.IsListening &&
               !localDisconnected &&
               Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }

        if (!localDisconnected &&
            manager != null &&
            manager.IsListening)
        {
            Debug.LogWarning(
                "[SessionManager] Disconnect timeout. " +
                "Keeping the last successful save."
            );
        }
    }

    // ==============================
    // HOST SHUTDOWN
    // ==============================

    private IEnumerator PrepareHostShutdown()
    {
        if (manager == null ||
            !manager.IsHost ||
            !manager.IsListening)
            yield break;

        IsHostShutdownPreparing = true;

        shutdownPlayers.Clear();

        var clients =
            new List<NetworkClient>(
                manager.ConnectedClientsList
            );

        Debug.Log(
            "[SessionManager] Preparing host shutdown."
        );

        foreach (NetworkClient client in clients)
        {
            if (client.PlayerObject == null ||
                !client.PlayerObject.IsSpawned)
                continue;

            SafeDisconnect safeDisconnect =
                client.PlayerObject
                    .GetComponent<SafeDisconnect>();

            if (safeDisconnect == null)
            {
                Debug.LogWarning(
                    $"[SessionManager] Player {client.ClientId} " +
                    "has no SafeDisconnect component."
                );

                continue;
            }

            if (safeDisconnect.IsPreparing ||
                safeDisconnect.IsFinished ||
                safeDisconnect.BeginServerSave())
            {
                shutdownPlayers.Add(safeDisconnect);
            }
            else
            {
                Debug.LogWarning(
                    $"[SessionManager] Player {client.ClientId} " +
                    "could not prepare exit save."
                );
            }
        }

        float deadline =
            Time.realtimeSinceStartup + exitSaveTimeout;

        while (manager != null &&
               manager.IsListening &&
               Time.realtimeSinceStartup < deadline)
        {
            if (AreAllShutdownPlayersFinished())
                break;

            yield return null;
        }

        int successfulSaves = 0;
        int failedSaves = 0;

        foreach (SafeDisconnect player in shutdownPlayers)
        {
            if (player == null || !player.IsSpawned)
            {
                failedSaves++;
                continue;
            }

            if (player.IsCompleted)
                successfulSaves++;
            else
                failedSaves++;
        }

        Debug.Log(
            $"[SessionManager] Shutdown saves: " +
            $"{successfulSaves} successful, " +
            $"{failedSaves} failed."
        );

        // Keep inventories locked until shutdown.

        shutdownPlayers.Clear();
    }

    private bool AreAllShutdownPlayersFinished()
    {
        foreach (SafeDisconnect player in shutdownPlayers)
        {
            if (player == null || !player.IsSpawned)
                continue;

            if (!player.IsFinished)
                return false;
        }

        return true;
    }

    // ==============================
    // RETURN TO MENU
    // ==============================

    private IEnumerator ReturnToMenu(bool attemptSave)
    {
        if (manager != null)
        {
            var player = manager.LocalClient?.PlayerObject;
            if (player != null)
                player.GetComponent<PlayerCharacter>()?.HandleDownedExit();
        }
        if (attemptSave)
        {
            yield return SaveBeforeLeaving();
        }

        if (manager != null &&
            manager.IsListening &&
            !manager.ShutdownInProgress)
        {
            manager.Shutdown();
        }

        yield return null;

        while (manager != null &&
               manager.ShutdownInProgress)
        {
            yield return null;
        }

        IsHostShutdownPreparing = false;

        shutdownPlayers.Clear();

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        if (quitAfterLeaving)
        {
            allowApplicationQuit = true;

            Application.Quit();

            yield break;
        }

        SceneManager.LoadScene(menuScene);

        isLeaving = false;
        quitAfterLeaving = false;
        localDisconnected = false;
    }

    // ==============================
    // CLEANUP
    // ==============================

    private void OnDestroy()
    {
        Application.wantsToQuit -=
            OnApplicationWantsToQuit;

        if (manager != null)
        {
            manager.OnClientDisconnectCallback -=
                OnClientDisconnected;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }
}