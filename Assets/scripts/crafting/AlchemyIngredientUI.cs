using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class AlchemyIngredientUI : MonoBehaviour
{
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text amountText;

    [SerializeField] private Color availableColor =
        new Color(0.45f, 0.85f, 0.45f);

    [SerializeField] private Color missingColor =
        new Color(0.95f, 0.35f, 0.35f);

    public void Refresh(
        ItemData material,
        int available,
        int required)
    {
        if (material == null)
            return;

        if (icon != null)
        {
            icon.sprite = material.icon;
            icon.enabled = icon.sprite != null;
        }

        if (nameText != null)
            nameText.text = material.itemName;

        if (amountText != null)
        {
            amountText.text =
                available + " / " + required;

            amountText.color =
                available >= required
                ? availableColor
                : missingColor;
        }
    }
}