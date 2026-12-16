using System;
using Unity.Collections;
using Unity.Netcode;

public struct InventorySlotNetworkData :
    INetworkSerializable,
    IEquatable<InventorySlotNetworkData>
{
    public FixedString128Bytes InstanceId;
    public FixedString128Bytes ItemId;

    public int Amount;
    public int Rarity;
    public int UpgradeLevel;
    public int Quality;

    public bool IsEmpty =>
        Amount <= 0 || ItemId.Length == 0;

    public void NetworkSerialize<T>(
        BufferSerializer<T> serializer)
        where T : IReaderWriter
    {
        serializer.SerializeValue(ref InstanceId);
        serializer.SerializeValue(ref ItemId);
        serializer.SerializeValue(ref Amount);
        serializer.SerializeValue(ref Rarity);
        serializer.SerializeValue(ref UpgradeLevel);
        serializer.SerializeValue(ref Quality);
    }

    public bool Equals(InventorySlotNetworkData other)
    {
        return InstanceId.Equals(other.InstanceId) &&
               ItemId.Equals(other.ItemId) &&
               Amount == other.Amount &&
               Rarity == other.Rarity &&
               UpgradeLevel == other.UpgradeLevel &&
               Quality == other.Quality;
    }

    public static InventorySlotNetworkData FromSlot(
        InventorySlot slot)
    {
        if (slot == null || slot.IsEmpty)
            return default;

        ItemStack stack = slot.stack;

        return new InventorySlotNetworkData
        {
            InstanceId = new FixedString128Bytes(
                stack.item.instanceId),

            ItemId = new FixedString128Bytes(
                stack.item.itemId),

            Amount = stack.amount,
            Rarity = (int)stack.item.rarity,
            UpgradeLevel = stack.item.upgradeLevel,
            Quality = (int)stack.item.quality
        };
    }
}