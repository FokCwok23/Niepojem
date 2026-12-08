using System;
using System.Collections.Generic;

[Serializable]
public class CharacterData
{
    public bool HasValidRuneSelection()
{
    return
        !string.IsNullOrWhiteSpace(firstRuneId) &&
        !string.IsNullOrWhiteSpace(secondRuneId) &&
        firstRuneId != secondRuneId;
}
    // Save information
    public int saveVersion = 1;
    public string characterId;
    public string characterName;

// Dungeon session
public bool isInDungeon = false;

// Permanent death
public bool isPermanentlyDead = false;

    // Persistent resources (old saves have no snapshot)
    public bool hasSavedResources;
    public int savedHealth;
    public int savedMana;

    // Character progression
    public int level = 1;
    public int experience = 0;
    public int gold = 0;
    public int availableStatPoints = 0;

    // Character customization
    public string raceId;
    public string firstRuneId;
public string secondRuneId;
    public string originId;

    // Allocated stat points
    public CharacterStats allocatedStats =
        new CharacterStats();

    // Inventory and equipment
    public List<string> inventory =
        new List<string>();

    public List<string> equipment =
        new List<string>();

    // Save dates
    public string creationDate;
    public string lastPlayedDate;

    public CharacterData()
    {
        characterId = Guid.NewGuid().ToString();

        creationDate = DateTime.UtcNow.ToString("O");
        lastPlayedDate = creationDate;
    }
}