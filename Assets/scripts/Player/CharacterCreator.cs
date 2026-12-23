using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Serialization;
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

    [Header("Destiny")]
    [SerializeField] private TMP_Dropdown destinyDropdown;
    [SerializeField] private TMP_Text destinyDescription;

    [Header("Descriptions")]
    [SerializeField] private TMP_Text classText;
    [SerializeField] private TMP_Text raceDescription;
    [SerializeField] private TMP_Text originDescription;
    [SerializeField] private TMP_Text firstRuneDescription;
    [SerializeField] private TMP_Text secondRuneDescription;

    [Header("Statistics")]
    [SerializeField] private TMP_Text strengthText;
    [SerializeField] private TMP_Text vitalityText;
    [SerializeField] private TMP_Text dexterityText;

    [FormerlySerializedAs("luckText")]
    [SerializeField] private TMP_Text precisionText;

    [SerializeField] private TMP_Text intelligenceText;
    [SerializeField] private TMP_Text faithText;

    [Header("Other UI")]
    [SerializeField] private TMP_Text errorText;
    [SerializeField] private Button createButton;

    private List<RaceData> races;
    private List<OriginData> origins;
    private List<RuneData> runes;
    private List<DestinyData> destinies;
    private const string DestinyPlaceholder = "Select Destiny";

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

        if (createButton != null)
            createButton.interactable = false;

        if (destinyDropdown == null || destinyDescription == null)
        {
            Debug.LogError("[CharacterCreator] Missing Destiny UI references!", this);
            return;
        }

        if (database == null)
        {
            Debug.LogError(
                "Missing CharacterDatabase!"
            );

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

        destinies = database.destinies?
            .Where(x => x != null &&
                database.GetDestiny(x.destinyId) == x)
            .ToList()
            ?? new List<DestinyData>();

        if (destinies.Count == 0)
        {
            Debug.LogError("[CharacterCreator] No valid Destinies in CharacterDatabase!", this);
            if (errorText != null)
                errorText.text = "No Destinies available.";
            return;
        }

        if (races.Count == 0 ||
            origins.Count == 0 ||
            runes.Count < 2)
        {
            Debug.LogError(
                "Not enough character options in database!"
            );

            return;
        }

        raceDropdown.ClearOptions();

        raceDropdown.AddOptions(
            races.Select(x => x.raceName).ToList()
        );

        originDropdown.ClearOptions();

        originDropdown.AddOptions(
            origins.Select(x => x.originName).ToList()
        );

        PopulateDestinyDropdown();

        destinyDropdown.onValueChanged.AddListener(
            _ => RefreshPreview()
        );

        // FIRST RUNE - NAME AND ICON

        PopulateRuneDropdown(
            firstRuneDropdown,
            runes
        );

        raceDropdown.SetValueWithoutNotify(0);
        originDropdown.SetValueWithoutNotify(0);
        firstRuneDropdown.SetValueWithoutNotify(0);

        firstRuneDropdown.RefreshShownValue();

        raceDropdown.onValueChanged.AddListener(
            _ => RefreshPreview()
        );

        originDropdown.onValueChanged.AddListener(
            _ => RefreshPreview()
        );

        firstRuneDropdown.onValueChanged.AddListener(
            _ => OnFirstRuneChanged()
        );

        secondRuneDropdown.onValueChanged.AddListener(
            _ => RefreshPreview()
        );

        nameInput.onValueChanged.AddListener(
            _ => RefreshPreview()
        );

        nameInput.characterLimit = 20;

        initialized = true;

        UpdateSecondRuneDropdown();
        RefreshPreview();
    }

    // DESTINY

    private void PopulateDestinyDropdown()
    {
        destinyDropdown.ClearOptions();

        List<TMP_Dropdown.OptionData> options =
            new List<TMP_Dropdown.OptionData>();

        options.Add(new TMP_Dropdown.OptionData(
            DestinyPlaceholder, null, Color.white));

        foreach (DestinyData destiny in destinies)
        {
            options.Add(new TMP_Dropdown.OptionData(
                destiny.destinyName,
                destiny.icon,
                destiny.destinyColor));
        }

        destinyDropdown.AddOptions(options);
        destinyDropdown.SetValueWithoutNotify(0);
        destinyDropdown.RefreshShownValue();
    }

    private DestinyData GetSelectedDestiny()
    {
        int index = destinyDropdown.value - 1;

        if (index < 0 || index >= destinies.Count)
            return null;

        return destinies[index];
    }

    // RUNE DROPDOWN ICONS

    private void PopulateRuneDropdown(
        TMP_Dropdown dropdown,
        List<RuneData> availableRunes)
    {
        dropdown.ClearOptions();

        List<TMP_Dropdown.OptionData> options =
            new List<TMP_Dropdown.OptionData>();

        foreach (RuneData rune in availableRunes)
        {
            options.Add(
                new TMP_Dropdown.OptionData(
    rune.runeName,
    rune.icon,
    Color.white
)
            );
        }

        dropdown.AddOptions(options);
        dropdown.RefreshShownValue();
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
                secondRuneDropdown.value
            ].runeId;
        }

        RuneData selectedFirstRune =
            runes[firstRuneDropdown.value];

        availableSecondRunes = runes
            .Where(rune =>
                rune.runeId != selectedFirstRune.runeId)
            .ToList();

        // SECOND RUNE - NAME AND ICON

        PopulateRuneDropdown(
            secondRuneDropdown,
            availableSecondRunes
        );

        int previousIndex =
            availableSecondRunes.FindIndex(
                x => x.runeId == previousRuneId
            );

        secondRuneDropdown.SetValueWithoutNotify(
            Mathf.Max(0, previousIndex)
        );

        secondRuneDropdown.RefreshShownValue();
    }

    // CHARACTER DATA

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
                secondRuneDropdown.value
            ].runeId;

        DestinyData destiny = GetSelectedDestiny();
        character.destinyId =
            destiny != null ? destiny.destinyId : "";

        return character;
    }

    // CHARACTER PREVIEW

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

        DestinyData destiny =
            database.GetDestiny(character.destinyId);

        destinyDescription.text = destiny != null
            ? destiny.description
            : "Choose your personal story path.";

        destinyDropdown.RefreshShownValue();

        classText.text =
            database.GetClassName(character);

        raceDescription.text = race.description;
        originDescription.text = origin.description;

        firstRuneDescription.text =
            firstRune.description;

        secondRuneDescription.text =
            secondRune.description;

        firstRuneDropdown.RefreshShownValue();
        secondRuneDropdown.RefreshShownValue();

        CharacterStats stats =
            database.baseStats +
            race.statBonuses +
            origin.statBonuses +
            firstRune.GetStatsForLevel(1) +
            secondRune.GetStatsForLevel(1);

        CharacterStats growthA =
            firstRune.statGrowthPerLevel;

        CharacterStats growthB =
            secondRune.statGrowthPerLevel;

        int intervalA =
            Mathf.Max(1, firstRune.levelInterval);

        int intervalB =
            Mathf.Max(1, secondRune.levelInterval);

        SetStatText(
            strengthText,
            "Strength",
            stats.strength,
            growthA.strength,
            growthB.strength,
            intervalA,
            intervalB
        );

        SetStatText(
            vitalityText,
            "Vitality",
            stats.vitality,
            growthA.vitality,
            growthB.vitality,
            intervalA,
            intervalB
        );

        SetStatText(
            dexterityText,
            "Dexterity",
            stats.dexterity,
            growthA.dexterity,
            growthB.dexterity,
            intervalA,
            intervalB
        );

        SetStatText(
            precisionText,
            "Precision",
            stats.precision,
            growthA.precision,
            growthB.precision,
            intervalA,
            intervalB
        );

        SetStatText(
            intelligenceText,
            "Intelligence",
            stats.intelligence,
            growthA.intelligence,
            growthB.intelligence,
            intervalA,
            intervalB
        );

        SetStatText(
            faithText,
            "Faith",
            stats.faith,
            growthA.faith,
            growthB.faith,
            intervalA,
            intervalB
        );

        bool validName =
            character.characterName.Length >= 3 &&
            character.characterName.Length <= 20;

        createButton.interactable =
            validName &&
            database.HasValidDestiny(character) &&
            database.ValidateCharacter(character);

        errorText.text = "";
    }

    // STAT FORMATTING

    private void SetStatText(
        TMP_Text target,
        string statName,
        int value,
        int growthA,
        int growthB,
        int intervalA,
        int intervalB)
    {
        if (target == null)
            return;

        string result = statName + ": " + value;

        if (intervalA == intervalB)
        {
            result += FormatGrowth(
                growthA + growthB,
                intervalA
            );
        }
        else
        {
            result += FormatGrowth(
                growthA,
                intervalA
            );

            result += FormatGrowth(
                growthB,
                intervalB
            );
        }

        target.text = result;
    }

    private string FormatGrowth(
        int growth,
        int interval)
    {
        if (growth == 0)
            return "";

        string color =
            growth > 0
            ? "#66CC88"
            : "#DD6666";

        string sign =
            growth > 0
            ? "+"
            : "";

        string intervalText =
            interval == 1
            ? "per level"
            : $"every {interval} levels";

        return
            $" <color={color}>" +
            $"({sign}{growth} {intervalText})" +
            "</color>";
    }

    // CREATE CHARACTER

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

        if (!database.HasValidDestiny(character))
        {
            errorText.text = "You must select a Destiny!";
            return;
        }

        if (!database.ValidateCharacter(character))
        {
            errorText.text =
                "Invalid character data!";

            return;
        }

        bool saved = CharacterSaveSystem.SaveCharacter(
            character,
            database
        );

        if (!saved)
        {
            errorText.text =
                "Failed to save character!";

            return;
        }

        Debug.Log(
            "Character created: " +
            character.characterName
        );

        BackToMenu();
    }

    // MENU

    public void OpenCreator()
    {
        Initialize();

        if (!initialized)
            return;

        menuController.OpenCharacterCreation();

        nameInput.SetTextWithoutNotify("");
        destinyDropdown.SetValueWithoutNotify(0);
        destinyDropdown.RefreshShownValue();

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
