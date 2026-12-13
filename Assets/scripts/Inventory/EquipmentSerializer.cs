using System;
using System.Collections.Generic;

public static class EquipmentSerializer
{
    public const int CurrentSaveVersion = 1;

    // ==============================
    // STRUCTURE VALIDATION
    // ==============================

    public static bool ValidateSaveStructure(
        EquipmentSaveData save)
    {
        // Old characters have no equipment data.

        if (save == null)
            return true;

        if (save.saveVersion != CurrentSaveVersion ||
            save.slots == null ||
            save.slots.Count > PlayerEquipment.SlotCount)
            return false;

        HashSet<EquipmentSlot> usedSlots = new();

        HashSet<Guid> instanceIds = new();

        foreach (EquipmentSlotSaveData entry in save.slots)
        {
            if (entry == null ||
                !PlayerEquipment.IsValidSlot(entry.slot))
                return false;

            if (!usedSlots.Add(entry.slot))
                return false;

            if (!Guid.TryParseExact(
                    entry.instanceId,
                    "D",
                    out Guid id) ||
                id == Guid.Empty)
                return false;

            if (!instanceIds.Add(id))
                return false;

            if (!ItemDatabase.IsValidItemId(
                entry.itemId))
                return false;

            if (!Enum.IsDefined(
                typeof(ItemRarity),
                entry.rarity))
                return false;

            if (entry.upgradeLevel < 0 ||
                entry.upgradeLevel > 10)
                return false;
        }

        return true;
    }

    // ==============================
    // LOAD
    // ==============================

    public static bool TryLoad(
        EquipmentSaveData save,
        ItemDatabase database,
        out ItemInstance[] items)
    {
        items = null;

        if (database == null ||
            !ValidateSaveStructure(save))
            return false;

        ItemInstance[] result =
            new ItemInstance[PlayerEquipment.SlotCount];

        if (save == null)
        {
            items = result;

            return true;
        }

        foreach (EquipmentSlotSaveData entry in save.slots)
        {
            ItemData data =
                database.GetItem(entry.itemId);

            // Missing item assets are skipped,
            // consistently with inventory loading.

            if (data == null)
                continue;

            ItemInstance item = new ItemInstance
            {
                instanceId = entry.instanceId,
                itemId = entry.itemId,
                rarity = entry.rarity,
                upgradeLevel = entry.upgradeLevel
            };

            if (!item.IsValid(database) ||
                !EquipmentSlotValidator.CanEquip(
                    item,
                    entry.slot,
                    database))
                return false;

            int index =
                PlayerEquipment.GetSlotIndex(entry.slot);

            if (index < 0 || result[index] != null)
                return false;

            result[index] = item;
        }

        items = result;

        return true;
    }

    // ==============================
    // CAPTURE
    // ==============================

    public static EquipmentSaveData Capture(
        PlayerEquipment equipment)
    {
        if (equipment == null ||
            !equipment.IsSpawned ||
            (!equipment.IsServer && !equipment.IsOwner) ||
            !equipment.IsEquipmentInitialized.Value ||
            equipment.Database == null)
            return null;

        EquipmentSaveData save =
            new EquipmentSaveData();

        foreach (EquipmentSlot slot
                 in PlayerEquipment.GetAllSlots())
        {
            ItemInstance item =
                equipment.GetEquippedItem(slot);

            if (item == null)
            {
                if (!equipment.GetSyncedSlot(slot).IsEmpty)
                    return null;

                continue;
            }

            if (!item.IsValid(equipment.Database) ||
                !EquipmentSlotValidator.CanEquip(
                    item,
                    slot,
                    equipment.Database))
                return null;

            save.slots.Add(
                new EquipmentSlotSaveData
                {
                    slot = slot,
                    instanceId = item.instanceId,
                    itemId = item.itemId,
                    rarity = item.rarity,
                    upgradeLevel = item.upgradeLevel
                }
            );
        }

        return ValidateSaveStructure(save)
            ? save
            : null;
    }

    // ==============================
    // CROSS-CONTAINER VALIDATION
    // ==============================

    public static bool ValidateCombinedSave(
        InventorySaveData inventory,
        EquipmentSaveData equipment,
        ItemDatabase database)
    {
        if (inventory == null ||
            inventory.slots == null ||
            database == null ||
            !ValidateSaveStructure(equipment))
            return false;

        if (!TryLoad(
            equipment,
            database,
            out _))
            return false;

        HashSet<Guid> ids = new();

        foreach (InventorySlotSaveData entry
                 in inventory.slots)
        {
            if (entry == null ||
                !Guid.TryParseExact(
                    entry.instanceId,
                    "D",
                    out Guid id) ||
                id == Guid.Empty ||
                !ids.Add(id))
                return false;
        }

        if (equipment == null)
            return true;

        foreach (EquipmentSlotSaveData entry
                 in equipment.slots)
        {
            if (!Guid.TryParseExact(
                    entry.instanceId,
                    "D",
                    out Guid id) ||
                id == Guid.Empty ||
                !ids.Add(id))
                return false;
        }

        return true;
    }

    // ==============================
    // SAVE COMPARISON
    // ==============================

    public static bool AreEqual(
        EquipmentSaveData first,
        EquipmentSaveData second)
    {
        if (!ValidateSaveStructure(first) ||
            !ValidateSaveStructure(second))
            return false;

        int firstCount =
            first?.slots?.Count ?? 0;

        int secondCount =
            second?.slots?.Count ?? 0;

        if (firstCount != secondCount)
            return false;

        if (firstCount == 0)
            return true;

        Dictionary<EquipmentSlot, EquipmentSlotSaveData>
            entries = new();

        foreach (EquipmentSlotSaveData entry in second.slots)
        {
            entries.Add(entry.slot, entry);
        }

        foreach (EquipmentSlotSaveData entry in first.slots)
        {
            if (!entries.TryGetValue(
                entry.slot,
                out EquipmentSlotSaveData other))
                return false;

            if (!string.Equals(
                    entry.instanceId,
                    other.instanceId,
                    StringComparison.OrdinalIgnoreCase) ||
                entry.itemId != other.itemId ||
                entry.rarity != other.rarity ||
                entry.upgradeLevel != other.upgradeLevel)
                return false;
        }

        return true;
    }
}