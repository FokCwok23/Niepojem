using System;
using System.Collections.Generic;

public partial class PlayerInventory
{
    // One server transaction, draft first. No item granted if price cannot be
    // paid, inventory is full, or synchronization fails.
    internal bool TryEncounterTrade(ItemData cost, int costAmount, ItemData reward,
        int rewardAmount, out string reason)
    {
        reason = "Inventory unavailable.";
        if (!CanModifyInventory || reward == null || rewardAmount < 1 || rewardAmount > 10000 ||
            database.GetItem(reward.itemId) != reward) return false;
        var sync = GetComponent<InventorySynchronization>();
        if (sync == null) return false;
        InventoryData draft;
        if (cost != null)
        {
            if (!TryPlanQuestDelivery(cost.itemId, cost, costAmount, out draft, out reason)) return false;
        }
        else
        {
            var snapshot = InventorySerializer.Capture(inventory, database);
            if (snapshot == null || !InventoryLoader.TryLoad(snapshot, database, out draft)) return false;
        }

        HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int remaining = rewardAmount;
        while (remaining > 0)
        {
            var item = ItemInstance.Create(reward);
            if (item == null || !ids.Add(item.instanceId) ||
                !InventoryDuplicateGuard.IsInstanceAvailable(item.instanceId))
            { reason = "Invalid reward instance."; return false; }
            int limit = new ItemStack(item, 1).GetMaxStack(database);
            if (limit < 1) { reason = "Invalid reward stack limit."; return false; }
            var stack = new ItemStack(item, Math.Min(remaining, limit));
            if (!stack.IsValid(database)) { reason = "Invalid reward stack."; return false; }
            int left = stack.amount;
            for (int i = 0; i < draft.Capacity && left > 0; i++)
            {
                var slot = draft.GetSlot(i);
                if (slot.IsEmpty || !slot.stack.CanStackWith(stack, database)) continue;
                int add = Math.Min(left, slot.stack.GetFreeSpace(database));
                slot.stack.amount += add;
                left -= add;
            }
            if (left > 0)
            {
                int empty = draft.FindEmptySlot();
                if (empty < 0) { reason = "Not enough inventory space."; return false; }
                draft.GetSlot(empty).stack = new ItemStack(item, left);
            }
            remaining -= stack.amount;
        }
        if (InventorySerializer.Capture(draft, database) == null)
        { reason = "Invalid result inventory."; return false; }

        var previous = ApplyPlannedQuestRewards(draft);
        if (!sync.ForceServerSynchronization())
        {
            ApplyPlannedQuestRewards(previous);
            sync.ForceServerSynchronization();
            reason = "Inventory synchronization failed.";
            return false;
        }
        reason = null;
        return true;
    }
}
