using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

public class ItemTooltipUI : MonoBehaviour
{
    public static ItemTooltipUI Instance { get; private set; }

    [Header("References")]
    [SerializeField] private GameObject panel;
    [SerializeField] private ItemDatabase database;

    [Header("Text References")]
    [SerializeField] private TMP_Text itemName;
    [SerializeField] private TMP_Text rarityText;
    [SerializeField] private TMP_Text itemTypeText;
    [SerializeField] private TMP_Text statsText;
    [SerializeField] private TMP_Text stackText;
    [SerializeField] private TMP_Text descriptionText;

    [Header("Separators")]
    [SerializeField] private GameObject topSeparator;
    [SerializeField] private GameObject bottomSeparator;

    [Header("Border")]
    [SerializeField] private Outline border;

    [Header("Rarity Colors")]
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

    [Header("Cursor Settings")]
    [SerializeField] private Vector2 cursorOffset =
        new Vector2(18f, -18f);

    [SerializeField, Min(0f)]
    private float screenPadding = 10f;

    private Canvas rootCanvas;
    private RectTransform canvasRect;
    private RectTransform tooltipRect;

    private bool referencesValid;

    public bool IsVisible =>
        panel != null && panel.activeSelf;

    // ==============================
    // INITIALIZATION
    // ==============================

    private void Awake()
    {
        Instance = this;

        rootCanvas = GetComponentInParent<Canvas>();

        if (rootCanvas != null)
        {
            rootCanvas = rootCanvas.rootCanvas;
            canvasRect = rootCanvas.transform as RectTransform;
        }

        if (panel != null)
        {
            tooltipRect = panel.GetComponent<RectTransform>();

            if (tooltipRect != null)
            {
                tooltipRect.anchorMin = new Vector2(0, 1);
                tooltipRect.anchorMax = new Vector2(0, 1);
                tooltipRect.pivot = new Vector2(0, 1);
            }
        }

        referencesValid =
            panel != null &&
            database != null &&
            itemName != null &&
            rarityText != null &&
            itemTypeText != null &&
            statsText != null &&
            stackText != null &&
            descriptionText != null &&
            rootCanvas != null &&
            canvasRect != null &&
            tooltipRect != null;

        if (!referencesValid)
        {
            Debug.LogError(
                "[ItemTooltip] Missing references!",
                this
            );
        }

        Hide();
    }

    // ==============================
    // UPDATE
    // ==============================

    private void LateUpdate()
    {
        if (!IsVisible)
            return;

        if (ShouldHideTooltip())
        {
            Hide();
            return;
        }

        UpdateTooltipPosition();
    }

    private bool ShouldHideTooltip()
    {
        if (PauseMenu.IsPaused)
            return true;

        if (Mouse.current == null)
            return true;

        if (InventoryDragManager.Instance != null &&
            InventoryDragManager.Instance.IsDragging)
            return true;

        if (SplitStackUI.Instance != null &&
            SplitStackUI.Instance.IsOpen)
            return true;

        return false;
    }

    // ==============================
    // SHOW TOOLTIP
    // ==============================

    public void Show(InventorySlotNetworkData slot)
    {
        if (!referencesValid ||
            slot.IsEmpty ||
            ShouldHideTooltip())
        {
            Hide();
            return;
        }

        ItemData data = database.GetItem(
            slot.ItemId.ToString()
        );

        if (data == null)
        {
            Hide();
            return;
        }

        ItemInstance instance = new ItemInstance
        {
            instanceId = slot.InstanceId.ToString(),
            itemId = slot.ItemId.ToString(),
            rarity = (ItemRarity)slot.Rarity,
            upgradeLevel = slot.UpgradeLevel
        };

        // Item name

        itemName.text = data.itemName;

        if (instance.upgradeLevel > 0)
        {
            itemName.text +=
                $" +{instance.upgradeLevel}";
        }

        // Rarity

        Color rarityColor =
            GetRarityColor(instance.rarity);

        itemName.color = rarityColor;

        rarityText.text =
            instance.rarity.ToString();

        rarityText.color = rarityColor;

        if (border != null)
            border.effectColor = rarityColor;

        // Item type

        itemTypeText.text = GetItemType(data);

        // Statistics

        string statistics =
            GetItemStatistics(data, instance);

        bool hasStats =
            !string.IsNullOrWhiteSpace(statistics);

        statsText.text = statistics;
        statsText.gameObject.SetActive(hasStats);

        // Stack information

        ItemStack stack = new ItemStack(
            instance,
            slot.Amount
        );

        int maxStack = stack.GetMaxStack(database);

        bool showStack = maxStack > 1;

        stackText.gameObject.SetActive(showStack);

        stackText.text =
            $"Stack: {slot.Amount} / {maxStack}";

        // Description and usage information

        string description =
            GetItemDescription(data);

        bool hasDescription =
            !string.IsNullOrWhiteSpace(description);

        descriptionText.text = description;

        descriptionText.gameObject.SetActive(
            hasDescription
        );

        // Separators

        if (topSeparator != null)
        {
            topSeparator.SetActive(
                hasStats || showStack
            );
        }

        if (bottomSeparator != null)
        {
            bottomSeparator.SetActive(
                hasDescription &&
                (hasStats || showStack)
            );
        }

        // Display panel

        panel.SetActive(true);
        panel.transform.SetAsLastSibling();

        LayoutRebuilder.ForceRebuildLayoutImmediate(
            tooltipRect
        );

        UpdateTooltipPosition();
    }

