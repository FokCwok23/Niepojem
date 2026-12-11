using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;

public static class InventorySyncValidator
{
    public static string Calculate(
        PlayerInventory inventory)
    {
        if (inventory == null)
            return string.Empty;

        int capacity = inventory.GetSyncedCapacity();

        if (capacity <
            InventoryData.DefaultCapacity +
            InventoryData.HotbarCapacity ||
            capacity > InventoryData.MaxTotalCapacity)
            return string.Empty;

        using (MemoryStream stream = new MemoryStream())
        {
            using (BinaryWriter writer = new BinaryWriter(
                stream, Encoding.UTF8, true))
            {
                writer.Write(capacity);

                for (int i = 0; i < capacity; i++)
                {
                    InventorySlotNetworkData slot =
                        inventory.GetSyncedSlot(i);

                    writer.Write(i);
                    writer.Write(slot.IsEmpty);

                    if (slot.IsEmpty)
                        continue;

                    writer.Write(slot.InstanceId.ToString());
                    writer.Write(slot.ItemId.ToString());
                    writer.Write(slot.Amount);
                    writer.Write(slot.Rarity);
                    writer.Write(slot.UpgradeLevel);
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

    public static bool IsValidHash(string hash)
    {
        if (string.IsNullOrEmpty(hash) ||
            hash.Length != 64)
            return false;

        foreach (char character in hash)
        {
            bool isNumber =
                character >= '0' && character <= '9';

            bool isLetter =
                character >= 'A' && character <= 'F';

            if (!isNumber && !isLetter)
                return false;
        }

        return true;
    }
}