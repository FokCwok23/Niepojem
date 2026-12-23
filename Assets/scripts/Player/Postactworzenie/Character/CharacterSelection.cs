using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using TMPro;

public class CharacterSelection : MonoBehaviour
{
    [Header("Database")]
    [SerializeField] private CharacterDatabase database;

    [Header("Menu")]
    [SerializeField] private MainMenuController menuController;
    [SerializeField] private SingleplayerManager singleplayerManager;

    [Header("Character List")]
    [SerializeField] private Transform listContent;
    [SerializeField] private CharacterListItem characterListItemPrefab;

    [Header("Character Details")]
    [SerializeField] private GameObject characterDetails;

    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text levelText;
    [SerializeField] private TMP_Text raceText;
    [SerializeField] private TMP_Text originText;
    [SerializeField] private TMP_Text destinyText;
    [SerializeField] private TMP_Text classText;
    [SerializeField] private TMP_Text firstRuneText;
    [SerializeField] private TMP_Text secondRuneText;

    [Header("Statistics")]
    [SerializeField] private TMP_Text strengthText;
    [SerializeField] private TMP_Text dexterityText;
    [SerializeField] private TMP_Text intelligenceText;
    [SerializeField] private TMP_Text vitalityText;
    [FormerlySerializedAs("luckText")]
    [SerializeField] private TMP_Text precisionText;
    [SerializeField] private TMP_Text faithText;

    [Header("Buttons")]
    [SerializeField] private Button playCharacterButton;
    [SerializeField] private Button deleteCharacterButton;

    [Header("Delete Confirmation")]
    [SerializeField] private GameObject deleteConfirmationPanel;
    [SerializeField] private TMP_Text confirmationText;

    private CharacterData selectedCharacter;
    private CharacterData characterToDelete;

    private List<CharacterData> characters =
        new List<CharacterData>();

    private List<CharacterListItem> listItems =
        new List<CharacterListItem>();

    private void OnEnable()
    {
        FindTextReferences();
        RefreshCharacterList();
    }

    // AUTOMATIC UI REFERENCES

    private void FindTextReferences()
    {
        if (characterDetails == null)
        {
            Debug.LogError(
                "[CharacterSelection] Missing CharacterDetails!",
                this
            );

            return;
        }

        nameText = FindText(nameText, "NameText");
        levelText = FindText(levelText, "LevelText");
        raceText = FindText(raceText, "RaceText");
        originText = FindText(originText, "OriginText");

        if (destinyText == null)
        {
            foreach (TMP_Text text in
                characterDetails.GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.gameObject.name == "DestinyText")
                {
                    destinyText = text;
                    break;
                }
            }
        }
        classText = FindText(classText, "ClassText");

        firstRuneText = FindText(
            firstRuneText, "FirstRuneText");

        secondRuneText = FindText(
            secondRuneText, "SecondRuneText");

        strengthText = FindText(
            strengthText, "StrengthText");

        dexterityText = FindText(
            dexterityText, "DexterityText");

        intelligenceText = FindText(
            intelligenceText, "IntelligenceText");

        vitalityText = FindText(
            vitalityText, "VitalityText");

        precisionText = FindText(
            precisionText, "PrecisionText");

