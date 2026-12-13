using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using TMPro;

public class InventorySlotUI : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler,
    IPointerClickHandler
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

    [Header("Drag Settings")]
    [SerializeField, Range(0f, 1f)]
    private float draggingAlpha = 0.25f;

    [Header("Tooltip Settings")]
    [SerializeField, Min(0f)]
    private float tooltipDelay = 0.25f;

    public int SlotIndex { get; private set; }

    public InventorySlotNetworkData SlotData
    {
        get;
        private set;
    }

    public bool IsEmpty => SlotData.IsEmpty;

    public Sprite ItemSprite =>
        icon != null ? icon.sprite : null;

    private bool referencesValid;

    private bool isPointerOver;
    private bool tooltipShown;
    private float hoverTimer;

    private static InventorySlotUI hoveredSlot;

    private InventoryUI inventoryUI;
    private EquipmentUI equipmentUI;
    private ItemDatabase itemDatabase;

    // ==============================
    // INTERACTION VALIDATION
    // ==============================

    private bool CanInteractWithSlot()
    {
        if (inventoryUI == null)
        {
            inventoryUI =
                GetComponentInParent<InventoryUI>();
        }

        return inventoryUI != null &&
               inventoryUI.CanInteract &&
               !PauseMenu.IsPaused;
    }

    private EquipmentUI GetEquipmentUI()
    {
        if (equipmentUI == null &&
            inventoryUI != null)
        {
            equipmentUI =
                inventoryUI.GetComponentInChildren<
                    EquipmentUI>(true);
        }

        return equipmentUI;
    }

    // ==============================
    // INITIALIZATION
    // ==============================

    private void Awake()
    {
        inventoryUI =
            GetComponentInParent<InventoryUI>();

        referencesValid =
            icon != null &&
            rarityBorder != null &&
            highlight != null &&
            amountText != null &&
            upgradeText != null;

        if (!referencesValid)
        {
            Debug.LogError(
                $"[InventorySlotUI] Missing references: {name}",
                this
            );

            return;
        }

        Clear();
    }

    public void Initialize(int index)
    {
        SlotIndex = index;

        Clear();
    }

    private void Update()
    {
        if (!CanInteractWithSlot())
        {
            if (isPointerOver || tooltipShown)
                ResetHover();

            CancelOwnDrag();

            return;
        }

        UpdateTooltip();
    }

    // ==============================
    // REFRESH
    // ==============================

    public void Refresh(
        InventorySlotNetworkData slot,
        ItemDatabase database)
    {
        if (!referencesValid)
            return;

        itemDatabase = database;

        bool slotChanged = !SlotData.Equals(slot);

        InventoryDragManager manager =
            InventoryDragManager.Instance;

        if (manager != null &&
            manager.SourceSlot == this &&
            slotChanged)
        {
            manager.CancelDrag();
        }

        ResetVisuals();

        SlotData = default;

        if (slot.IsEmpty || database == null)
        {
            HideTooltip();
            return;
        }

        ItemData data =
            database.GetItem(slot.ItemId.ToString());

        if (data == null)
        {
            HideTooltip();
            return;
        }

        SlotData = slot;

        icon.sprite = data.icon;
        icon.enabled = data.icon != null;

        amountText.text = slot.Amount > 1
            ? slot.Amount.ToString()
            : "";

        upgradeText.text = slot.UpgradeLevel > 0
            ? "+" + slot.UpgradeLevel
            : "";

        rarityBorder.color =
            GetRarityColor((ItemRarity)slot.Rarity);

        highlight.enabled =
            isPointerOver && CanInteractWithSlot();

        if (manager != null &&
            manager.SourceSlot == this)
        {
            SetDraggingVisual(true);
        }

        if (slotChanged &&
            hoveredSlot == this &&
            isPointerOver)
        {
            if (tooltipShown && CanShowTooltip())
            {
                ItemTooltipUI.Instance.Show(SlotData);

                tooltipShown =
                    ItemTooltipUI.Instance.IsVisible;
            }
            else
            {
                HideTooltip();
                hoverTimer = 0f;
            }
        }
    }

    public void Clear()
    {
        CancelOwnDrag();

        SlotData = default;

        HideTooltip();

        if (!referencesValid)
            return;

        ResetVisuals();
    }

    private void ResetVisuals()
    {
        icon.sprite = null;
        icon.enabled = false;

        amountText.text = "";
        upgradeText.text = "";

        rarityBorder.color = emptyColor;

        highlight.enabled = isPointerOver;

        SetDraggingVisual(false);
    }

    // ==============================
    // RARITY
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
        if (!CanInteractWithSlot())
            return;

        if (hoveredSlot != null &&
            hoveredSlot != this)
        {
            hoveredSlot.ResetHover();
        }

        hoveredSlot = this;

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

    private void ResetHover()
    {
        HideTooltip();

        isPointerOver = false;
        hoverTimer = 0f;

        if (highlight != null)
            highlight.enabled = false;

        if (hoveredSlot == this)
            hoveredSlot = null;
    }

    // ==============================
    // TOOLTIP
    // ==============================

    private bool CanShowTooltip()
    {
        if (!CanInteractWithSlot())
            return false;

        if (!referencesValid ||
            !isPointerOver ||
            hoveredSlot != this ||
            IsEmpty ||
            !isActiveAndEnabled)
            return false;

        if (Mouse.current == null)
            return false;

        if (InventoryDragManager.Instance != null &&
            InventoryDragManager.Instance.IsDragging)
            return false;

        if (SplitStackUI.Instance != null &&
            SplitStackUI.Instance.IsOpen)
            return false;

        if (ItemTooltipUI.Instance == null)
            return false;

        return true;
    }

    private void UpdateTooltip()
    {
        if (!CanShowTooltip())
        {
            HideTooltip();
            return;
        }

        if (tooltipShown)
        {
            if (ItemTooltipUI.Instance.IsVisible)
                return;

            tooltipShown = false;
            hoverTimer = 0f;
        }

        hoverTimer += Time.unscaledDeltaTime;

        if (hoverTimer < tooltipDelay)
            return;

        ItemTooltipUI.Instance.Show(SlotData);

        tooltipShown =
            ItemTooltipUI.Instance.IsVisible;

        hoverTimer = 0f;
    }

    private void HideTooltip()
    {
        if (tooltipShown &&
            hoveredSlot == this &&
            ItemTooltipUI.Instance != null)
        {
            ItemTooltipUI.Instance.Hide();
        }

        tooltipShown = false;
        hoverTimer = 0f;
    }

    // ==============================
    // DRAG & DROP
    // ==============================

    public void OnBeginDrag(
        PointerEventData eventData)
    {
        if (!CanInteractWithSlot())
            return;

        if (!referencesValid || IsEmpty)
            return;

        if (eventData.button !=
            PointerEventData.InputButton.Left)
            return;

        if (icon.sprite == null)
            return;

        if (!inventoryUI.IsValidStorageSlot(this))
            return;

        if (SplitStackUI.Instance != null &&
            SplitStackUI.Instance.IsOpen)
            return;

        Keyboard keyboard = Keyboard.current;

        bool shiftPressed = keyboard != null &&
            (keyboard.leftShiftKey.isPressed ||
             keyboard.rightShiftKey.isPressed);

        if (shiftPressed && SlotData.Amount <= 1)
            return;

        InventoryDragManager manager =
            InventoryDragManager.Instance;

        if (manager == null || manager.IsDragging)
            return;

        HideTooltip();

        bool started = manager.BeginDrag(
            this,
            icon.sprite,
            SlotData.Amount,
            eventData.position,
            shiftPressed
        );

        if (!started)
            return;

        eventData.eligibleForClick = false;
        eventData.clickCount = 0;
    }

    public void OnDrag(
        PointerEventData eventData)
    {
        InventoryDragManager manager =
            InventoryDragManager.Instance;

        if (manager == null ||
            manager.SourceSlot != this)
            return;

        if (!CanInteractWithSlot())
        {
            manager.CancelDrag();
            return;
        }

        manager.UpdateDragPosition(
            eventData.position
        );
    }

    public void OnEndDrag(
        PointerEventData eventData)
    {
        InventoryDragManager manager =
            InventoryDragManager.Instance;

        if (manager == null ||
            manager.SourceSlot != this)
            return;

        if (!CanInteractWithSlot())
        {
            manager.CancelDrag();
            return;
        }

        manager.EndDrag(eventData);

        hoverTimer = 0f;
    }

    // ==============================
    // CLICK HANDLING
    // ==============================

    public void OnPointerClick(
        PointerEventData eventData)
    {
        if (!CanInteractWithSlot())
            return;

        if (!referencesValid || IsEmpty)
            return;

        if (eventData.button !=
            PointerEventData.InputButton.Left)
            return;

        if (eventData.dragging)
            return;

        if (!inventoryUI.IsValidStorageSlot(this))
            return;

        if (InventoryDragManager.Instance != null &&
            InventoryDragManager.Instance.IsDragging)
            return;

        if (SplitStackUI.Instance != null &&
            SplitStackUI.Instance.IsOpen)
            return;

        Keyboard keyboard = Keyboard.current;

        bool shiftPressed = keyboard != null &&
            (keyboard.leftShiftKey.isPressed ||
             keyboard.rightShiftKey.isPressed);

        // SHIFT + CLICK - SPLIT STACK

        if (shiftPressed)
        {
            eventData.clickCount = 0;

            if (SlotData.Amount <= 1)
                return;

            if (SplitStackUI.Instance != null)
            {
                HideTooltip();

                SplitStackUI.Instance.Open(this);
            }

            return;
        }

        // DOUBLE CLICK

        if (eventData.clickCount != 2)
            return;

        eventData.clickCount = 0;

        TryUseItem();
    }

    // ==============================
    // ITEM USAGE
    // ==============================

    private void TryUseItem()
    {
        if (IsEmpty ||
            itemDatabase == null ||
            !CanInteractWithSlot())
            return;

        ItemData item = itemDatabase.GetItem(
            SlotData.ItemId.ToString()
        );

        if (item == null)
            return;

        // EQUIPMENT

        if (ItemInstance.IsEquipment(item))
        {
            TryEquipItem();
            return;
        }

        // CONSUMABLE

        if (item is ConsumableData)
        {
            TryUseConsumable();
        }
    }

    // ==============================
    // AUTO EQUIP
    // ==============================

    private void TryEquipItem()
    {
        if (IsEmpty ||
            SlotData.Amount != 1 ||
            !CanInteractWithSlot())
            return;

        EquipmentUI manager = GetEquipmentUI();

        if (manager == null ||
            !manager.CanInteract)
            return;

        HideTooltip();

        manager.TryAutoEquip(this);
    }

    // ==============================
    // CONSUMABLE USAGE
    // ==============================

    private void TryUseConsumable()
    {
        if (IsEmpty ||
            !CanInteractWithSlot())
            return;

        HideTooltip();

        inventoryUI.TryUseConsumable(this);
    }

    // ==============================
    // DRAG VISUAL
    // ==============================

    public void SetDraggingVisual(bool dragging)
    {
        if (!referencesValid)
            return;

        float alpha = dragging
            ? draggingAlpha
            : 1f;

        Color iconColor = icon.color;
        iconColor.a = alpha;
        icon.color = iconColor;

        Color amountColor = amountText.color;
        amountColor.a = alpha;
        amountText.color = amountColor;

        Color upgradeColor = upgradeText.color;
        upgradeColor.a = alpha;
        upgradeText.color = upgradeColor;
    }

    private void CancelOwnDrag()
    {
        InventoryDragManager manager =
            InventoryDragManager.Instance;

        if (manager != null &&
            manager.SourceSlot == this)
        {
            manager.CancelDrag();
        }
    }

    // ==============================
    // CLEANUP
    // ==============================

    private void OnDisable()
    {
        ResetHover();
        CancelOwnDrag();
        SetDraggingVisual(false);
    }
}