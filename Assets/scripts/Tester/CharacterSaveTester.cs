using System.Collections.Generic;
using UnityEngine;

public class CharacterSaveTester : MonoBehaviour
{
    [Header("Database")]
    [SerializeField]
    private CharacterDatabase database;

    [Header("Test Character")]
    [SerializeField]
    private string characterName = "TestPlayer";

    [SerializeField]
    private RaceData race;

    [SerializeField]
    private RuneData firstRune;

    [SerializeField]
    private RuneData secondRune;

    [SerializeField]
    private OriginData origin;

    [ContextMenu("Create Test Character")]
    public void CreateTestCharacter()
    {
        if (database == null ||
            race == null ||
            firstRune == null ||
            secondRune == null ||
            origin == null)
        {
            Debug.LogError(
                "Assign all fields in Inspector!");

            return;
        }

        CharacterData character = new CharacterData();

        character.characterName = characterName;
        character.raceId = race.raceId;
        character.firstRuneId = firstRune.runeId;
        character.secondRuneId = secondRune.runeId;
        character.originId = origin.originId;

        if (CharacterSaveSystem.SaveCharacter(
            character, database))
        {
            Debug.Log(
                "Created character: " +
                character.characterId);

            Debug.Log(
                "Save directory: " +
                CharacterSaveSystem.SaveDirectory);
        }
    }

    [ContextMenu("Load All Characters")]
    public void LoadAllCharacters()
    {
        List<CharacterData> characters =
            CharacterSaveSystem.LoadAllCharacters(
                database);

        Debug.Log(
            "Saved characters: " + characters.Count);

        foreach (CharacterData character in characters)
        {
            CharacterStats stats =
                database.CalculateStats(character);

            Debug.Log(
                "Name: " + character.characterName +
                "\nClass: " +
                database.GetClassName(character) +
                "\nLevel: " + character.level +
                "\nSTR: " + stats.strength +
                "\nDEX: " + stats.dexterity +
                "\nINT: " + stats.intelligence +
                "\nVIT: " + stats.vitality +
                "\nPRC: " + stats.precision +
                "\nFTH: " + stats.faith);
        }
    }

    [ContextMenu("Show Save Directory")]
    public void ShowSaveDirectory()
    {
        Debug.Log(
            CharacterSaveSystem.SaveDirectory);
    }
}