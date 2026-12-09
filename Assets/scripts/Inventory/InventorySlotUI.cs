using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class InventorySlotUI : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler
{
    [Header("References")]
    [SerializeField] private Image icon;
    [SerializeField] private Image rarityBorder;
    [SerializeField] private Image highlight;
    [SerializeField] private TMP_Text amountText;
    [SerializeField] private TMP_Text upgradeText;

    [Header("Rarity Colors")]
    [SerializeField] private Color emptyColor =
        new Color32(81, 89, 103, 255);

    [SerializeField] private Color commonColor =
        new Color32(165, 165, 165, 255);

    [SerializeField] private Color uncommonColor =
        new Color32(65, 200, 85, 255);

    [SerializeField] private Color rareColor =
        new Color32(67, 140, 245, 255);

    [SerializeField] private Color epicColor =
        new Color32(170, 75, 235, 255);

    [SerializeField] private Color legendaryColor =
        new Color32(244, 170, 53, 255);

    public int SlotIndex { get; private set; }

    public InventorySlotNetworkData SlotData
    {
        get;
        private set;
    }

    private void Awake()
    {
        Clear();
    }

    public void Initialize(int index)
    {
        SlotIndex = index;
        Clear();
    }

    public void Refresh(
        InventorySlotNetworkData slot,
        ItemDatabase database)
    {
        Clear();

        if (slot.IsEmpty || database == null)
            return;

        ItemData data =
            database.GetItem(slot.ItemId.ToString());

        if (data == null)
            return;

        SlotData = slot;

        // Item icon

        icon.sprite = data.icon;
        icon.enabled = data.icon != null;

        // Stack amount

        amountText.text = slot.Amount > 1
            ? slot.Amount.ToString()
            : "";

        // Upgrade level

        upgradeText.text = slot.UpgradeLevel > 0
            ? "+" + slot.UpgradeLevel
            : "";

        // Rarity

        rarityBorder.color =
            GetRarityColor((ItemRarity)slot.Rarity);
    }

    public void Clear()
    {
        SlotData = default;

        icon.sprite = null;
        icon.enabled = false;

        amountText.text = "";
        upgradeText.text = "";

        rarityBorder.color = emptyColor;

        highlight.enabled = false;
    }

    private Color GetRarityColor(ItemRarity rarity)
    {
        switch (rarity)
        {
            case ItemRarity.Common:
                return commonColor;

            case ItemRarity.Uncommon:
                return uncommonColor;

            case ItemRarity.Rare:
                return rareColor;

            case ItemRarity.Epic:
                return epicColor;

            case ItemRarity.Legendary:
                return legendaryColor;

            default:
                return emptyColor;
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        highlight.enabled = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        highlight.enabled = false;
    }

    private void OnDisable()
    {
        if (highlight != null)
            highlight.enabled = false;
    }
}