using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(PlayerInventory))]
public class PlayerItemPickup : NetworkBehaviour
{
    [Header("Pickup Settings")]

    [SerializeField, Min(0.1f)]
    private float pickupRange = 1.5f;

    [SerializeField, Min(0.05f)]
    private float checkInterval = 0.2f;

    [Header("References")]

    [SerializeField]
    private ItemDatabase database;

    private PlayerStats playerStats;
    private PlayerInventory playerInventory;

    private float nextCheckTime;

    private void Awake()
    {
        playerStats = GetComponent<PlayerStats>();

        playerInventory = GetComponent<PlayerInventory>();
    }

    private void Update()
    {
        if (!IsServer || !IsSpawned)
            return;

        if (!playerStats.IsInitialized.Value ||
            !playerStats.IsAlive)
            return;

        if (Time.time < nextCheckTime)
            return;

        nextCheckTime = Time.time + checkInterval;

        CheckNearbyItems();
    }

    private void CheckNearbyItems()
    {
        Collider2D[] colliders =
            Physics2D.OverlapCircleAll(
                transform.position,
                pickupRange
            );

        foreach (Collider2D hit in colliders)
        {
            WorldItem worldItem =
                hit.GetComponentInParent<WorldItem>();

            if (worldItem == null ||
                !worldItem.IsSpawned)
                continue;

            TryPickup(worldItem);
        }
    }

    private bool TryPickup(WorldItem worldItem)
    {
        if (!IsServer ||
            worldItem == null ||
            !worldItem.IsSpawned)
            return false;

        float distance = Vector2.Distance(
            transform.position,
            worldItem.transform.position
        );

        if (distance > pickupRange)
            return false;

        ItemStack stack = worldItem.GetStack();

        if (stack == null || !stack.IsValid(database))
            return false;

        // Próba dodania do ekwipunku

        if (!playerInventory.TryAddItem(stack))
            return false;

        // Usunięcie przedmiotu dopiero po dodaniu

        worldItem.NetworkObject.Despawn(true);

        return true;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;

        Gizmos.DrawWireSphere(
            transform.position,
            pickupRange
        );
    }
}