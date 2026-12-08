using UnityEngine;
using Unity.Netcode;

public class WorldItemSpawner : MonoBehaviour
{
    [SerializeField] private GameObject worldItemPrefab;
    [SerializeField] private ItemDatabase database;

    public WorldItem SpawnItem(
        ItemStack stack,
        Vector3 position)
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            !manager.IsServer)
            return null;

        if (worldItemPrefab == null ||
            stack == null ||
            !stack.IsValid(database))
            return null;

        GameObject obj = Instantiate(
            worldItemPrefab,
            position,
            Quaternion.identity);

        WorldItem worldItem =
            obj.GetComponent<WorldItem>();

        NetworkObject networkObject =
            obj.GetComponent<NetworkObject>();

        if (worldItem == null ||
            networkObject == null ||
            !worldItem.Initialize(stack))
        {
            Destroy(obj);
            return null;
        }

        networkObject.Spawn(true);

        return worldItem;
    }

    public WorldItem SpawnNewItem(
        ItemData data,
        int amount,
        Vector3 position)
    {
        if (data == null || amount <= 0)
            return null;

        ItemInstance instance =
            ItemInstance.Create(data);

        ItemStack stack =
            new ItemStack(instance, amount);

        return SpawnItem(stack, position);
    }
}