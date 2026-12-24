using UnityEngine;

[CreateAssetMenu(
    fileName = "NewConsumable",
    menuName = "Items/Consumable")]
public class ConsumableData : ItemData
{
    [Header("Consumable Effects")]
    public ConsumableEffect[] effects =
        new ConsumableEffect[0];

    [Header("Usage")]
    public bool usableInHub = true;
    public bool usableInDungeon = true;

    [Header("Map Entry Reward")]
    [Tooltip("Required for the GrantMapEntries effect.")]
    public QuestDungeonProfile mapEntryProfile;

    public bool HasMapEntryEffect()
    {
        if (effects == null)
            return false;

        foreach (ConsumableEffect effect in effects)
        {
            if (effect != null &&
                effect.effectType ==
                ConsumableEffectType.GrantMapEntries)
                return true;
        }

        return false;
    }

    public bool HasValidEffects()
    {
        if (effects == null || effects.Length == 0)
            return false;

        foreach (ConsumableEffect effect in effects)
        {
            if (effect == null)
                return false;

            if (!System.Enum.IsDefined(
                typeof(ConsumableEffectType),
                effect.effectType))
                return false;

            if (effect.effectType ==
                ConsumableEffectType.GrantMapEntries)
            {
                if (effects.Length != 1)
                    return false;

                if (mapEntryProfile == null ||
                    !mapEntryProfile.IsValidId ||
                    !mapEntryProfile.UsesHubEntryTickets)
                    return false;

                double amount = effect.amount;

                if (double.IsNaN(amount) ||
                    double.IsInfinity(amount) ||
                    amount <= 0 ||
                    amount > int.MaxValue ||
                    amount != System.Math.Truncate(amount))
                    return false;

                continue;
            }

            if (effect.effectType ==
                ConsumableEffectType.ResetStatPoints)
                continue;

            if (effect.amount <= 0)
                return false;

            if (effect.IsTimedEffect() &&
                (effect.duration <= 0f ||
                 float.IsNaN(effect.duration) ||
                 float.IsInfinity(effect.duration)))
                return false;
        }

        return true;
    }

    public bool CanUse(bool isInDungeon)
    {
        if (!HasValidEffects())
            return false;

        return isInDungeon
            ? usableInDungeon
            : usableInHub;
    }
}