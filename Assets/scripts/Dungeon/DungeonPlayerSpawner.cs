using System.Collections;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Components;

public class DungeonPlayerSpawner : MonoBehaviour
{
    private IEnumerator Start()
    {
        while (NetworkManager.Singleton == null ||
               !NetworkManager.Singleton.IsConnectedClient)
        {
            yield return null;
        }

        while (RoomManager.Instance == null)
        {
            yield return null;
        }

        while (!RoomManager.Instance.GenerationComplete)
        {
            yield return null;
        }

        NetworkObject player = null;

        while (player == null || !player.IsSpawned)
        {
            player = NetworkManager.Singleton
                .LocalClient.PlayerObject;

            yield return null;
        }

        Transform spawnPoint =
            RoomManager.Instance.PlayerSpawnPoint;

        if (spawnPoint == null)
        {
            Debug.LogError("Brak PlayerSpawnPoint!");
            yield break;
        }

        Rigidbody2D rb =
            player.GetComponent<Rigidbody2D>();

        NetworkTransform networkTransform =
            player.GetComponent<NetworkTransform>();

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.position = spawnPoint.position;
        }

        networkTransform.Teleport(
            spawnPoint.position,
            player.transform.rotation,
            player.transform.localScale
        );

        Physics2D.SyncTransforms();

        Debug.Log(
            "Player " + player.OwnerClientId +
            " spawned in Starting Room!"
        );
    }
}