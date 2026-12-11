using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public static class InventoryTransitionManager
{
    // ==============================
    // LOCK PARTY INVENTORIES
    // ==============================

    public static bool LockParty(
        IEnumerable<ulong> participants)
    {
        var manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsServer ||
            !manager.IsListening ||
            participants == null)
            return false;

        var locks = new List<InventoryTransitionLock>();
        var uniqueParticipants = new HashSet<ulong>();

        // Validate all participants before locking.

        foreach (ulong clientId in participants)
        {
            if (!uniqueParticipants.Add(clientId))
                continue;

            if (!manager.ConnectedClients.TryGetValue(
                clientId, out var client))
                return false;

            if (client.PlayerObject == null ||
                !client.PlayerObject.IsSpawned)
                return false;

            InventoryTransitionLock inventoryLock =
                client.PlayerObject
                    .GetComponent<InventoryTransitionLock>();

            if (inventoryLock == null ||
                !inventoryLock.IsSpawned ||
                inventoryLock.IsLocked.Value)
                return false;

            locks.Add(inventoryLock);
        }

        if (locks.Count == 0)
            return false;

        var acquiredLocks =
            new List<InventoryTransitionLock>();

        foreach (InventoryTransitionLock inventoryLock
            in locks)
        {
            if (!inventoryLock.LockInventory())
            {
                foreach (var acquiredLock in acquiredLocks)
                {
                    acquiredLock.UnlockInventory();
                }

                Debug.LogError(
                    "[InventoryTransition] Lock failed."
                );

                return false;
            }

            acquiredLocks.Add(inventoryLock);
        }

        Debug.Log(
            $"[InventoryTransition] Locked " +
            $"{locks.Count} inventories."
        );

        return true;
    }

    // ==============================
    // UNLOCK PARTY INVENTORIES
    // ==============================

    public static void UnlockParty(
        IEnumerable<ulong> participants)
    {
        var manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsServer ||
            participants == null)
            return;

        foreach (ulong clientId in participants)
        {
            UnlockPlayer(clientId);
        }
    }

    // ==============================
    // UNLOCK SINGLE PLAYER
    // ==============================

    public static bool UnlockPlayer(ulong clientId)
    {
        var manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsServer)
            return false;

        if (!manager.ConnectedClients.TryGetValue(
            clientId, out var client))
            return false;

        if (client.PlayerObject == null ||
            !client.PlayerObject.IsSpawned)
            return false;

        InventoryTransitionLock inventoryLock =
            client.PlayerObject
                .GetComponent<InventoryTransitionLock>();

        if (inventoryLock == null)
            return false;

        return inventoryLock.UnlockInventory();
    }

    // ==============================
    // CHECK PLAYER LOCK
    // ==============================

    public static bool IsPlayerLocked(ulong clientId)
    {
        var manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsServer)
            return false;

        if (!manager.ConnectedClients.TryGetValue(
            clientId, out var client))
            return false;

        if (client.PlayerObject == null)
            return false;

        InventoryTransitionLock inventoryLock =
            client.PlayerObject
                .GetComponent<InventoryTransitionLock>();

        return inventoryLock != null &&
               inventoryLock.IsSpawned &&
               inventoryLock.IsLocked.Value;
    }

    // ==============================
    // CHECK PARTY LOCKS
    // ==============================

    public static bool IsPartyLocked(
        IEnumerable<ulong> participants)
    {
        if (participants == null)
            return false;

        int participantCount = 0;

        foreach (ulong clientId in participants)
        {
            participantCount++;

            if (!IsPlayerLocked(clientId))
                return false;
        }

        return participantCount > 0;
    }
}