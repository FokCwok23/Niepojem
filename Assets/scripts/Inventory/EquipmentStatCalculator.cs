using UnityEngine;

public static class EquipmentStatCalculator
{
    // ==============================
    // PRIMARY STATISTICS
    // ==============================

    public static CharacterStats CalculateStats(
        PlayerEquipment equipment)
    {
        CharacterStats result =
            new CharacterStats();

        if (!CanCalculate(equipment))
            return result;

        foreach (EquipmentSlot slot
                 in PlayerEquipment.GetAllSlots())
        {
            ItemInstance item =
                equipment.GetEquippedItem(slot);

            if (item == null)
                continue;

            EquipmentData data =
                item.GetData(equipment.Database)
                    as EquipmentData;

            if (data == null ||
                data.statBonuses == null)
                continue;

            CharacterStats bonus =
                data.GetStatBonuses(item);

            result += bonus;
        }

        return result;
    }

    // ==============================
    // ARMOR
    // ==============================

    public static int CalculateArmor(
        PlayerEquipment equipment)
    {
        if (!CanCalculate(equipment))
            return 0;

        long total = 0;

        foreach (EquipmentSlot slot
                 in PlayerEquipment.GetAllSlots())
        {
            ItemInstance item =
                equipment.GetEquippedItem(slot);

            if (item == null)
                continue;

            EquipmentData data =
                item.GetData(equipment.Database)
                    as EquipmentData;

            if (data == null)
                continue;

            total += Mathf.Max(
                0,
                data.GetArmor(item)
            );
        }

        return (int)System.Math.Min(
            total,
            int.MaxValue
        );
    }

    // ==============================
    // MAGIC RESISTANCE
    // ==============================

    public static int CalculateMagicResistance(
        PlayerEquipment equipment)
    {
        if (!CanCalculate(equipment))
            return 0;

        long total = 0;

        foreach (EquipmentSlot slot
                 in PlayerEquipment.GetAllSlots())
        {
            ItemInstance item =
                equipment.GetEquippedItem(slot);

            if (item == null)
                continue;

            EquipmentData data =
                item.GetData(equipment.Database)
                    as EquipmentData;

            if (data == null)
                continue;

            total += Mathf.Max(
                0,
                data.GetMagicResistance(item)
            );
        }

        return (int)System.Math.Min(
            total,
            int.MaxValue
        );
    }

    // ==============================
    // FINAL CHARACTER STATS
    // ==============================

    public static CharacterStats CalculateTotalStats(
        CharacterStats baseStats,
        PlayerEquipment equipment)
    {
        if (baseStats == null)
            baseStats = new CharacterStats();

        CharacterStats bonuses =
            CalculateStats(equipment);

        CharacterStats total =
            baseStats + bonuses;

        return new CharacterStats(
            Mathf.Max(0, total.strength),
            Mathf.Max(0, total.dexterity),
            Mathf.Max(0, total.intelligence),
            Mathf.Max(0, total.vitality),
            Mathf.Max(0, total.precision),
            Mathf.Max(0, total.faith)
        );
    }

    private static bool CanCalculate(
        PlayerEquipment equipment)
    {
        return equipment != null &&
               equipment.IsSpawned &&
               (equipment.IsServer || equipment.IsOwner) &&
               equipment.IsEquipmentInitialized.Value &&
               equipment.Database != null;
    }
}