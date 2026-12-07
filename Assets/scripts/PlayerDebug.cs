using UnityEngine;
using Unity.Netcode;

public class PlayerDebug : NetworkBehaviour
{
    public override void OnNetworkSpawn()
    {
        Debug.Log(
            "Local Client ID: " + NetworkManager.Singleton.LocalClientId +
            " | Owner ID: " + OwnerClientId +
            " | IsOwner: " + IsOwner +
            " | IsLocalPlayer: " + IsLocalPlayer
        );
    }
}