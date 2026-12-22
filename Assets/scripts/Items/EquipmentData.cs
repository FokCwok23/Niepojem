using UnityEngine;

public abstract class EquipmentData : ItemData
{
    [Header("Base Stat Bonuses")]
    public CharacterStats statBonuses = new CharacterStats();

    [Header("Defense Bonuses")]
    [Min(0)] public int armor;
    [Min(0)] public int magicResistance;

    public CharacterStats GetStatBonuses(ItemInstance item)
    {
        if (item == null || item.itemId != itemId)
            return new CharacterStats();

        float multiplier = item.GetTotalMultiplier();

        return new CharacterStats(
            Mathf.RoundToInt(statBonuses.strength * multiplier),
            Mathf.RoundToInt(statBonuses.dexterity * multiplier),
            Mathf.RoundToInt(statBonuses.intelligence * multiplier),
            Mathf.RoundToInt(statBonuses.vitality * multiplier),
            Mathf.RoundToInt(statBonuses.precision * multiplier),
            Mathf.RoundToInt(statBonuses.faith * multiplier)
        );
    }

    public int GetArmor(ItemInstance item)
    {
        if (item == null || item.itemId != itemId)
            return 0;

        return Mathf.RoundToInt(
            armor * item.GetTotalMultiplier()
        );
    }

    public int GetMagicResistance(ItemInstance item)
    {
        if (item == null || item.itemId != itemId)
            return 0;

        return Mathf.RoundToInt(
            magicResistance * item.GetTotalMultiplier()
        );
    }
}