    // ==============================
    // ITEM DESCRIPTION
    // ==============================

    private string GetItemDescription(ItemData data)
    {
        StringBuilder builder = new StringBuilder();

        if (!string.IsNullOrWhiteSpace(data.description))
        {
            builder.Append(data.description.Trim());
        }

        if (data is ConsumableData consumable &&
            data.itemType == ItemType.Consumable &&
            HasSupportedConsumableEffects(consumable))
        {
            if (builder.Length > 0)
                builder.Append("\n\n");

            builder.Append(
                "<color=#F4AA35>Double-click to use</color>"
            );
        }

        return builder.ToString();
    }

    private bool HasSupportedConsumableEffects(
        ConsumableData consumable)
    {
        if (!consumable.HasValidEffects())
            return false;

        foreach (ConsumableEffect effect in consumable.effects)
        {
            switch (effect.effectType)
            {
                case ConsumableEffectType.RestoreHealth:
                case ConsumableEffectType.RestoreMana:
                case ConsumableEffectType.RestoreStamina:
                    break;

                default:
                    return false;
            }
        }

        return true;
    }

    // ==============================
    // CURSOR TRACKING
    // ==============================

    private void UpdateTooltipPosition()
    {
        if (Mouse.current == null ||
            rootCanvas == null ||
            canvasRect == null ||
            tooltipRect == null)
            return;

        Vector2 mousePosition =
            Mouse.current.position.ReadValue();

        Camera eventCamera =
            rootCanvas.renderMode ==
            RenderMode.ScreenSpaceOverlay
                ? null
                : rootCanvas.worldCamera;

        if (!RectTransformUtility
            .ScreenPointToLocalPointInRectangle(
                canvasRect,
                mousePosition,
                eventCamera,
                out Vector2 localPosition))
            return;

        Rect bounds = canvasRect.rect;

        float width = tooltipRect.rect.width;
        float height = tooltipRect.rect.height;

        float x = localPosition.x + cursorOffset.x;
        float y = localPosition.y + cursorOffset.y;

        // Right screen edge

        if (x + width > bounds.xMax - screenPadding)
        {
            x = localPosition.x -
                width -
                Mathf.Abs(cursorOffset.x);
        }

        // Bottom screen edge

        if (y - height < bounds.yMin + screenPadding)
        {
            y = localPosition.y +
                height +
                Mathf.Abs(cursorOffset.y);
        }

        // Screen boundaries

        float minX =
            bounds.xMin + screenPadding;

        float maxX =
            bounds.xMax - width - screenPadding;

        float minY =
            bounds.yMin + height + screenPadding;

        float maxY =
            bounds.yMax - screenPadding;

        if (maxX < minX)
        {
            x = minX;
        }
        else
        {
            x = Mathf.Clamp(x, minX, maxX);
        }

        if (minY > maxY)
        {
            y = maxY;
        }
        else
        {
            y = Mathf.Clamp(y, minY, maxY);
        }

        tooltipRect.position =
            canvasRect.TransformPoint(
                new Vector3(x, y, 0f)
            );
    }

    // ==============================
    // ITEM TYPE
    // ==============================

