using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

public class SingleplayerManager : MonoBehaviour
{
    [Header("Settings")]
    [SerializeField] private string hubScene = "MapaHUB";
    [SerializeField] private ushort port = 7778;

    public void StartSingleplayer(CharacterDatabase database)
    {
        Debug.Log("[Singleplayer] Starting...");

        if (GameSession.SelectedMode != GameMode.Singleplayer)
        {
            Debug.LogError("[Singleplayer] Invalid game mode!");
            return;
        }

        CharacterData character = GameSession.SelectedCharacter;

        if (character == null)
        {
            Debug.LogError("[Singleplayer] No character selected!");
            return;
        }

        if (database == null)
        {
            Debug.LogError("[Singleplayer] Missing database!");
            return;
        }

        if (!database.ValidateCharacter(character))
        {
            Debug.LogError("[Singleplayer] Invalid character!");
            return;
        }

        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null)
        {
            Debug.LogError("[Singleplayer] Missing NetworkManager!");
            return;
        }

        if (manager.IsListening || manager.ShutdownInProgress)
        {
            Debug.LogError("[Singleplayer] NetworkManager is busy!");
            return;
        }

        UnityTransport transport =
            manager.GetComponent<UnityTransport>();

        if (transport == null)
        {
            Debug.LogError("[Singleplayer] Missing UnityTransport!");
            return;
        }

        ResetConnectionApproval();

        transport.SetConnectionData(
            "127.0.0.1",
            port,
            "127.0.0.1"
        );

        manager.NetworkConfig.ConnectionApproval = true;
        manager.ConnectionApprovalCallback += ApproveConnection;

        Debug.Log("[Singleplayer] Starting local host...");

        if (!manager.StartHost())
        {
            Debug.LogError("[Singleplayer] StartHost failed!");

            ResetConnectionApproval();

            return;
        }

        Debug.Log(
            "[Singleplayer] Host started as: " +
            character.characterName
        );

        var status = manager.SceneManager.LoadScene(
            hubScene,
            LoadSceneMode.Single
        );

        Debug.Log(
            "[Singleplayer] Scene loading status: " + status
        );

        if (status != SceneEventProgressStatus.Started)
        {
            Debug.LogError("[Singleplayer] Failed to load HUB!");

            manager.Shutdown();
        }
    }

    private static void ApproveConnection(
        NetworkManager.ConnectionApprovalRequest request,
        NetworkManager.ConnectionApprovalResponse response)
    {
        bool isHost =
            request.ClientNetworkId ==
            NetworkManager.ServerClientId;

        response.Approved = isHost;
        response.CreatePlayerObject = isHost;
        response.Pending = false;

        if (!isHost)
        {
            response.Reason = "Singleplayer session.";
        }
    }

    public static void ResetConnectionApproval()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            manager.IsListening ||
            manager.ShutdownInProgress)
        {
            return;
        }

        manager.ConnectionApprovalCallback -= ApproveConnection;
        manager.ConnectionApprovalCallback -= MultiplayerManager.ApproveHubConnection;
        manager.NetworkConfig.ConnectionApproval = false;
    }
}