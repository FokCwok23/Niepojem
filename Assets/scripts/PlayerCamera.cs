using UnityEngine;
using Unity.Netcode;
using Unity.Cinemachine;

[RequireComponent(typeof(CinemachineCamera))]
public class PlayerCamera : MonoBehaviour
{
    private CinemachineCamera cam;

    private void Awake()
    {
        cam = GetComponent<CinemachineCamera>();
    }

    private void LateUpdate()
    {
        if (NetworkManager.Singleton == null)
            return;

        if (!NetworkManager.Singleton.IsListening)
            return;

        NetworkObject[] players =
            FindObjectsByType<NetworkObject>(
                FindObjectsSortMode.None
            );

        foreach (NetworkObject player in players)
        {
            if (!player.IsSpawned)
                continue;

            if (!player.IsPlayerObject)
                continue;

            if (!player.IsLocalPlayer)
                continue;

            if (cam.Follow != player.transform)
            {
                cam.Follow = player.transform;

                Debug.Log(
                    "Camera assigned to player: " +
                    player.OwnerClientId
                );
            }

            return;
        }
    }
}