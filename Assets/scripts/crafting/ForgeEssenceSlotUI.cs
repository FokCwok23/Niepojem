using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class ForgeEssenceSlotUI : MonoBehaviour
{
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text amountText;
    [SerializeField] private TMP_Text qualityText;
    [SerializeField] private TMP_Text tierText;
    [SerializeField] private Button button;

    private int inventoryIndex;

    private EssenceForgeUI owner;

    public void Initialize(
        EssenceForgeUI forgeUI,
        int index,
        EssenceData essence,
        InventorySlotNetworkData slot)
    {
        owner = forgeUI;
        inventoryIndex = index;

        if (icon != null)
        {
            icon.sprite = essence.icon;
            icon.enabled = essence.icon != null;
        }

        if (nameText != null)
            nameText.text = essence.itemName;

        if (amountText != null)
            amountText.text = slot.Amount.ToString();

        if (qualityText != null)
            qualityText.text = "+" + slot.Quality;

        if (tierText != null)
            tierText.text = "T" + essence.TierLevel;

        if (button != null)
        {
            button.onClick.RemoveListener(Select);
            button.onClick.AddListener(Select);
        }
    }

    private void Select()
    {
        if (owner != null)
            owner.SelectEssence(inventoryIndex);
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(Select);
    }
}