        faithText = FindText(
            faithText, "FaithText");
    }

    private TMP_Text FindText(
        TMP_Text currentText,
        string objectName)
    {
        if (currentText != null &&
            currentText.transform.IsChildOf(
                characterDetails.transform) &&
            currentText.gameObject.name == objectName)
        {
            return currentText;
        }

        TMP_Text[] texts =
            characterDetails.GetComponentsInChildren<TMP_Text>(
                true);

        foreach (TMP_Text text in texts)
        {
            if (text.gameObject.name == objectName)
            {
                return text;
            }
        }

        Debug.LogError(
            "[CharacterSelection] Cannot find: " +
            objectName,
            characterDetails
        );

        return null;
    }

    // CHARACTER LIST

    public void RefreshCharacterList()
    {
        ClearSelection();
        CancelDelete();

        if (database == null ||
            listContent == null ||
            characterListItemPrefab == null)
        {
            Debug.LogError(
                "[CharacterSelection] Missing required references!",
                this
            );

            return;
        }

        // Remove old list items

        foreach (CharacterListItem item in listItems)
        {
            if (item != null)
            {
                item.gameObject.SetActive(false);
                Destroy(item.gameObject);
            }
        }

        listItems.Clear();

        // Load saved characters

        characters =
            CharacterSaveSystem.LoadAllCharacters(database);

        if (characters == null)
        {
            characters = new List<CharacterData>();
        }

        characters.RemoveAll(character =>
            character == null ||
            !database.ValidateCharacter(character));

        Debug.Log(
            "[CharacterSelection] Loaded characters: " +
            characters.Count
        );

        // Generate character buttons

        foreach (CharacterData character in characters)
        {
            CharacterListItem item = Instantiate(
                characterListItemPrefab,
                listContent
            );

            item.Setup(
                character,
                database,
                SelectCharacter
            );

            item.gameObject.SetActive(true);

            listItems.Add(item);
        }

        // Refresh list layout

        Canvas.ForceUpdateCanvases();

        if (listContent is RectTransform rectTransform)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(
                rectTransform);
        }

        // Automatically select first character

        if (characters.Count > 0)
        {
            SelectCharacter(characters[0]);
        }
    }

    // CHARACTER SELECTION

    public void SelectCharacter(CharacterData character)
    {
        if (character == null || database == null)
            return;

        if (characterToDelete != null)
            return;

        if (!database.ValidateCharacter(character))
        {
            Debug.LogError(
                "[CharacterSelection] Invalid character data!");

            return;
        }

        selectedCharacter = character;

        GameSession.SelectCharacter(character);

        if (characterDetails != null)
            characterDetails.SetActive(true);

        if (playCharacterButton != null)
            playCharacterButton.interactable = true;

        if (deleteCharacterButton != null)
            deleteCharacterButton.interactable = true;

        // Highlight selected character

        for (int i = 0; i < listItems.Count; i++)
        {
            bool isSelected =
                characters[i].characterId ==
                selectedCharacter.characterId;

            if (listItems[i] != null)
            {
                listItems[i].SetSelected(isSelected);
            }
        }

        Debug.Log(
            "[CharacterSelection] Selected: " +
            selectedCharacter.characterName
        );

        RefreshCharacterDetails();
    }

    // CHARACTER DETAILS

    private void RefreshCharacterDetails()
    {
        if (selectedCharacter == null || database == null)
            return;

        FindTextReferences();

        RaceData race =
            database.GetRace(selectedCharacter.raceId);

        OriginData origin =
            database.GetOrigin(selectedCharacter.originId);

        DestinyData destiny =
            database.GetDestiny(selectedCharacter.destinyId);

        RuneData firstRune =
            database.GetRune(selectedCharacter.firstRuneId);

        RuneData secondRune =
            database.GetRune(selectedCharacter.secondRuneId);

        CharacterStats stats =
            database.CalculateStats(selectedCharacter);

        if (race == null ||
            origin == null ||
            firstRune == null ||
            secondRune == null ||
            stats == null)
        {
            Debug.LogError(
                "[CharacterSelection] Failed to load character details!"
            );

            ClearSelection();
            return;
        }

        // Basic information

        SetText(
            nameText,
            selectedCharacter.characterName,
            "NameText"
        );

        SetText(
            levelText,
            "Level: " + selectedCharacter.level,
            "LevelText"
        );

        SetText(
            raceText,
            "Race: " + race.raceName,
            "RaceText"
        );

        SetText(
            originText,
            "Origin: " + origin.originName,
            "OriginText"
        );

        SetText(
            classText,
            "Class: " +
            database.GetClassName(selectedCharacter),
            "ClassText"
        );

        SetText(
            firstRuneText,
            "First Rune: " + firstRune.runeName,
            "FirstRuneText"
        );

        SetText(
            secondRuneText,
            "Second Rune: " + secondRune.runeName,
            "SecondRuneText"
        );

        if (destinyText != null)
        {
            destinyText.text = "Destiny: " +
                (destiny != null ? destiny.destinyName : "Not chosen");
        }

        // Statistics

        SetText(
            strengthText,
            "Strength: " + stats.strength,
            "StrengthText"
        );

        SetText(
            dexterityText,
            "Dexterity: " + stats.dexterity,
            "DexterityText"
        );

        SetText(
            intelligenceText,
            "Intelligence: " + stats.intelligence,
            "IntelligenceText"
        );

        SetText(
            vitalityText,
            "Vitality: " + stats.vitality,
            "VitalityText"
        );

        SetText(
            precisionText,
            "Precision: " + stats.precision,
            "PrecisionText"
        );

        SetText(
            faithText,
            "Faith: " + stats.faith,
            "FaithText"
        );

        Debug.Log(
            "[CharacterSelection] " +
            selectedCharacter.characterName +
            " | STR: " + stats.strength +
            " | DEX: " + stats.dexterity +
            " | INT: " + stats.intelligence +
            " | VIT: " + stats.vitality +
            " | PRC: " + stats.precision +
            " | FTH: " + stats.faith
        );

        Canvas.ForceUpdateCanvases();
    }

    // SAFE TEXT UPDATE

    private void SetText(
        TMP_Text target,
        string value,
        string fieldName)
    {
        if (target == null)
        {
            Debug.LogError(
                "[CharacterSelection] Missing text: " +
                fieldName
            );

            return;
        }

        target.text = value;
    }

    // CLEAR SELECTION

    private void ClearSelection()
    {
        selectedCharacter = null;

        GameSession.ClearCharacter();

        if (characterDetails != null)
            characterDetails.SetActive(false);

        if (playCharacterButton != null)
            playCharacterButton.interactable = false;

        if (deleteCharacterButton != null)
            deleteCharacterButton.interactable = false;

        foreach (CharacterListItem item in listItems)
        {
            if (item != null)
                item.SetSelected(false);
        }
    }

    // PLAY CHARACTER

