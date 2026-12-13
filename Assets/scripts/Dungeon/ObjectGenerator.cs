using System.Collections;
using UnityEngine;
using Unity.Netcode;

public class ObjectGenerator : MonoBehaviour
{
    [Header("Ustawienia spawnowania")]
    [SerializeField] private GameObject[] objects;

    [SerializeField, Range(0f, 100f)]
    private float spawnChance = 75f;

    [Header("Ground Check")]
    [SerializeField] private LayerMask ground;
    [SerializeField] private float groundCheckDistance = 5f;
    [SerializeField] private float spawnOffset = 0f;

    private IEnumerator Start()
    {
        // Oczekiwanie na uruchomienie sieci
        while (NetworkManager.Singleton == null ||
               !NetworkManager.Singleton.IsListening)
        {
            yield return null;
        }

        // Generator działa wyłącznie na serwerze
        if (!NetworkManager.Singleton.IsServer)
            yield break;

        // Oczekiwanie na wygenerowanie mapy
        while (RoomManager.Instance == null ||
               !RoomManager.Instance.GenerationComplete)
        {
            yield return null;
        }

        yield return new WaitForFixedUpdate();

        Physics2D.SyncTransforms();

        // Sprawdzenie listy prefabów
        if (objects == null || objects.Length == 0)
        {
            Debug.LogError("[ObjectGenerator] Pusta lista Objects!", this);
            yield break;
        }

        // Losowanie szansy na spawn
        if (spawnChance <= 0f ||
            (spawnChance < 100f && Random.value * 100f >= spawnChance))
        {
            yield break;
        }

        Vector3 spawnPosition = transform.position;
        bool hasGroundHit = false;
        RaycastHit2D hit = default;

        // Gdy warstwa ground nie jest ustawiona na Nothing -> wymagamy prawidłowej podłogi
        if (ground.value != 0)
        {
            RaycastHit2D[] hits = Physics2D.RaycastAll(
                transform.position,
                Vector2.down,
                groundCheckDistance,
                ground
            );

            foreach (RaycastHit2D candidate in hits)
            {
                // Pomijamy triggery
                if (candidate.collider.isTrigger)
                    continue;

                // Pomijamy trafienia wewnątrz collidera
                if (candidate.fraction <= 0f)
                    continue;

                // Pomijamy ściany i sufity
                if (candidate.normal.y < 0.9f)
                    continue;

                hit = candidate;
                hasGroundHit = true;
                break;
            }

            if (!hasGroundHit)
            {
                Debug.Log("[ObjectGenerator] Brak prawidłowej podłogi!", this);
                yield break;
            }

            Debug.Log("[ObjectGenerator] Wykryto podłogę: "
                      + hit.collider.name);

            Debug.Log("[ObjectGenerator] Pozycja podłogi: "
                      + hit.point);

            spawnPosition = new Vector3(
                hit.point.x,
                hit.point.y,
                transform.position.z
            );
        }

        // Losowanie prefabu
        GameObject prefab = objects[Random.Range(0, objects.Length)];

        if (prefab == null)
        {
            Debug.LogError("[ObjectGenerator] Brak prefabu!", this);
            yield break;
        }

        // Sprawdzenie NetworkObject
        if (!prefab.TryGetComponent<NetworkObject>(out _))
        {
            Debug.LogError("[ObjectGenerator] Brak NetworkObject: "
                           + prefab.name);
            yield break;
        }

        // Tworzenie obiektu
        GameObject obj = Instantiate(
            prefab,
            spawnPosition,
            transform.rotation
        );

        // Przeniesienie obiektu do sceny generatora
        UnityEngine.SceneManagement.SceneManager
            .MoveGameObjectToScene(obj, gameObject.scene);

        Physics2D.SyncTransforms();

        // Dopasowanie obiektu do podłogi (tylko gdy sprawdzano ground)
        if (hasGroundHit)
        {
            Collider2D[] colliders =
                obj.GetComponentsInChildren<Collider2D>();

            float lowestPoint = float.PositiveInfinity;

            foreach (Collider2D col in colliders)
            {
                if (!col.enabled || col.isTrigger)
                    continue;

                lowestPoint = Mathf.Min(
                    lowestPoint,
                    col.bounds.min.y
                );
            }

            if (!float.IsPositiveInfinity(lowestPoint))
            {
                float correction = hit.point.y - lowestPoint;

                obj.transform.position += Vector3.up *
                    (correction + spawnOffset);
            }
            else
            {
                obj.transform.position += Vector3.up * spawnOffset;
            }
        }
        else
        {
            obj.transform.position += Vector3.up * spawnOffset;
        }

        Physics2D.SyncTransforms();

        // Spawn sieciowy
        NetworkObject netObj = obj.GetComponent<NetworkObject>();
        netObj.Spawn(true);

        Debug.Log("[ObjectGenerator] Spawn: " + obj.name
                  + " | IsSpawned: " + netObj.IsSpawned);
    }

    // Wizualizacja Raycast w edytorze
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;

        Gizmos.DrawLine(
            transform.position,
            transform.position + Vector3.down * groundCheckDistance
        );

        Gizmos.DrawWireSphere(
            transform.position + Vector3.down * groundCheckDistance,
            0.1f
        );
    }
}