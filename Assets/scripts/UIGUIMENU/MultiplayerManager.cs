
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine.SceneManagement;
using TMPro;

public class MultiplayerManager : MonoBehaviour
{
    [Header("Connection Settings")]
    [SerializeField] private TMP_InputField ipInput;
    [SerializeField] private ushort port = 7777;
    [SerializeField] private string hubScene = "MapaHUB";

    public void HostGame()
    {
        SingleplayerManager.ResetConnectionApproval();
        NetworkManager manager = NetworkManager.Singleton;

        UnityTransport transport =
            manager.GetComponent<UnityTransport>();

        transport.SetConnectionData(
            "127.0.0.1",
            port,
            "0.0.0.0"
        );

        // Reject new players before they create a PlayerObject during an expedition.
        manager.NetworkConfig.ConnectionApproval = true;
        manager.ConnectionApprovalCallback += ApproveHubConnection;

        if (manager.StartHost())
        {
            Debug.Log("Host started!");

            manager.SceneManager.LoadScene(
                hubScene,
                LoadSceneMode.Single
            );
        }
        else
        {
            Debug.LogError("Failed to start host!");
            SingleplayerManager.ResetConnectionApproval();
        }
    }

    public void JoinGame()
    {
        SingleplayerManager.ResetConnectionApproval();
        string ip = ipInput.text.Trim();

        if (string.IsNullOrEmpty(ip))
        {
            Debug.LogError("Enter IP address!");
            return;
        }

        NetworkManager manager = NetworkManager.Singleton;

        UnityTransport transport =
            manager.GetComponent<UnityTransport>();

        transport.SetConnectionData(ip, port);

        // Keep the connection configuration consistent with the multiplayer host.
        manager.NetworkConfig.ConnectionApproval = true;
        if (manager.StartClient())
        {
            Debug.Log("Connecting to: " + ip);
        }
        else
        {
            Debug.LogError("Failed to start client!");
        }
    }

    internal static void ApproveHubConnection(NetworkManager.ConnectionApprovalRequest request,
        NetworkManager.ConnectionApprovalResponse response)
    {
        bool localHost = request.ClientNetworkId == NetworkManager.ServerClientId;
        bool hubOpen = SceneManager.GetActiveScene().name == "MapaHUB" &&
            !DungeonPortal.EntryInProgress && !HubReturnPortal.ReturnInProgress && !SafeLocationTravel.IsLoading;
        bool accepted = localHost || hubOpen;

        response.Approved = accepted;
        response.CreatePlayerObject = accepted;
        response.Pending = false;
        if (!accepted)
            response.Reason = "The expedition is in progress. Join after the party returns to the HUB.";
    }

    public void Disconnect()
    {
        NetworkManager.Singleton.Shutdown();
    }
}
