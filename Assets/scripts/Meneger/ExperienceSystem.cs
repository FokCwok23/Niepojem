using System;

public static class ExperienceSystem
{
    public static int Required(int level, int maxLevel)
    {
        if (level >= maxLevel) return 0;
        return (int)Math.Min(int.MaxValue, Math.Round(500 * Math.Pow(Math.Max(1, level), 1.6)));
    }

    public static bool Add(CharacterData character, CharacterDatabase database, int amount)
    {
        if (database == null || character == null || amount <= 0 ||
            character.isPermanentlyDead || !database.ValidateCharacter(character) ||
            character.level >= database.maxLevel) return false;
        long xp = (long)character.experience + amount;
        while (character.level < database.maxLevel)
        {
            int required = Required(character.level, database.maxLevel);
            if (xp < required) break;
            xp -= required;
            character.level++;
            character.availableStatPoints += database.statPointsPerLevel;
        }
        character.experience = character.level >= database.maxLevel ? 0 : (int)xp;
        return true;
    }
}
