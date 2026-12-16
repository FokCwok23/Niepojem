using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class AlchemySlotUI : MonoBehaviour
{
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text amountText;
    [SerializeField] private GameObject selection;
    [SerializeField] private Button button;

    private AlchemyRecipeData recipe;
    private AlchemyUI owner;

    public AlchemyRecipeData Recipe => recipe;

    public void Initialize(
        AlchemyRecipeData recipeData,
        AlchemyUI alchemyUI)
    {
        recipe = recipeData;
        owner = alchemyUI;

        if (recipe == null ||
            recipe.resultItem == null)
            return;

        if (icon != null)
        {
            icon.sprite = recipe.resultItem.icon;
            icon.enabled = icon.sprite != null;
        }

        if (nameText != null)
            nameText.text = recipe.resultItem.itemName;

        if (amountText != null)
            amountText.text = "x" + recipe.resultAmount;

        if (button == null)
            button = GetComponent<Button>();

        if (button != null)
        {
            button.onClick.RemoveListener(OnClicked);
            button.onClick.AddListener(OnClicked);
        }

        SetSelected(false);
    }

    private void OnClicked()
    {
        if (owner != null && recipe != null)
            owner.SelectRecipe(recipe);
    }

    public void SetSelected(bool selected)
    {
        if (selection != null)
            selection.SetActive(selected);
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(OnClicked);
    }
}