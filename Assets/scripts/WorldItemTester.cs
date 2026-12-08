using UnityEngine;
using Unity.Netcode;

public class WorldItemTester : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private WorldItemSpawner spawner;

    [Header("Test Items")]
    [SerializeField] private ItemData[] testItems;

    [Header("Settings")]
    [SerializeField] private float spawnDistance = 3f;

    [SerializeField] private KeyCode spawnKey =
        KeyCode.Keypad3;

    private void Update()
    {
        if (Input.GetKeyDown(spawnKey))
        {
            SpawnTestItem();
        }
    }

    private void SpawnTestItem()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            !manager.IsServer)
            return;

        if (spawner == null ||
            testItems == null ||
            testItems.Length == 0)
            return;

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null)
            return;

        ItemData item = testItems[
            Random.Range(0, testItems.Length)];

        if (item == null)
            return;

        Vector3 position =
            player.transform.position +
            Vector3.right * spawnDistance;

        WorldItem spawnedItem =
            spawner.SpawnNewItem(item, 1, position);

        if (spawnedItem != null)
        {
            Debug.Log(
                $"[WorldItemTester] Spawned: {item.itemName}");
        }
        else
        {
            Debug.LogError(
                "[WorldItemTester] Failed to spawn item.");
        }
    }
}