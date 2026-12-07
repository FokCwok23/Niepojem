using System.Collections;
using UnityEngine;

public class DungeonPlayerSpawner : MonoBehaviour
{
    private IEnumerator Start()
    {
        // Czekamy na uruchomienie RoomManagera.
        while (RoomManager.Instance == null)
        {
            yield return null;
        }

        // Czekamy na zakończenie generowania mapy.
        while (!RoomManager.Instance.GenerationComplete)
        {
            yield return null;
        }

        // Znajdujemy istniejącego gracza.
        GameObject player = GameObject.FindGameObjectWithTag("Player");

        if (player == null)
        {
            Debug.LogError("Nie znaleziono gracza!");
            yield break;
        }

        // Pobieramy punkt spawnu.
        Transform spawnPoint = RoomManager.Instance.PlayerSpawnPoint;

        if (spawnPoint == null)
        {
            Debug.LogError("Nie znaleziono PlayerSpawnPoint!");
            yield break;
        }

        // Przenosimy gracza.
        player.transform.position = spawnPoint.position;

        // Zerujemy prędkość gracza.
        Rigidbody2D rb = player.GetComponent<Rigidbody2D>();

        if (rb != null)
        {
            rb.position = spawnPoint.position;
            rb.linearVelocity = Vector2.zero;
        }

        Debug.Log("Gracz został przeniesiony do Starting Room!");
    }
}