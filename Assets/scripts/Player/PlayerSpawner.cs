
using System.Collections;
using UnityEngine;

public class PlayerSpawner : MonoBehaviour
{
    [Header("Spawn Settings")]
    [SerializeField] private Transform spawnPoint;

    private Rigidbody2D rb;

    private IEnumerator Start()
    {
        rb = GetComponent<Rigidbody2D>();

        // Czekamy na inicjalizację pozostałych obiektów
        yield return null;
        yield return new WaitForFixedUpdate();

        if (spawnPoint == null)
        {
            Debug.LogError("PlayerSpawner: Nie przypisano SpawnPoint!");
            yield break;
        }

        // Ustawiamy pozycję gracza
        transform.position = spawnPoint.position;

        if (rb != null)
        {
            rb.position = spawnPoint.position;
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
        }

        Physics2D.SyncTransforms();

        Debug.Log("Player spawned at: " + spawnPoint.position);
    }
}