    private string GetItemType(ItemData data)
    {
        if (data is WeaponData weapon)
        {
            return $"Weapon - {weapon.weaponType}";
        }

        if (data is ArmorData armor)
        {
            return $"Armor - {armor.armorType}";
        }

        if (data is AccessoryData accessory)
        {
            return $"Accessory - {accessory.accessoryType}";
        }

        return data.itemType.ToString();
    }

    // ==============================
    // ITEM STATISTICS
    // ==============================

    private string GetItemStatistics(
        ItemData data,
        ItemInstance instance)
    {
        StringBuilder builder = new StringBuilder();

        if (data is EquipmentData equipment)
        {
            AppendEquipmentStats(
                builder,
                equipment,
                instance
            );
        }

        if (data is ConsumableData consumable)
        {
            AppendConsumableEffects(
                builder,
                consumable
            );
        }

        return builder.ToString().TrimEnd();
    }

    // ==============================
    // EQUIPMENT STATISTICS
    // ==============================

    private void AppendEquipmentStats(
        StringBuilder builder,
        EquipmentData equipment,
        ItemInstance instance)
    {
        CharacterStats stats =
            equipment.GetStatBonuses(instance);

        AppendStat(
            builder,
            "Strength",
            stats.strength
        );

        AppendStat(
            builder,
            "Dexterity",
            stats.dexterity
        );

        AppendStat(
            builder,
            "Intelligence",
            stats.intelligence
        );

        AppendStat(
            builder,
            "Vitality",
            stats.vitality
        );

        AppendStat(
            builder,
            "Luck",
            stats.luck
        );

        AppendStat(
            builder,
            "Armor",
            equipment.GetArmor(instance)
        );

        AppendStat(
            builder,
            "Magic Resistance",
            equipment.GetMagicResistance(instance)
        );
    }

    private void AppendStat(
        StringBuilder builder,
        string statName,
        int value)
    {
        if (value == 0)
            return;

        if (value > 0)
        {
            builder.AppendLine(
                $"+{value} {statName}"
            );
        }
        else
        {
            builder.AppendLine(
                $"<color=#FF6666>{value} {statName}</color>"
            );
        }
    }

    // ==============================
    // CONSUMABLE EFFECTS
    // ==============================

    private void AppendConsumableEffects(
        StringBuilder builder,
        ConsumableData consumable)
    {
        if (consumable.effects == null)
            return;

        foreach (ConsumableEffect effect in consumable.effects)
        {
            if (effect == null)
                continue;

            string description =
                GetEffectDescription(effect);

            if (!string.IsNullOrEmpty(description))
                builder.AppendLine(description);
        }
    }

    private string GetEffectDescription(
        ConsumableEffect effect)
    {
        switch (effect.effectType.ToString())
        {
            case "RestoreHealth":
                return $"Restores {effect.amount} Health";

            case "RestoreMana":
                return $"Restores {effect.amount} Mana";

            case "RestoreStamina":
                return $"Restores {effect.amount} Stamina";

            case "HealthRegeneration":
                return $"Health Regeneration: {effect.amount} ({effect.duration}s)";

            case "ManaRegeneration":
                return $"Mana Regeneration: {effect.amount} ({effect.duration}s)";

            case "StaminaRegeneration":
                return $"Stamina Regeneration: {effect.amount} ({effect.duration}s)";

            case "StrengthBuff":
                return $"+{effect.amount} Strength ({effect.duration}s)";

            case "DexterityBuff":
                return $"+{effect.amount} Dexterity ({effect.duration}s)";

            case "IntelligenceBuff":
                return $"+{effect.amount} Intelligence ({effect.duration}s)";

            case "VitalityBuff":
                return $"+{effect.amount} Vitality ({effect.duration}s)";

            case "LuckBuff":
                return $"+{effect.amount} Luck ({effect.duration}s)";

            case "ArmorBuff":
                return $"+{effect.amount} Armor ({effect.duration}s)";

            case "MagicResistanceBuff":
                return $"+{effect.amount} Magic Resistance ({effect.duration}s)";

            case "ResetStatPoints":
                return "Resets allocated stat points";

            default:
                return $"{effect.effectType}: {effect.amount}";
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
                return commonColor;
        }
    }

    // ==============================
    // HIDE TOOLTIP
    // ==============================

    public void Hide()
    {
        if (panel != null)
            panel.SetActive(false);
    }

    private void OnDisable()
    {
        Hide();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}