public void PlayCharacter()
{
    if (selectedCharacter == null ||
        characterToDelete != null ||
        database == null)
    {
        return;
    }

    if (!database.ValidateCharacter(selectedCharacter))
        return;

    GameSession.SelectCharacter(selectedCharacter);

    switch (GameSession.SelectedMode)
    {
       case GameMode.Singleplayer:

    if (singleplayerManager == null)
    {
        Debug.LogError("Missing SingleplayerManager!");
        return;
    }

    singleplayerManager.StartSingleplayer(database);

    break;

        case GameMode.Multiplayer:

            if (menuController == null)
            {
                Debug.LogError("Missing MainMenuController!");
                return;
            }

            menuController.OpenMultiplayer();

            break;

        default:

            Debug.LogWarning("No game mode selected!");

            break;
    }
}

    // DELETE CHARACTER

    public void OpenDeleteConfirmation()
    {
        if (selectedCharacter == null)
            return;

        if (deleteConfirmationPanel == null ||
            confirmationText == null)
        {
            Debug.LogError(
                "Missing delete confirmation UI!");

            return;
        }

        characterToDelete = selectedCharacter;

        confirmationText.text =
            "Are you sure you want to delete " +
            characterToDelete.characterName +
            "?\n\nThis action cannot be undone.";

        deleteConfirmationPanel.SetActive(true);
    }

    public void CancelDelete()
    {
        characterToDelete = null;

        if (deleteConfirmationPanel != null)
            deleteConfirmationPanel.SetActive(false);
    }

    public void ConfirmDelete()
    {
        if (characterToDelete == null)
            return;

        bool deleted =
            CharacterSaveSystem.DeleteCharacter(
                characterToDelete.characterId
            );

        if (!deleted)
        {
            if (confirmationText != null)
            {
                confirmationText.text =
                    "Failed to delete character!";
            }

            return;
        }

        CancelDelete();
        RefreshCharacterList();
    }
}
