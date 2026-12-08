using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(PlayerStats))]
public class PlayerItemPickup : NetworkBehaviour
{
    [Header("Pickup Settings")]
    [SerializeField, Min(0.1f)]
    private float pickupRange = 1.5f;

    [SerializeField, Min(0.05f)]
    private float checkInterval = 0.2f;

    [Header("References")]
    [SerializeField] private ItemDatabase database;

    private PlayerStats playerStats;
    private float nextCheckTime;

    private readonly List<ItemStack> collectedItems = new();

    private void Awake()
    {
        playerStats = GetComponent<PlayerStats>();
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
        Collider2D[] colliders = Physics2D.OverlapCircleAll(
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

        ItemData data = stack.item.GetData(database);

        // Temporary inventory for testing.
        collectedItems.Add(stack);

        Debug.Log(
            $"[Pickup] Player {OwnerClientId} collected " +
            $"{stack.amount}x {data.itemName} | " +
            $"{stack.item.rarity} +{stack.item.upgradeLevel}"
        );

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