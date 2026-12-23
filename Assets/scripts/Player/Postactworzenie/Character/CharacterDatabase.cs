using UnityEngine;

[CreateAssetMenu(
    fileName = "CharacterDatabase",
    menuName = "Character/Database")]
public class CharacterDatabase : ScriptableObject
{
    [Header("Inventory")]
    [SerializeField] private ItemDatabase itemDatabase;

    public ItemDatabase ItemDatabase => itemDatabase;

    public bool HasValidItemDatabase()
    {
        return itemDatabase != null && itemDatabase.IsDatabaseValid();
    }

    [Header("Base Stats")]
    public CharacterStats baseStats =
        new CharacterStats(5, 5, 5, 5, 5, 5);

    [Header("Progression")]
    [Min(1)]
    public int maxLevel = 100;

    [Min(0)]
    public int statPointsPerLevel = 3;

    [Header("Races")]
    public RaceData[] races;

    [Header("Runes")]
    public RuneData[] runes;

    [Header("Rune Combinations")]
    public RuneCombinationData[] runeCombinations;

    [Header("Origins")]
    public OriginData[] origins;

    [Header("Destinies")]
    public DestinyData[] destinies;

    public DestinyData GetDestiny(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || destinies == null)
            return null;

        DestinyData result = null;

        foreach (DestinyData destiny in destinies)
        {
            if (destiny == null || destiny.destinyId != id)
                continue;

            // Ambiguous or invalid IDs are not allowed.
            if (!destiny.IsValid() || result != null)
                return null;

            result = destiny;
        }

        return result;
    }

    public bool HasValidDestiny(CharacterData character)
    {
        return character != null &&
            GetDestiny(character.destinyId) != null;
    }

    public RaceData GetRace(string id)
    {
        if (races == null)
            return null;

        foreach (RaceData race in races)
        {
            if (race != null && race.raceId == id)
                return race;
        }

        return null;
    }

    public RuneData GetRune(string id)
    {
        if (runes == null)
            return null;

        foreach (RuneData rune in runes)
        {
            if (rune != null && rune.runeId == id)
                return rune;
        }

        return null;
    }

    public OriginData GetOrigin(string id)
    {
        if (origins == null)
            return null;

        foreach (OriginData origin in origins)
        {
            if (origin != null && origin.originId == id)
                return origin;
        }

        return null;
    }

    public RuneCombinationData GetRuneCombination(
        string firstRuneId,
        string secondRuneId)
    {
        if (firstRuneId == secondRuneId)
            return null;

        if (runeCombinations == null)
            return null;

        foreach (RuneCombinationData combination
                 in runeCombinations)
        {
            if (combination != null &&
                combination.Matches(
                    firstRuneId,
                    secondRuneId))
            {
                return combination;
            }
        }

        return null;
    }

    public string GetClassName(CharacterData character)
    {
        RuneCombinationData combination =
            GetRuneCombination(
                character.firstRuneId,
                character.secondRuneId);

        return combination != null
            ? combination.className
            : "Unknown";
    }

    public bool ValidateCharacter(CharacterData character)
    {
        if (character == null)
            return false;

        if (!QuestProgressData.IsStructurallyValid(character.questProgress))
            return false;

        if (string.IsNullOrWhiteSpace(
            character.characterName))
            return false;

        if (character.level < 1 ||
            character.level > maxLevel)
            return false;

        if (!character.HasValidRuneSelection())
            return false;

        if (GetRace(character.raceId) == null)
            return false;

        if (GetRune(character.firstRuneId) == null)
            return false;

        if (GetRune(character.secondRuneId) == null)
            return false;

        if (GetOrigin(character.originId) == null)
            return false;

        // Legacy saves without Destiny remain playable.
        // Any assigned Destiny must exist in the database.
        if (!string.IsNullOrEmpty(character.destinyId) &&
            !HasValidDestiny(character))
            return false;

        if (GetRuneCombination(
            character.firstRuneId,
            character.secondRuneId) == null)
            return false;

        if (character.gold < 0 ||
            character.experience < 0 ||
            character.availableStatPoints < 0)
            return false;

        CharacterStats stats = character.allocatedStats;

        if (stats == null)
            return false;

        if (stats.strength < 0 ||
            stats.dexterity < 0 ||
            stats.intelligence < 0 ||
            stats.vitality < 0 ||
            stats.precision < 0 ||
            stats.faith < 0)
            return false;

        long usedPoints =
            (long)stats.strength +
            stats.dexterity +
            stats.intelligence +
            stats.vitality +
            stats.precision +
            stats.faith;

        long allowedPoints =
            (long)(character.level - 1) *
            statPointsPerLevel;

        if (usedPoints +
            character.availableStatPoints != allowedPoints)
            return false;

        return true;
    }

    public CharacterStats CalculateStats(
        CharacterData character)
    {
        if (!ValidateCharacter(character))
        {
            Debug.LogError("Invalid character data!");
            return null;
        }

        RaceData race = GetRace(character.raceId);

        RuneData firstRune =
            GetRune(character.firstRuneId);

        RuneData secondRune =
            GetRune(character.secondRuneId);

        OriginData origin =
            GetOrigin(character.originId);

        CharacterStats totalStats =
            baseStats +
            race.statBonuses +
            firstRune.GetStatsForLevel(character.level) +
            secondRune.GetStatsForLevel(character.level) +
            origin.statBonuses +
            character.allocatedStats;

        return totalStats;
    }
}
