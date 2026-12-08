using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class CharacterCreator : MonoBehaviour
{
    [Header("Database")]
    [SerializeField] private CharacterDatabase database;

    [Header("Menu")]
[SerializeField] private MainMenuController menuController;

    [Header("Character Settings")]
    [SerializeField] private TMP_InputField nameInput;
    [SerializeField] private TMP_Dropdown raceDropdown;
    [SerializeField] private TMP_Dropdown originDropdown;
    [SerializeField] private TMP_Dropdown firstRuneDropdown;
    [SerializeField] private TMP_Dropdown secondRuneDropdown;

    [Header("Descriptions")]
    [SerializeField] private TMP_Text classText;
    [SerializeField] private TMP_Text raceDescription;
    [SerializeField] private TMP_Text originDescription;
    [SerializeField] private TMP_Text firstRuneDescription;
    [SerializeField] private TMP_Text secondRuneDescription;

    [Header("Statistics")]
    [SerializeField] private TMP_Text strengthText;
    [SerializeField] private TMP_Text dexterityText;
    [SerializeField] private TMP_Text intelligenceText;
    [SerializeField] private TMP_Text vitalityText;
    [SerializeField] private TMP_Text luckText;

    [Header("Other UI")]
    [SerializeField] private TMP_Text errorText;
    [SerializeField] private Button createButton;

    private List<RaceData> races;
    private List<OriginData> origins;
    private List<RuneData> runes;

    private List<RuneData> availableSecondRunes =
        new List<RuneData>();

    private bool initialized;

    private void Start()
    {
        Initialize();
    }

    private void Initialize()
    {
        if (initialized)
            return;

        if (database == null)
        {
            Debug.LogError("Missing CharacterDatabase!");
            return;
        }

        races = database.races?
            .Where(x => x != null).ToList()
            ?? new List<RaceData>();

        origins = database.origins?
            .Where(x => x != null).ToList()
            ?? new List<OriginData>();

        runes = database.runes?
            .Where(x => x != null &&
                !string.IsNullOrWhiteSpace(x.runeId))
            .GroupBy(x => x.runeId)
            .Select(x => x.First())
            .ToList()
            ?? new List<RuneData>();

        if (races.Count == 0 ||
            origins.Count == 0 ||
            runes.Count < 2)
        {
            Debug.LogError(
                "Not enough character options in database!");

            return;
        }

        raceDropdown.ClearOptions();
        raceDropdown.AddOptions(
            races.Select(x => x.raceName).ToList());

        originDropdown.ClearOptions();
        originDropdown.AddOptions(
            origins.Select(x => x.originName).ToList());

        firstRuneDropdown.ClearOptions();
        firstRuneDropdown.AddOptions(
            runes.Select(x => x.runeName).ToList());

        raceDropdown.SetValueWithoutNotify(0);
        originDropdown.SetValueWithoutNotify(0);
        firstRuneDropdown.SetValueWithoutNotify(0);

        raceDropdown.onValueChanged.AddListener(
            _ => RefreshPreview());

        originDropdown.onValueChanged.AddListener(
            _ => RefreshPreview());

        firstRuneDropdown.onValueChanged.AddListener(
            _ => OnFirstRuneChanged());

        secondRuneDropdown.onValueChanged.AddListener(
            _ => RefreshPreview());

        nameInput.onValueChanged.AddListener(
            _ => RefreshPreview());

        nameInput.characterLimit = 20;

        initialized = true;

        UpdateSecondRuneDropdown();
        RefreshPreview();
    }

    private void OnFirstRuneChanged()
    {
        UpdateSecondRuneDropdown();
        RefreshPreview();
    }

    private void UpdateSecondRuneDropdown()
    {
        string previousRuneId = null;

        if (availableSecondRunes.Count > 0 &&
            secondRuneDropdown.value <
            availableSecondRunes.Count)
        {
            previousRuneId = availableSecondRunes[
                secondRuneDropdown.value].runeId;
        }

        RuneData selectedFirstRune =
            runes[firstRuneDropdown.value];

        availableSecondRunes = runes
            .Where(rune =>
                rune.runeId != selectedFirstRune.runeId)
            .ToList();

        secondRuneDropdown.ClearOptions();

        secondRuneDropdown.AddOptions(
            availableSecondRunes
                .Select(x => x.runeName)
                .ToList());

        int previousIndex =
            availableSecondRunes.FindIndex(
                x => x.runeId == previousRuneId);

        secondRuneDropdown.SetValueWithoutNotify(
            Mathf.Max(0, previousIndex));

        secondRuneDropdown.RefreshShownValue();
    }

    private CharacterData BuildCharacterData()
    {
        CharacterData character = new CharacterData();

        character.characterName = nameInput.text.Trim();

        character.raceId =
            races[raceDropdown.value].raceId;

        character.originId =
            origins[originDropdown.value].originId;

        character.firstRuneId =
            runes[firstRuneDropdown.value].runeId;

        character.secondRuneId =
            availableSecondRunes[
                secondRuneDropdown.value].runeId;

        return character;
    }

    public void RefreshPreview()
    {
        if (!initialized)
            return;

        CharacterData character = BuildCharacterData();

        RaceData race =
            database.GetRace(character.raceId);

        OriginData origin =
            database.GetOrigin(character.originId);

        RuneData firstRune =
            database.GetRune(character.firstRuneId);

        RuneData secondRune =
            database.GetRune(character.secondRuneId);

        classText.text =
            database.GetClassName(character);

        raceDescription.text = race.description;
        originDescription.text = origin.description;

        firstRuneDescription.text =
            firstRune.description;

        secondRuneDescription.text =
            secondRune.description;

        // Preview of starting statistics
        CharacterStats stats =
            database.baseStats +
            race.statBonuses +
            origin.statBonuses +
            firstRune.GetStatsForLevel(1) +
            secondRune.GetStatsForLevel(1);

        // Automatic stat growth per level
        CharacterStats growth =
            firstRune.statGrowthPerLevel +
            secondRune.statGrowthPerLevel;

        strengthText.text = FormatStat(
            "Strength", stats.strength, growth.strength);

        dexterityText.text = FormatStat(
            "Dexterity", stats.dexterity, growth.dexterity);

        intelligenceText.text = FormatStat(
            "Intelligence", stats.intelligence,
            growth.intelligence);

        vitalityText.text = FormatStat(
            "Vitality", stats.vitality, growth.vitality);

        luckText.text = FormatStat(
            "Luck", stats.luck, growth.luck);

        bool validName =
            character.characterName.Length >= 3 &&
            character.characterName.Length <= 20;

        createButton.interactable =
            validName &&
            database.ValidateCharacter(character);

        errorText.text = "";
    }

    private string FormatStat(
        string statName, int value, int growth)
    {
        string result = statName + ": " + value;

        if (growth > 0)
        {
            result += " <color=#66CC88>(+" +
                growth + " per 5 level)</color>";
        }
        else if (growth < 0)
        {
            result += " <color=#DD6666>(" +
                growth + " per 5 level)</color>";
        }

        return result;
    }

    public void CreateCharacter()
    {
        if (!initialized)
            return;

        CharacterData character = BuildCharacterData();

        if (character.characterName.Length < 3 ||
            character.characterName.Length > 20)
        {
            errorText.text =
                "Name must contain 3-20 characters!";

            return;
        }

        if (!character.HasValidRuneSelection())
        {
            errorText.text =
                "You must select two different runes!";

            return;
        }

        if (!database.ValidateCharacter(character))
        {
            errorText.text = "Invalid character data!";
            return;
        }

        bool saved = CharacterSaveSystem.SaveCharacter(
            character, database);

        if (!saved)
        {
            errorText.text = "Failed to save character!";
            return;
        }

        Debug.Log(
            "Character created: " +
            character.characterName);

        BackToMenu();
    }

public void OpenCreator()
{
    Initialize();

    if (!initialized)
        return;

    menuController.OpenCharacterCreation();

    nameInput.SetTextWithoutNotify("");

    raceDropdown.SetValueWithoutNotify(0);
    originDropdown.SetValueWithoutNotify(0);
    firstRuneDropdown.SetValueWithoutNotify(0);

    availableSecondRunes.Clear();

    UpdateSecondRuneDropdown();
    RefreshPreview();
}

public void BackToMenu()
{
    menuController.OpenCharacterSelection();
}
}