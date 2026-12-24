using UnityEngine;
using UnityEngine.SceneManagement;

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

        // ==============================
        // MAP ENTRY REWARD
        // ==============================

        if (consumable.HasMapEntryEffect())
        {
            string sceneName =
                SceneManager.GetActiveScene().name;

            bool inHub = sceneName == "MapaHUB";
            bool inDungeon = sceneName == "DungeonMap";

            if (!inHub && !inDungeon)
                return false;

            if (isInDungeon != inDungeon)
                return false;

            if (!consumable.CanUse(inDungeon))
                return false;

            QuestDungeonProfile profile =
                consumable.mapEntryProfile;

            if (profile == null ||
                !profile.IsValidId ||
                !profile.UsesHubEntryTickets)
                return false;

            ConsumableEffect effect =
                consumable.effects[0];

            double rawAmount = effect.amount;

            if (double.IsNaN(rawAmount) ||
                double.IsInfinity(rawAmount) ||
                rawAmount <= 0 ||
                rawAmount > int.MaxValue ||
                rawAmount != System.Math.Truncate(rawAmount))
                return false;

            long amount = (long)rawAmount;

            bool granted =
                HUBSaveSystem.TryGrantMapEntries(
                    profile,
                    amount
                );

            if (!granted)
            {
                Debug.LogWarning(
                    "[Consumable] Failed to grant map entries."
                );

                return false;
            }

            Debug.Log(
                $"[Consumable] Player {playerStats.OwnerClientId} " +
                $"granted {amount} entries to {profile.DisplayName} " +
                $"from {sceneName}."
            );

            return true;
        }

        // ==============================
        // VALIDATE STANDARD EFFECTS
        // ==============================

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

        // ==============================
        // APPLY STANDARD EFFECTS
        // ==============================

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