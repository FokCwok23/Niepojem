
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

        if (manager.StartClient())
        {
            Debug.Log("Connecting to: " + ip);
        }
        else
        {
            Debug.LogError("Failed to start client!");
        }
    }

    public void Disconnect()
    {
        NetworkManager.Singleton.Shutdown();
    }
}
