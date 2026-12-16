using System;
using UnityEngine;

[Serializable]
public class ItemStack
{
    public ItemInstance item;
    public int amount;

    public ItemStack(ItemInstance item, int amount)
    {
        this.item = item;
        this.amount = amount;
    }

    public int GetMaxStack(ItemDatabase database)
    {
        if (item == null || database == null)
            return 0;

        ItemData data = item.GetData(database);

        if (data == null)
            return 0;

        if (ItemInstance.IsEquipment(data) ||
            data.itemType == ItemType.Tool)
            return 1;

        return data.StackLimit;
    }

    public bool IsValid(ItemDatabase database)
    {
        return database != null &&
            item != null &&
            item.IsValid(database) &&
            amount > 0 &&
            amount <= GetMaxStack(database);
    }

    public bool CanStackWith(
        ItemStack other,
        ItemDatabase database)
    {
        if (other == null ||
            !IsValid(database) ||
            !other.IsValid(database))
            return false;

        return !ReferenceEquals(this, other) &&
            !ReferenceEquals(item, other.item) &&

            !string.Equals(
                item.instanceId,
                other.item.instanceId,
                StringComparison.OrdinalIgnoreCase) &&

            GetMaxStack(database) > 1 &&

            item.itemId == other.item.itemId &&
            item.rarity == other.item.rarity &&
            item.upgradeLevel == other.item.upgradeLevel &&
            item.quality == other.item.quality;
    }

    public int GetFreeSpace(ItemDatabase database)
    {
        return Mathf.Max(
            0,
            GetMaxStack(database) - amount
        );
    }

    public bool IsFull(ItemDatabase database)
    {
        return GetFreeSpace(database) == 0;
    }

    public int Merge(
        ItemStack other,
        ItemDatabase database)
    {
        if (ReferenceEquals(this, other) ||
            !CanStackWith(other, database))
            return 0;

        int transferred = Mathf.Min(
            GetFreeSpace(database),
            other.amount
        );

        amount += transferred;
        other.amount -= transferred;

        return transferred;
    }

    public ItemStack Split(
        int splitAmount,
        ItemDatabase database)
    {
        if (!IsValid(database) ||
            GetMaxStack(database) <= 1 ||
            splitAmount <= 0 ||
            splitAmount >= amount)
            return null;

        ItemInstance newItem = new ItemInstance
        {
            instanceId = Guid.NewGuid().ToString("D"),
            itemId = item.itemId,
            rarity = item.rarity,
            upgradeLevel = item.upgradeLevel,
            quality = item.quality
        };

        amount -= splitAmount;

        return new ItemStack(
            newItem,
            splitAmount
        );
    }
}