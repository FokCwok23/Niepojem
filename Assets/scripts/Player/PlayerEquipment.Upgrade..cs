using System;
using UnityEngine;

public partial class PlayerEquipment
{
    internal bool TryPrepareEquipmentUpgrade(
        EquipmentSlot slot,
        InventorySlotNetworkData expected,
        out ItemInstance item)
    {
        item = null;

        if (!CanModifyEquipment)
            return false;

        int index = GetSlotIndex(slot);

        if (index < 0 ||
            index >= equippedItems.Length ||
            index >= NetworkSlots.Count)
            return false;

        ItemInstance current = equippedItems[index];

        if (current == null ||
            !current.CanUpgrade(database))
            return false;

        if (!ToNetworkData(current).Equals(expected))
            return false;

        if (!HasUniqueSource(current, -1, index))
            return false;

        item = CloneItem(current);

        return true;
    }

    internal bool SetEquipmentUpgradeLevel(
        EquipmentSlot slot,
        string instanceId,
        int level)
    {
        if (!IsServer || !IsSpawned)
            return false;

        if (level < 0 ||
            level > ItemInstance.MaxUpgradeLevel)
            return false;

        int index = GetSlotIndex(slot);

        if (index < 0 ||
            index >= equippedItems.Length)
            return false;

        ItemInstance item = equippedItems[index];

        if (item == null ||
            !SameId(item.instanceId, instanceId))
            return false;

        ItemInstance replacement = CloneItem(item);

        replacement.upgradeLevel = level;

        if (!replacement.IsValid(database))
            return false;

        equippedItems[index] = replacement;

        return true;
    }

    internal void PublishEquipmentUpgrade(
        EquipmentSlot slot)
    {
        if (!IsServer || !IsSpawned)
            return;

        int index = GetSlotIndex(slot);

        if (index < 0 ||
            index >= NetworkSlots.Count)
            return;

        NetworkSlots[index] =
            ToNetworkData(equippedItems[index]);

        NotifyEquipmentChanged();
    }

    internal bool HasUniqueUpgradeTarget(
        ItemInstance item,
        int inventoryIndex)
    {
        return CanModifyEquipment &&
               HasUniqueSource(
                   item,
                   inventoryIndex,
                   -1
               );
    }
}