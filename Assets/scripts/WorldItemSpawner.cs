using UnityEngine;
using Unity.Netcode;

public class WorldItemSpawner : MonoBehaviour
{
    [SerializeField] private GameObject worldItemPrefab;
    [SerializeField] private ItemDatabase database;

    // ==============================
    // NORMAL WORLD ITEM
    // ==============================

    public WorldItem SpawnItem(
        ItemStack stack,
        Vector3 position)
    {
        return SpawnInternal(
            stack,
            position,
            false,
            0,
            0f
        );
    }

    // ==============================
    // DROPPED WORLD ITEM
    // ==============================

    public WorldItem SpawnDroppedItem(
        ItemStack stack,
        Vector3 position,
        ulong droppedByClientId,
        float protectionDuration = 3f)
    {
        return SpawnInternal(
            stack,
            position,
            true,
            droppedByClientId,
            protectionDuration
        );
    }

    // ==============================
    // INTERNAL SPAWNING
    // ==============================

    private WorldItem SpawnInternal(
        ItemStack stack,
        Vector3 position,
        bool isDropped,
        ulong droppedByClientId,
        float protectionDuration)
    {
        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            !manager.IsServer ||
            manager.ShutdownInProgress)
            return null;

        if (worldItemPrefab == null ||
            database == null ||
            stack == null ||
            !stack.IsValid(database))
            return null;

        // Prevent spawning an existing item instance.

        if (!InventoryDuplicateGuard.IsInstanceAvailable(
            stack.item.instanceId))
        {
            Debug.LogError(
                "[WorldItemSpawner] Duplicate instance blocked: " +
                stack.item.instanceId
            );

            return null;
        }

        if (float.IsNaN(position.x) ||
            float.IsNaN(position.y) ||
            float.IsNaN(position.z) ||
            float.IsInfinity(position.x) ||
            float.IsInfinity(position.y) ||
            float.IsInfinity(position.z))
            return null;

        if (float.IsNaN(protectionDuration) ||
            float.IsInfinity(protectionDuration))
            return null;

        GameObject obj = null;
        NetworkObject networkObject = null;

        try
        {
            obj = Instantiate(
                worldItemPrefab,
                position,
                Quaternion.identity
            );

            WorldItem worldItem =
                obj.GetComponent<WorldItem>();

            networkObject =
                obj.GetComponent<NetworkObject>();

            if (worldItem == null ||
                networkObject == null ||
                !worldItem.Initialize(stack))
            {
                Destroy(obj);
                return null;
            }

            if (isDropped)
            {
                worldItem.SetPickupProtection(
                    droppedByClientId,
                    protectionDuration
                );
            }

            // Final duplicate check before network spawn.

            if (!InventoryDuplicateGuard.IsInstanceAvailable(
                stack.item.instanceId))
            {
                Destroy(obj);
                return null;
            }

            networkObject.Spawn(true);

            if (!networkObject.IsSpawned)
            {
                Destroy(obj);
                return null;
            }

            return worldItem;
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);

            // If spawning already succeeded, do not report
            // failure and restore another copy to inventory.

            if (networkObject != null &&
                networkObject.IsSpawned)
            {
                return networkObject.GetComponent<WorldItem>();
            }

            if (obj != null)
                Destroy(obj);

            return null;
        }
    }

    // ==============================
    // CREATE NEW ITEM
    // ==============================

    public WorldItem SpawnNewItem(
        ItemData data,
        int amount,
        Vector3 position)
    {
        if (data == null || amount <= 0)
            return null;

        ItemInstance instance =
            ItemInstance.Create(data);

        if (instance == null)
            return null;

        ItemStack stack =
            new ItemStack(instance, amount);

        return SpawnItem(stack, position);
    }
}