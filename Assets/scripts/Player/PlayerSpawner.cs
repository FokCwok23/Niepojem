
using System.Collections;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Components;

public class PlayerSpawner : MonoBehaviour
{
    [Header("Spawn Settings")]
    [SerializeField] private Transform spawnPoint;

    private IEnumerator Start()
    {
        if (spawnPoint == null)
        {
            Debug.LogError("Nie przypisano SpawnPoint!");
            yield break;
        }

        while (NetworkManager.Singleton == null ||
               !NetworkManager.Singleton.IsConnectedClient)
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

        yield return new WaitForFixedUpdate();

        NetworkTransform networkTransform =
            player.GetComponent<NetworkTransform>();

        Rigidbody2D rb =
            player.GetComponent<Rigidbody2D>();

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

        Debug.Log("Gracz pojawil sie w HUB-ie!");
    }
}
