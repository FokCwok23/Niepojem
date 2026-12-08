using UnityEngine;
using Unity.Netcode;

public class ExperienceOrbSpawner : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject experienceOrbPrefab;

    [Header("Spawn Settings")]
    [SerializeField] private float scatterRadius = 1.5f;

    [SerializeField, Min(1)]
    private int experiencePerOrb = 100;

    public ExperienceOrb SpawnOrb(
        int amount,
        ulong clientId,
        Vector3 position)
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            !manager.IsServer)
            return null;

        if (experienceOrbPrefab == null || amount <= 0)
            return null;

        if (!manager.ConnectedClients.ContainsKey(clientId))
            return null;

        GameObject obj = Instantiate(
            experienceOrbPrefab,
            position,
            Quaternion.identity
        );

        ExperienceOrb orb =
            obj.GetComponent<ExperienceOrb>();

        NetworkObject networkObject =
            obj.GetComponent<NetworkObject>();

        if (orb == null ||
            networkObject == null ||
            !orb.Initialize(amount, clientId))
        {
            Destroy(obj);
            return null;
        }

networkObject.SpawnWithObservers = true;

networkObject.CheckObjectVisibility =
    observerId => observerId == clientId;

networkObject.Spawn(true);

        Debug.Log(
            $"[EXP Spawner] Spawned {amount} EXP " +
            $"for player {clientId}"
        );

        return orb;
    }

    public void SpawnForPlayer(
        int totalExperience,
        ulong clientId,
        Vector3 position)
    {
        if (totalExperience <= 0)
            return;

        int remaining = totalExperience;
        int orbValue = Mathf.Max(1, experiencePerOrb);

        while (remaining > 0)
        {
            int amount = Mathf.Min(remaining, orbValue);

            Vector2 offset =
                Random.insideUnitCircle * scatterRadius;

            Vector3 spawnPosition = position +
                new Vector3(offset.x, offset.y, 0f);

            if (SpawnOrb(amount, clientId, spawnPosition) == null)
                return;

            remaining -= amount;
        }
    }

    public void SpawnForParty(
        int totalExperience,
        Vector3 position)
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            !manager.IsServer)
            return;

        foreach (NetworkClient client in
                 manager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;

            PlayerStats stats =
                client.PlayerObject.GetComponent<PlayerStats>();

            if (stats == null ||
                !stats.IsInitialized.Value ||
                stats.IsPermanentlyDead)
                continue;

            SpawnForPlayer(
                totalExperience,
                client.ClientId,
                position
            );
        }
    }
}