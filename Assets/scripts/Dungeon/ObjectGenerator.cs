using System.Collections;
using UnityEngine;
using Unity.Netcode;

public class ObjectGenerator : MonoBehaviour
{
    [SerializeField] private GameObject[] objects;

    [SerializeField, Range(0f, 100f)]
    private float spawnChance = 75f;

    private IEnumerator Start()
    {
        while (NetworkManager.Singleton == null ||
               !NetworkManager.Singleton.IsListening)
        {
            yield return null;
        }

        if (!NetworkManager.Singleton.IsServer)
            yield break;

        Debug.Log("[ObjectGenerator] Generator uruchomiony: "
                  + gameObject.name);

        while (RoomManager.Instance == null ||
               !RoomManager.Instance.GenerationComplete)
        {
            yield return null;
        }

        Debug.Log("[ObjectGenerator] Mapa gotowa!");

        if (objects == null || objects.Length == 0)
        {
            Debug.LogError("[ObjectGenerator] Pusta lista Objects!", this);
            yield break;
        }

        if (Random.value * 100f >= spawnChance)
        {
            Debug.Log("[ObjectGenerator] Nie wylosowano obiektu.");
            yield break;
        }

        GameObject prefab = objects[Random.Range(0, objects.Length)];

        if (prefab == null)
        {
            Debug.LogError("[ObjectGenerator] Brak prefabu!", this);
            yield break;
        }

        if (!prefab.TryGetComponent<NetworkObject>(out _))
        {
            Debug.LogError("[ObjectGenerator] Brak NetworkObject: "
                           + prefab.name);
            yield break;
        }

        GameObject obj = Instantiate(
            prefab,
            transform.position,
            transform.rotation
        );

        UnityEngine.SceneManagement.SceneManager
            .MoveGameObjectToScene(obj, gameObject.scene);

        NetworkObject netObj = obj.GetComponent<NetworkObject>();

        netObj.Spawn(true);

        Debug.Log("[ObjectGenerator] Spawn: " + obj.name
                  + " | IsSpawned: " + netObj.IsSpawned);
    }
}