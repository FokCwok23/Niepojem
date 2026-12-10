using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(PlayerInventory))]
[RequireComponent(typeof(PlayerNotification))]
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
    private PlayerNotification playerNotification;

    private float nextCheckTime;

    private void Awake()
    {
        playerStats =
            GetComponent<PlayerStats>();

        playerInventory =
            GetComponent<PlayerInventory>();

        playerNotification =
            GetComponent<PlayerNotification>();
    }

    // ==============================
    // UPDATE
    // ==============================

    private void Update()
    {
        if (!IsServer || !IsSpawned)
            return;

        if (!playerStats.IsInitialized.Value ||
            !playerStats.IsAlive)
            return;

        if (Time.time < nextCheckTime)
            return;

        nextCheckTime =
            Time.time + checkInterval;

        CheckNearbyItems();
    }

    // ==============================
    // FIND NEARBY ITEMS
    // ==============================

    private void CheckNearbyItems()
    {
        Collider2D[] colliders =
            Physics2D.OverlapCircleAll(
                transform.position,
                pickupRange
            );

        var checkedItems =
            new HashSet<WorldItem>();

        foreach (Collider2D hit in colliders)
        {
            WorldItem worldItem =
                hit.GetComponentInParent<WorldItem>();

            if (worldItem == null ||
                !worldItem.IsSpawned)
                continue;

            if (!checkedItems.Add(worldItem))
                continue;

            TryPickup(worldItem);
        }
    }

    // ==============================
    // PICKUP
    // ==============================

    private bool TryPickup(WorldItem worldItem)
    {
        if (!IsServer ||
            !IsSpawned ||
            worldItem == null ||
            !worldItem.IsSpawned ||
            database == null)
            return false;

        if (!playerStats.IsInitialized.Value ||
            !playerStats.IsAlive)
            return false;

        float distance = Vector2.Distance(
            transform.position,
            worldItem.transform.position
        );

        if (float.IsNaN(distance) ||
            float.IsInfinity(distance) ||
            distance > pickupRange)
            return false;

        // Check pickup protection.

        if (!worldItem.CanBePickedUpBy(OwnerClientId))
            return false;

        ItemStack stack = worldItem.GetStack();

        if (stack == null ||
            !stack.IsValid(database))
            return false;

        // Check available space.

        int availableSpace =
            playerInventory.GetAvailableItemSpace(stack);

        if (availableSpace <= 0)
        {
            NotifyInventoryFull();

            return false;
        }

        // Reserve world item.

        if (!worldItem.TryBeginPickup(OwnerClientId))
            return false;

        int originalAmount = stack.amount;

        // Add as many items as possible.

        int pickedAmount =
            playerInventory.TryAddItemPartial(stack);

        if (pickedAmount <= 0)
        {
            worldItem.CancelPickup();

            return false;
        }

        // Update remaining world item amount.

        if (!worldItem.CompletePickup(pickedAmount))
        {
            Debug.LogError(
                "[Pickup] Failed to complete committed pickup!"
            );

            // Keep the reservation to prevent duplication.

            return false;
        }

        // Partial pickup.

        if (pickedAmount < originalAmount)
        {
            Debug.Log(
                $"[Pickup] Player {OwnerClientId} " +
                $"picked up {pickedAmount}/{originalAmount}. " +
                $"Remaining: {originalAmount - pickedAmount}."
            );

            NotifyInventoryFull();
        }
        else
        {
            Debug.Log(
                $"[Pickup] Player {OwnerClientId} " +
                $"picked up {pickedAmount} item(s)."
            );
        }

        return true;
    }

    // ==============================
    // NOTIFICATIONS
    // ==============================

    private void NotifyInventoryFull()
    {
        if (!IsServer || !IsSpawned)
            return;

        if (playerNotification == null)
            return;

        playerNotification.NotifyInventoryFull();
    }

    // ==============================
    // GIZMOS
    // ==============================

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;

        Gizmos.DrawWireSphere(
            transform.position,
            pickupRange
        );
    }
}