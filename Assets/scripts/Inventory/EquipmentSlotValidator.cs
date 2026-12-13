using System.Collections.Generic;

public static class EquipmentSlotValidator
{
    // ==============================
    // ITEM DATA VALIDATION
    // ==============================

    public static bool CanEquip(
        ItemData data,
        EquipmentSlot slot)
    {
        if (data == null ||
            !PlayerEquipment.IsValidSlot(slot))
            return false;

        switch (data.itemType)
        {
            case ItemType.Weapon:
                return data is WeaponData &&
                       slot == EquipmentSlot.Weapon;

            case ItemType.Armor:
                return data is ArmorData armor &&
                       CanEquipArmor(armor, slot);

            case ItemType.Accessory:
                return data is AccessoryData accessory &&
                       accessory.CanEquipInSlot(slot);

            default:
                return false;
        }
    }

    // ==============================
    // ARMOR VALIDATION
    // ==============================

    private static bool CanEquipArmor(
        ArmorData armor,
        EquipmentSlot slot)
    {
        if (armor == null)
            return false;

        switch (armor.armorType)
        {
            case ArmorType.Helmet:
                return slot == EquipmentSlot.Helmet;

            case ArmorType.Chestplate:
                return slot == EquipmentSlot.Chestplate;

            case ArmorType.Leggings:
                return slot == EquipmentSlot.Leggings;

            default:
                return false;
        }
    }

    // ==============================
    // ITEM INSTANCE VALIDATION
    // ==============================

    public static bool CanEquip(
        ItemInstance item,
        EquipmentSlot slot,
        ItemDatabase database)
    {
        if (item == null ||
            database == null ||
            !item.IsValid(database))
            return false;

        ItemData data = item.GetData(database);

        return CanEquip(data, slot);
    }

    // ==============================
    // ITEM STACK VALIDATION
    // ==============================

    public static bool CanEquip(
        ItemStack stack,
        EquipmentSlot slot,
        ItemDatabase database)
    {
        if (stack == null ||
            database == null ||
            !stack.IsValid(database) ||
            stack.amount != 1)
            return false;

        return CanEquip(
            stack.item,
            slot,
            database
        );
    }

    // ==============================
    // AVAILABLE EQUIPMENT SLOTS
    // ==============================

    public static EquipmentSlot[] GetCompatibleSlots(
        ItemData data)
    {
        List<EquipmentSlot> compatibleSlots = new();

        if (data == null)
            return compatibleSlots.ToArray();

        foreach (EquipmentSlot slot
                 in PlayerEquipment.GetAllSlots())
        {
            if (CanEquip(data, slot))
            {
                compatibleSlots.Add(slot);
            }
        }

        return compatibleSlots.ToArray();
    }

    public static EquipmentSlot[] GetCompatibleSlots(
        ItemInstance item,
        ItemDatabase database)
    {
        if (item == null ||
            database == null ||
            !item.IsValid(database))
            return System.Array.Empty<EquipmentSlot>();

        return GetCompatibleSlots(
            item.GetData(database)
        );
    }

    public static EquipmentSlot[] GetCompatibleSlots(
        ItemStack stack,
        ItemDatabase database)
    {
        if (stack == null ||
            database == null ||
            !stack.IsValid(database) ||
            stack.amount != 1)
            return System.Array.Empty<EquipmentSlot>();

        return GetCompatibleSlots(
            stack.item,
            database
        );
    }

    // ==============================
    // AUTOMATIC SLOT SELECTION
    // ==============================

    public static bool TryGetPreferredSlot(
        ItemInstance item,
        PlayerEquipment equipment,
        out EquipmentSlot slot)
    {
        slot = default;

        if (equipment == null ||
            !equipment.IsServer ||
            !equipment.IsSpawned ||
            !equipment.IsEquipmentInitialized.Value)
            return false;

        EquipmentSlot[] compatibleSlots =
            GetCompatibleSlots(
                item,
                equipment.Database
            );

        if (compatibleSlots.Length == 0)
            return false;

        // Prefer an empty compatible slot.

        foreach (EquipmentSlot compatibleSlot
                 in compatibleSlots)
        {
            if (equipment.IsSlotEmpty(compatibleSlot))
            {
                slot = compatibleSlot;
                return true;
            }
        }

        // All compatible slots are occupied.
        // Return the first slot as a swap candidate.

        slot = compatibleSlots[0];

        return true;
    }

    // ==============================
    // SLOT DISPLAY NAMES
    // ==============================

    public static string GetSlotDisplayName(
        EquipmentSlot slot)
    {
        switch (slot)
        {
            case EquipmentSlot.Weapon:
                return "Weapon";

            case EquipmentSlot.Helmet:
                return "Helmet";

            case EquipmentSlot.Chestplate:
                return "Chestplate";

            case EquipmentSlot.Leggings:
                return "Leggings";

            case EquipmentSlot.Necklace:
                return "Necklace";

            case EquipmentSlot.Ring1:
                return "Ring 1";

            case EquipmentSlot.Ring2:
                return "Ring 2";

            default:
                return "Invalid Slot";
        }
    }
}