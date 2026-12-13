using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class CharacterListItem : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text levelText;
    [SerializeField] private TMP_Text classText;
    [SerializeField] private Button button;

    [Header("Colors")]
    [SerializeField] private Color normalColor =
        new Color(0.15f, 0.17f, 0.21f);

    [SerializeField] private Color selectedColor =
        new Color(0.25f, 0.40f, 0.55f);

    private CharacterData character;

    public void Setup(
        CharacterData data,
        CharacterDatabase database,
        Action<CharacterData> onSelected)
    {
        character = data;

        nameText.text = character.characterName;
        levelText.text = "Level " + character.level;
        classText.text = database.GetClassName(character);

        button.onClick.RemoveAllListeners();

        button.onClick.AddListener(() =>
        {
            onSelected?.Invoke(character);
        });

        SetSelected(false);
    }

    public void SetSelected(bool selected)
    {
        ColorBlock colors = button.colors;

        colors.normalColor =
            selected ? selectedColor : normalColor;

        colors.selectedColor = colors.normalColor;

        button.colors = colors;
    }
}