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