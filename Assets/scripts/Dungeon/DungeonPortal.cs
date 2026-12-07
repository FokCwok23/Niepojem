using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public class DungeonPortal : NetworkBehaviour
{
    [SerializeField] private string dungeonScene = "MapaTEST";

    private bool isTeleporting = false;

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!IsSpawned)
            return;

        NetworkObject player =
            collision.GetComponentInParent<NetworkObject>();

        if (player == null ||
            !player.IsPlayerObject ||
            !player.IsLocalPlayer)
            return;

        EnterDungeonRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void EnterDungeonRpc(RpcParams rpcParams = default)
    {
        if (isTeleporting)
            return;

        ulong clientId = rpcParams.Receive.SenderClientId;

        if (!NetworkManager.Singleton.ConnectedClients
            .ContainsKey(clientId))
            return;

        isTeleporting = true;

        var status = NetworkManager.Singleton.SceneManager.LoadScene(
            dungeonScene,
            LoadSceneMode.Single
        );

        if (status != SceneEventProgressStatus.Started)
        {
            isTeleporting = false;
            Debug.LogError("Blad ladowania mapy: " + status);
        }
    }
}