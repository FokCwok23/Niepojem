using UnityEngine;

public static class ConsumableEffectExecutor
{
    public static bool TryApply(
        ConsumableData consumable,
        PlayerStats playerStats,
        bool isInDungeon)
    {
        if (consumable == null || playerStats == null)
            return false;

        if (!playerStats.IsServer ||
            !playerStats.IsSpawned ||
            !playerStats.IsInitialized.Value ||
            !playerStats.IsAlive)
            return false;

        if (!consumable.CanUse(isInDungeon))
            return false;

        // Validate all effects before applying any.

        foreach (ConsumableEffect effect in consumable.effects)
        {
            switch (effect.effectType)
            {
                case ConsumableEffectType.RestoreHealth:
                case ConsumableEffectType.RestoreMana:
                case ConsumableEffectType.RestoreStamina:
                    break;

                default:
                    return false;
            }
        }

        // Apply effects even if resources are full.

        foreach (ConsumableEffect effect in consumable.effects)
        {
            switch (effect.effectType)
            {
                case ConsumableEffectType.RestoreHealth:

                    playerStats.Heal(effect.amount);

                    break;

                case ConsumableEffectType.RestoreMana:

                    playerStats.RestoreMana(effect.amount);

                    break;

                case ConsumableEffectType.RestoreStamina:

                    playerStats.RestoreStamina(effect.amount);

                    break;
            }
        }

        return true;
    }
}