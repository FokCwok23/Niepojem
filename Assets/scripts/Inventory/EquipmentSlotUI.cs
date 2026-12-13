using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class EquipmentSlotUI : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IPointerClickHandler,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler
{
    [Header("References")]
    [SerializeField] private Image icon;
    [SerializeField] private Image rarityBorder;
    [SerializeField] private Image highlight;
    [SerializeField] private TMP_Text upgradeText;
    [SerializeField] private TMP_Text slotLabel;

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

    [Header("Tooltip")]
    [SerializeField] private float tooltipDelay = 0.25f;

    [Header("Drag Settings")]
    [SerializeField, Range(0f, 1f)]
    private float draggingAlpha = 0.25f;

    private EquipmentUI equipmentUI;
    private EquipmentSlot slotType;

    private bool isPointerOver;
    private bool tooltipShown;
    private float hoverTimer;

    public EquipmentSlot SlotType => slotType;

    public InventorySlotNetworkData SlotData
    {
        get;
        private set;
    }

    public bool IsEmpty => SlotData.IsEmpty;

    public Sprite ItemSprite =>
        icon != null ? icon.sprite : null;

    public EquipmentUI EquipmentUI => equipmentUI;

    // ==============================
    // INITIALIZATION
    // ==============================

    private void Awake()
    {
        ConfigureRaycasts();
        Clear();
    }

    public void Initialize(
        EquipmentUI manager,
        EquipmentSlot type)
    {
        equipmentUI = manager;
        slotType = type;

        if (slotLabel != null)
            slotLabel.text = GetSlotName();

        Clear();
    }

    private void ConfigureRaycasts()
    {
        Image rootImage = GetComponent<Image>();

        if (rootImage != null)
            rootImage.raycastTarget = true;

        if (icon != null)
        {
            icon.gameObject.SetActive(true);
            icon.raycastTarget = false;
        }

        if (highlight != null)
        {
            highlight.gameObject.SetActive(true);
            highlight.raycastTarget = false;
        }

        if (rarityBorder != null &&
            rarityBorder != rootImage)
        {
            rarityBorder.raycastTarget = false;
        }

        if (upgradeText != null)
        {
            upgradeText.gameObject.SetActive(true);
            upgradeText.raycastTarget = false;
        }

        if (slotLabel != null)
            slotLabel.raycastTarget = false;
    }

    private bool CanInteract()
    {
        return equipmentUI != null &&
               equipmentUI.CanInteract &&
               !PauseMenu.IsPaused;
    }

    private bool IsDragging()
    {
        return InventoryDragManager.Instance != null &&
               InventoryDragManager.Instance.IsDragging;
    }

    private bool IsSplitWindowOpen()
    {
        return SplitStackUI.Instance != null &&
               SplitStackUI.Instance.IsOpen;
    }

    // ==============================
    // REFRESH SLOT
    // ==============================

    public void Refresh(
        InventorySlotNetworkData data,
        ItemDatabase database)
    {
        bool changed = !SlotData.Equals(data);

        if (changed)
        {
            HideTooltip();
            CancelOwnDrag();
        }

        SlotData = data;

        if (icon != null)
        {
            icon.sprite = null;
            icon.enabled = false;
        }

        if (upgradeText != null)
            upgradeText.text = "";

        if (rarityBorder != null)
            rarityBorder.color = emptyColor;

        if (highlight != null)
        {
            highlight.enabled =
                isPointerOver && CanInteract();
        }

        if (data.IsEmpty || database == null)
            return;

        ItemData item = database.GetItem(
            data.ItemId.ToString()
        );

        if (item == null)
            return;

        if (icon != null)
        {
            icon.sprite = item.icon;
            icon.enabled = item.icon != null;
        }

        if (upgradeText != null)
        {
            upgradeText.text =
                data.UpgradeLevel > 0
                    ? $"+{data.UpgradeLevel}"
                    : "";
        }

        if (rarityBorder != null)
        {
            rarityBorder.color = GetRarityColor(
                (ItemRarity)data.Rarity
            );
        }
    }

    public void Clear()
    {
        Refresh(default, null);
        SetDraggingVisual(false);
    }

    // ==============================
    // SLOT LABEL
    // ==============================

    private string GetSlotName()
    {
        switch (slotType)
        {
            case EquipmentSlot.Ring1:
                return "Ring 1";

            case EquipmentSlot.Ring2:
                return "Ring 2";

            default:
                return slotType.ToString();
        }
    }

    // ==============================
    // RARITY COLORS
    // ==============================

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

    // ==============================
    // POINTER EVENTS
    // ==============================

    public void OnPointerEnter(
        PointerEventData eventData)
    {
        if (!CanInteract())
            return;

        isPointerOver = true;
        hoverTimer = 0f;
        tooltipShown = false;

        if (highlight != null)
            highlight.enabled = true;
    }

    public void OnPointerExit(
        PointerEventData eventData)
    {
        ResetHover();
    }

    // ==============================
    // TOOLTIP
    // ==============================

    private void Update()
    {
        if (!CanInteract())
        {
            ResetHover();
            CancelOwnDrag();
            return;
        }

        if (!isPointerOver ||
            IsEmpty ||
            IsDragging() ||
            IsSplitWindowOpen())
        {
            HideTooltip();
            return;
        }

        ItemTooltipUI tooltip =
            ItemTooltipUI.Instance;

        if (tooltip == null)
            return;

        if (tooltipShown)
        {
            if (tooltip.IsVisible)
                return;

            tooltipShown = false;
            hoverTimer = 0f;
        }

        hoverTimer += Time.unscaledDeltaTime;

        if (hoverTimer < tooltipDelay)
            return;

        tooltip.Show(SlotData);

        tooltipShown = tooltip.IsVisible;
    }

    private void HideTooltip()
    {
        if (tooltipShown &&
            ItemTooltipUI.Instance != null)
        {
            ItemTooltipUI.Instance.Hide();
        }

        tooltipShown = false;
        hoverTimer = 0f;
    }

    private void ResetHover()
    {
        isPointerOver = false;

        HideTooltip();

        if (highlight != null)
            highlight.enabled = false;
    }

    // ==============================
    // DOUBLE CLICK - UNEQUIP
    // ==============================

    public void OnPointerClick(
        PointerEventData eventData)
    {
        if (!CanInteract() ||
            IsEmpty ||
            IsDragging() ||
            IsSplitWindowOpen() ||
            eventData.dragging)
            return;

        if (eventData.button !=
            PointerEventData.InputButton.Left)
            return;

        if (eventData.clickCount != 2)
            return;

        eventData.clickCount = 0;

        HideTooltip();

        equipmentUI.TryAutoUnequip(this);
    }

    // ==============================
    // BEGIN DRAG
    // ==============================

    public void OnBeginDrag(
        PointerEventData eventData)
    {
        if (!CanInteract() ||
            IsEmpty ||
            IsDragging() ||
            IsSplitWindowOpen())
            return;

        if (eventData.button !=
            PointerEventData.InputButton.Left)
            return;

        InventoryDragManager manager =
            InventoryDragManager.Instance;

        if (manager == null || ItemSprite == null)
            return;

        HideTooltip();

        manager.BeginDrag(
            this,
            ItemSprite,
            eventData.position
        );
    }

    // ==============================
    // DRAG
    // ==============================

    public void OnDrag(
        PointerEventData eventData)
    {
        InventoryDragManager manager =
            InventoryDragManager.Instance;

        if (manager == null ||
            manager.SourceEquipmentSlot != this)
            return;

        if (!CanInteract())
        {
            manager.CancelDrag();
            return;
        }

        manager.UpdateDragPosition(
            eventData.position
        );
    }

    // ==============================
    // END DRAG
    // ==============================

    public void OnEndDrag(
        PointerEventData eventData)
    {
        InventoryDragManager manager =
            InventoryDragManager.Instance;

        if (manager == null ||
            manager.SourceEquipmentSlot != this)
            return;

        if (!CanInteract())
        {
            manager.CancelDrag();
            return;
        }

        manager.EndDrag(eventData);

        SetDraggingVisual(false);
    }

    // ==============================
    // DRAG VISUAL
    // ==============================

    public void SetDraggingVisual(bool dragging)
    {
        float alpha = dragging
            ? draggingAlpha
            : 1f;

        if (icon != null)
        {
            Color color = icon.color;
            color.a = alpha;
            icon.color = color;
        }

        if (upgradeText != null)
        {
            Color color = upgradeText.color;
            color.a = alpha;
            upgradeText.color = color;
        }
    }

    private void CancelOwnDrag()
    {
        InventoryDragManager manager =
            InventoryDragManager.Instance;

        if (manager != null &&
            manager.SourceEquipmentSlot == this)
        {
            manager.CancelDrag();
        }
    }

    // ==============================
    // CLEANUP
    // ==============================

    private void OnDisable()
    {
        CancelOwnDrag();
        ResetHover();
        SetDraggingVisual(false);
    }
}