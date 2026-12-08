using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public class SessionManager : MonoBehaviour
{
    public static SessionManager Instance { get; private set; }

    [SerializeField] private string menuScene = "Menu";

    private NetworkManager manager;
    private bool isLeaving = false;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Start()
    {
        manager = NetworkManager.Singleton;

        if (manager != null)
        {
            manager.OnClientDisconnectCallback +=
                OnClientDisconnected;
        }
    }

    public void LeaveGame()
    {
        if (isLeaving)
            return;

        var activeManager = NetworkManager.Singleton;
        if (activeManager != null && activeManager.IsListening)
        {
            var player = activeManager.LocalClient?.PlayerObject;
            if (player != null)
                player.GetComponent<PlayerCharacter>()?.SaveHubResources();
        }
        manager = activeManager;
        isLeaving = true;

        StartCoroutine(ReturnToMenu());
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (isLeaving || manager == null)
            return;

        // Rozlaczenie lokalnego klienta.
        if (clientId == manager.LocalClientId)
        {
            LeaveGame();
        }
    }

    private IEnumerator ReturnToMenu()
    {
        if (manager != null && manager.IsListening)
        {
            manager.Shutdown();
        }

        yield return null;

        while (manager != null &&
               manager.ShutdownInProgress)
        {
            yield return null;
        }

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        SceneManager.LoadScene(menuScene);

        isLeaving = false;
    }

    private void OnDestroy()
    {
        if (manager != null)
        {
            manager.OnClientDisconnectCallback -=
                OnClientDisconnected;
        }

        if (Instance == this)
            Instance = null;
    }
}