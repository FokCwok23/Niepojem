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

        bool applied = false;

        foreach (ConsumableEffect effect in consumable.effects)
        {
            switch (effect.effectType)
            {
                case ConsumableEffectType.RestoreHealth:

                    if (playerStats.CurrentHealth.Value <
                        playerStats.MaxHealth.Value)
                    {
                        playerStats.Heal(effect.amount);
                        applied = true;
                    }

                    break;

                case ConsumableEffectType.RestoreMana:

                    if (playerStats.CurrentMana.Value <
                        playerStats.MaxMana.Value)
                    {
                        playerStats.RestoreMana(effect.amount);
                        applied = true;
                    }

                    break;

                case ConsumableEffectType.RestoreStamina:

                    if (playerStats.CurrentStamina.Value <
                        playerStats.MaxStamina.Value)
                    {
                        playerStats.RestoreStamina(effect.amount);
                        applied = true;
                    }

                    break;
            }
        }

        return applied;
    }
}