using UnityEngine;
using Unity.Netcode;

// Uses the existing inventory item factory. Each spawned stack gets a new ID.
internal static class ExpeditionLootUtility
{
    internal static WorldItemSpawner FindSpawner(Component owner, WorldItemSpawner assigned)
    {
        if (assigned != null) return assigned;
        WorldItemSpawner fallback = null;
        foreach (var spawner in Object.FindObjectsByType<WorldItemSpawner>(FindObjectsSortMode.None))
        {
            if (spawner.gameObject.scene == owner.gameObject.scene) return spawner;
            if (fallback == null) fallback = spawner;
        }
        return fallback;
    }

    internal static bool RollChance(float percent)
    {
        if (float.IsNaN(percent) || percent <= 0f) return false;
        return percent >= 100f || Random.value * 100f < percent;
    }

    internal static int SpawnStacks(WorldItemSpawner spawner, ItemData item, int amount,
        Vector3 position, ItemQuality quality, float scatterRadius = 0.2f)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening || !nm.IsServer || nm.ShutdownInProgress ||
            spawner == null || item == null || amount <= 0) return 0;

        int stackLimit = ItemInstance.IsEquipment(item) ? 1 : item.StackLimit;
        stackLimit = Mathf.Max(1, stackLimit);
        int spawnedAmount = 0;
        const int maxStacks = 64; // protects host against erroneous huge loot configuration
        for (int i = 0; i < maxStacks && amount > 0; i++)
        {
            int count = Mathf.Min(amount, stackLimit);
            Vector2 offset = i == 0 ? Vector2.zero : Random.insideUnitCircle * Mathf.Max(0f, scatterRadius);
            Vector3 at = position + new Vector3(offset.x, offset.y, 0f);
            if (spawner.SpawnNewItem(item, count, at, quality) == null)
            {
                Debug.LogWarning("[Depth Loot] Could not spawn " + item.itemId + ". Check ItemDatabase, WorldItemSpawner and quality.", spawner);
                return spawnedAmount;
            }
            amount -= count;
            spawnedAmount += count;
        }
        if (amount > 0)
            Debug.LogWarning("[Depth Loot] 64-stack safety limit reached for " + item.itemId + ". Adjust loot entry.", spawner);
        return spawnedAmount;
    }
}
