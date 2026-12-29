using System;
using UnityEngine;
using Unity.Netcode;

[Serializable]
public class EncounterEventPrefabChoice
{
    public GameObject prefab;
    [Min(1)] public int weight = 1;
}

// Empty marker within a particular encounter room prefab. Only the server spawns.
public sealed class EncounterEventSpawnPoint : MonoBehaviour
{
    [Range(0,100)] public float spawnChance = 100;
    public EncounterEventPrefabChoice[] pool = Array.Empty<EncounterEventPrefabChoice>();

    internal void SpawnEvent(System.Random random)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer ||
            random.NextDouble() * 100 >= spawnChance) return;
        long total = 0;
        foreach (var choice in pool ?? Array.Empty<EncounterEventPrefabChoice>())
            if (Valid(choice)) total += Mathf.Clamp(choice.weight, 1, 1000000);
        if (total <= 0) return;
        double roll = random.NextDouble() * total;
        foreach (var choice in pool)
        {
            if (!Valid(choice)) continue;
            roll -= Mathf.Clamp(choice.weight, 1, 1000000);
            if (roll >= 0) continue;
            GameObject obj = null;
            try
            {
                obj = Instantiate(choice.prefab, transform.position, transform.rotation);
                obj.GetComponent<NetworkObject>().Spawn(true);
            }
            catch (Exception ex)
            {
                Debug.LogError("[Encounter Event] " + ex.Message, this);
                if (obj != null)
                {
                    var net = obj.GetComponent<NetworkObject>();
                    if (net != null && net.IsSpawned) net.Despawn(true);
                    else Destroy(obj);
                }
            }
            return;
        }
    }

    private static bool Valid(EncounterEventPrefabChoice choice) =>
        choice != null && choice.prefab != null && choice.prefab.GetComponent<NetworkObject>() != null &&
        choice.prefab.GetComponent<EncounterEvent>() != null;
}
