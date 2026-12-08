using UnityEngine;

public abstract class EquipmentData : ItemData
{
    [Header("Base Stat Bonuses")]
    public CharacterStats statBonuses = new CharacterStats();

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
            Mathf.RoundToInt(statBonuses.luck * multiplier)
        );
    }
}