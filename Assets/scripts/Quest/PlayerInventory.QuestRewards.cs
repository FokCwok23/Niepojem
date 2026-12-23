using System;
using System.Collections.Generic;

// Builds a complete reward plan before changing the live inventory.
// No RPCs: only the server-side quest completion path calls these methods.
public partial class PlayerInventory
{
    internal bool TryPlanQuestRewards(QuestRewardData rewards, out InventoryData plan, out string reason)
    {
        plan = null;
        reason = null;

        if (rewards == null || !rewards.IsValid() || rewards.HasRandomRewards)
        {
            reason = "Inventory rewards must be resolved on the server first.";
            return false;
        }

        if (!CanModifyInventory)
        {
            reason = "Inventory is unavailable.";
            return false;
        }

        InventorySaveData current = InventorySerializer.Capture(inventory, database);
        if (current == null || !InventoryLoader.TryLoad(current, database, out InventoryData draft))
        {
            reason = "Inventory could not be copied.";
            return false;
        }

        HashSet<string> newIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (QuestItemReward line in rewards.items ?? Array.Empty<QuestItemReward>())
        {
            ItemData data = database.GetItem(line.item.itemId);
            if (data == null || data != line.item)
            {
                reason = "Reward item is not registered: " + line.item.itemId;
                return false;
            }

            int remaining = line.amount;
            while (remaining > 0)
            {
                ItemInstance item = ItemInstance.Create(data);
                if (item == null || !newIds.Add(item.instanceId) ||
                    !InventoryDuplicateGuard.IsInstanceAvailable(item.instanceId))
                {
                    reason = "Invalid reward item.";
                    return false;
                }

                int limit = new ItemStack(item, 1).GetMaxStack(database);
                if (limit < 1)
                {
                    reason = "Invalid reward stack limit.";
                    return false;
                }

                ItemStack incoming = new ItemStack(item, Math.Min(remaining, limit));
                if (!incoming.IsValid(database))
                {
                    reason = "Invalid reward stack.";
                    return false;
                }

                int left = incoming.amount;
                // Fill compatible existing stacks, then an empty slot.
                for (int i = 0; i < draft.Capacity && left > 0; i++)
                {
                    InventorySlot slot = draft.GetSlot(i);
                    if (slot.IsEmpty || !slot.stack.CanStackWith(incoming, database))
                        continue;

                    int add = Math.Min(left, slot.stack.GetFreeSpace(database));
                    slot.stack.amount += add;
                    left -= add;
                }

                if (left > 0)
                {
                    int empty = draft.FindEmptySlot();
                    if (empty < 0)
                    {
                        reason = "Not enough inventory space for quest rewards.";
                        return false;
                    }

                    draft.GetSlot(empty).stack = new ItemStack(item, left);
                }

                remaining -= incoming.amount;
            }
        }

        if (InventorySerializer.Capture(draft, database) == null)
        {
            reason = "Invalid planned reward inventory.";
            return false;
        }

        plan = draft;
        return true;
    }

    internal InventoryData ApplyPlannedQuestRewards(InventoryData plan)
    {
        // Called synchronously immediately after a successful server plan.
        InventoryData previous = inventory;
        inventory = plan;
        SynchronizeInventory();
        return previous;
    }
}
