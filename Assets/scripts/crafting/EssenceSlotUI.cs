using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class EssenceSlotUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text tierText;
    [SerializeField] private GameObject selection;
    [SerializeField] private Button button;

    private EssenceData essence;
    private EssenceExtractorUI owner;

    public EssenceData Essence => essence;

    public void Initialize(
        EssenceData data,
        EssenceExtractorUI extractorUI)
    {
        essence = data;
        owner = extractorUI;

        if (icon != null)
        {
            icon.sprite = data.icon;
            icon.enabled = data.icon != null;
        }

        if (nameText != null)
            nameText.text = data.itemName;

        if (tierText != null)
            tierText.text = "T" + data.TierLevel;

        if (button != null)
        {
            button.onClick.RemoveListener(Select);
            button.onClick.AddListener(Select);
        }

        SetSelected(false);
    }

    private void Select()
    {
        if (owner != null && essence != null)
            owner.SelectEssence(essence);
    }

    public void SetSelected(bool selected)
    {
        if (selection != null)
            selection.SetActive(selected);
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(Select);
    }
}