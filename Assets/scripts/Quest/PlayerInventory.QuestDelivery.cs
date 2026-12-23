using System;
using System.Collections.Generic;

public partial class PlayerInventory
{
    // Owner preview only. The server independently checks the live inventory.
    public int GetQuestDeliveryAmount(string itemId)
    {
        if (!IsSpawned || !IsOwner || !ItemDatabase.IsValidItemId(itemId))
            return 0;

        long total = 0;
        for (int i = 0; i < GetSyncedCapacity(); i++)
        {
            InventorySlotNetworkData slot = GetSyncedSlot(i);
            if (!slot.IsEmpty && slot.ItemId.ToString() == itemId)
                total += slot.Amount;
        }
        return (int)Math.Min(int.MaxValue, total);
    }

    internal bool TryPlanQuestDelivery(string itemId, ItemData configuredItem, int amount,
        out InventoryData plan, out string reason)
    {
        plan = null;
        reason = null;

        if (!CanModifyInventory || !ItemDatabase.IsValidItemId(itemId) || amount <= 0)
        {
            reason = "Delivery inventory is unavailable.";
            return false;
        }

        ItemData registered = database.GetItem(itemId);
        if (registered == null || (configuredItem != null && configuredItem != registered))
        {
            reason = "Delivery item is not registered: " + itemId;
            return false;
        }

        InventorySaveData snapshot = InventorySerializer.Capture(inventory, database);
        if (snapshot == null || !InventoryLoader.TryLoad(snapshot, database, out InventoryData draft))
        {
            reason = "Inventory could not be copied.";
            return false;
        }

        List<int> matching = new List<int>();
        long owned = 0;
        for (int i = 0; i < draft.Capacity; i++)
        {
            InventorySlot slot = draft.GetSlot(i);
            if (slot.IsEmpty || slot.stack.item.itemId != itemId)
                continue;

            if (!slot.stack.IsValid(database))
            {
                reason = "Invalid delivery item stack.";
                return false;
            }

            owned += slot.stack.amount;
            matching.Add(i);
        }

        if (owned < amount)
        {
            reason = "Not enough " + registered.itemName + " (" + owned + "/" + amount + ").";
            return false;
        }

        // Prefer lower-quality materials. Matching quality uses stable slot order.
        matching.Sort((a, b) =>
        {
            int result = ((int)draft.GetSlot(a).stack.item.quality)
                .CompareTo((int)draft.GetSlot(b).stack.item.quality);
            return result == 0 ? a.CompareTo(b) : result;
        });

        int remaining = amount;
        foreach (int i in matching)
        {
            if (remaining == 0) break;
            InventorySlot slot = draft.GetSlot(i);
            int remove = Math.Min(remaining, slot.stack.amount);
            slot.stack.amount -= remove;
            remaining -= remove;
            if (slot.stack.amount == 0)
                slot.stack = null;
        }

        if (remaining != 0 || InventorySerializer.Capture(draft, database) == null)
        {
            reason = "Invalid planned delivery inventory.";
            return false;
        }

        plan = draft;
        return true;
    }
}
