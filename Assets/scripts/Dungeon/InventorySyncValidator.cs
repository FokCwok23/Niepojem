using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;

public static class InventorySyncValidator
{
    public static string Calculate(
        PlayerInventory inventory)
    {
        if (inventory == null ||
            !inventory.IsSpawned)
            return string.Empty;

        PlayerEquipment equipment =
            inventory.GetComponent<PlayerEquipment>();

        if (equipment == null ||
            !equipment.IsSpawned ||
            !equipment.IsEquipmentInitialized.Value ||
            equipment.NetworkSlots.Count !=
                PlayerEquipment.SlotCount)
            return string.Empty;

        int capacity =
            inventory.GetSyncedCapacity();

        if (capacity <
            InventoryData.DefaultCapacity +
            InventoryData.HotbarCapacity ||
            capacity > InventoryData.MaxTotalCapacity)
            return string.Empty;

        using (MemoryStream stream = new MemoryStream())
        {
            using (BinaryWriter writer = new BinaryWriter(
                stream,
                Encoding.UTF8,
                true))
            {
                // Inventory

                writer.Write(capacity);

                for (int i = 0; i < capacity; i++)
                {
                    writer.Write(i);

                    WriteSlot(
                        writer,
                        inventory.GetSyncedSlot(i)
                    );
                }

                // Equipment

                writer.Write(PlayerEquipment.SlotCount);

                foreach (EquipmentSlot slot
                         in PlayerEquipment.GetAllSlots())
                {
                    writer.Write((int)slot);

                    WriteSlot(
                        writer,
                        equipment.GetSyncedSlot(slot)
                    );
                }

                writer.Flush();
            }

            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash =
                    sha.ComputeHash(stream.ToArray());

                return BitConverter
                    .ToString(hash)
                    .Replace("-", string.Empty);
            }
        }
    }

    private static void WriteSlot(
        BinaryWriter writer,
        InventorySlotNetworkData slot)
    {
        writer.Write(slot.IsEmpty);

        if (slot.IsEmpty)
            return;

        writer.Write(slot.InstanceId.ToString());
        writer.Write(slot.ItemId.ToString());
        writer.Write(slot.Amount);
        writer.Write(slot.Rarity);
        writer.Write(slot.UpgradeLevel);
    }

    public static bool IsValidHash(string hash)
    {
        if (string.IsNullOrEmpty(hash) ||
            hash.Length != 64)
            return false;

        foreach (char character in hash)
        {
            bool isNumber =
                character >= '0' &&
                character <= '9';

            bool isLetter =
                character >= 'A' &&
                character <= 'F';

            if (!isNumber && !isLetter)
                return false;
        }

        return true;
    }
}