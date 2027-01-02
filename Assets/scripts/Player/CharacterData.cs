using System;
using System.Collections.Generic;

[Serializable]
public class CharacterData
{
    // Save information

    public int saveVersion = 1;

    public string characterId;
    public string characterName;

    // Dungeon session

    public bool isInDungeon = false;

    // Permanent death

    public bool isPermanentlyDead = false;

    // Persistent resources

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
    public string destinyId = "";

    // Personal Main Story, Destiny and Board quest progress.
    // HUB quests live exclusively in the host HUB save.
    public QuestProgressData questProgress = new QuestProgressData();

    // Personal skill ranks and equipped loadout. Aura active state is runtime only.
    public SkillProgressData skillProgress = new SkillProgressData();

    // Allocated stat points

    public CharacterStats allocatedStats =
        new CharacterStats();

    // Legacy inventory

    public List<string> inventory =
        new List<string>();

    // Inventory save data

    public InventorySaveData inventorySave =
        new InventorySaveData();

    // Legacy equipment

    public List<string> equipment =
        new List<string>();

    // Equipment save data

    public EquipmentSaveData equipmentSave =
        new EquipmentSaveData();

    // Save dates

    public string creationDate;
    public string lastPlayedDate;

    public CharacterData()
    {
        characterId =
            Guid.NewGuid().ToString();

        creationDate =
            DateTime.UtcNow.ToString("O");

        lastPlayedDate = creationDate;
    }

    public bool HasValidRuneSelection()
    {
        return
            !string.IsNullOrWhiteSpace(firstRuneId) &&
            !string.IsNullOrWhiteSpace(secondRuneId) &&
            firstRuneId != secondRuneId;
    }
}
