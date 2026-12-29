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

    private readonly HashSet<WorldItem> checkedItems =
        new HashSet<WorldItem>();

    // ==============================
    // INITIALIZATION
    // ==============================

    private void Awake()
    {
        playerStats = GetComponent<PlayerStats>();

        playerInventory =
            GetComponent<PlayerInventory>();

        playerNotification =
            GetComponent<PlayerNotification>();
    }

    public override void OnNetworkSpawn()
    {
        nextCheckTime = 0f;

        checkedItems.Clear();
    }

    // ==============================
    // UPDATE
    // ==============================

    private void Update()
    {
        if (!IsServer || !IsSpawned)
            return;

        if (database == null ||
            playerStats == null ||
            playerInventory == null)
            return;

        if (!playerStats.IsInitialized.Value ||
            !playerStats.IsAlive || !playerInventory.CanModifyInventory)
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
        checkedItems.Clear();

        Collider2D[] colliders =
            Physics2D.OverlapCircleAll(
                transform.position,
                pickupRange
            );

        foreach (Collider2D hit in colliders)
        {
            if (hit == null)
                continue;

            WorldItem worldItem =
                hit.GetComponentInParent<WorldItem>();

            if (worldItem == null ||
                !worldItem.IsSpawned)
                continue;

            if (!checkedItems.Add(worldItem))
                continue;

            TryPickup(worldItem);
        }

        checkedItems.Clear();
    }

    // ==============================
    // PICKUP VALIDATION
    // ==============================

    private bool CanAttemptPickup(WorldItem worldItem)
    {
        if (!IsServer ||
            !IsSpawned ||
            worldItem == null ||
            !worldItem.IsSpawned ||
            database == null ||
            playerStats == null ||
            playerInventory == null)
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

        return worldItem.CanBePickedUpBy(
            OwnerClientId
        );
    }

    // ==============================
    // PICKUP
    // ==============================

    private bool TryPickup(WorldItem worldItem)
    {
        if (!CanAttemptPickup(worldItem))
            return false;

        // Reserve the world item before reading its data.

        if (!worldItem.TryBeginPickup(OwnerClientId))
            return false;

        bool releaseReservation = true;

        try
        {
            ItemStack stack = worldItem.GetStack();

            if (stack == null ||
                !stack.IsValid(database))
                return false;

            // Invalid operations are not inventory full.

            if (!InventoryDuplicateGuard.IsInstanceAvailable(stack.item.instanceId, worldItem))
                return false;

            if (!playerInventory.CanReceivePickup(stack))
                return false;

            int availableSpace =
                playerInventory.GetAvailableItemSpace(stack);

            if (availableSpace <= 0)
            {
                NotifyInventoryFull();

                return false;
            }

            int originalAmount = stack.amount;
            string questItemId = stack.item.itemId;
            bool countsForCollect = !worldItem.WasDroppedByPlayer;


            // From this point an exception could occur
            // after inventory data has already changed.

            releaseReservation = false;

            int pickedAmount =
                playerInventory.TryAddReservedWorldItem(worldItem);

            if (pickedAmount <= 0)
            {
                releaseReservation = true;

                return false;
            }

            // Finalize the committed pickup.

            if (!worldItem.CompletePickup(pickedAmount))
            {
                Debug.LogError(
                    "[Pickup] Failed to finalize committed pickup!"
                );

                // Keep the reservation to prevent duplication.

                return false;
            }

            releaseReservation = true;

            // Count only a finalized, real pickup, and only the actual amount.
            // Recollecting items dropped by any player never grants credit.
            if (countsForCollect)
            {
                try
                {
                    QuestManager.Instance?.ReportCommittedPickup(
                        GetComponent<PlayerCharacter>(), questItemId, pickedAmount);
                }
                catch (System.Exception exception)
                {
                    Debug.LogException(exception, this);
                }
            }

            // Notify only when some items remain.

            if (pickedAmount < originalAmount)
            {
                NotifyInventoryFull();
            }

            return true;
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception);

            return false;
        }
        finally
        {
            if (releaseReservation &&
                worldItem != null &&
                worldItem.IsSpawned)
            {
                worldItem.CancelPickup();
            }
        }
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
    // NETWORK DESPAWN
    // ==============================

    public override void OnNetworkDespawn()
    {
        checkedItems.Clear();

        nextCheckTime = 0f;

        base.OnNetworkDespawn();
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