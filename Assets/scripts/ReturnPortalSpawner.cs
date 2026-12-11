using System.Collections;
using UnityEngine;
using Unity.Netcode;

public class ReturnPortalSpawner : MonoBehaviour
{
    [Header("Portal Prefab")]
    [SerializeField] private GameObject portalPrefab;

    private bool portalSpawned;

    private IEnumerator Start()
    {
        yield return new WaitUntil(() =>
            NetworkManager.Singleton != null &&
            NetworkManager.Singleton.IsListening);

        if (!NetworkManager.Singleton.IsServer)
            yield break;

        if (portalSpawned)
            yield break;

        if (portalPrefab == null)
        {
            Debug.LogError(
                "[ReturnPortalSpawner] Missing portal prefab!");
            yield break;
        }

        if (!portalPrefab.TryGetComponent<NetworkObject>(out _))
        {
            Debug.LogError(
                "[ReturnPortalSpawner] Missing NetworkObject!");
            yield break;
        }

        GameObject portal = Instantiate(
            portalPrefab,
            transform.position,
            transform.rotation
        );

        NetworkObject networkObject =
            portal.GetComponent<NetworkObject>();

        networkObject.Spawn(true);

        portalSpawned = true;

        Debug.Log(
            "[ReturnPortalSpawner] Return portal spawned!");
    }
}