using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Unity.Netcode;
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

    [Header("Comparison Settings")]
    [SerializeField] private bool enableComparison = true;

    [SerializeField] private Color positiveColor =
        new Color32(74, 222, 128, 255);

    [SerializeField] private Color negativeColor =
        new Color32(248, 113, 113, 255);

    [SerializeField] private Color neutralColor =
        new Color32(160, 160, 160, 255);

    [SerializeField] private bool showEqualStats = false;

    [Header("Cursor Settings")]
    [SerializeField] private Vector2 cursorOffset =
        new Vector2(18f, -18f);

    [SerializeField, Min(0f)]
    private float screenPadding = 10f;

    private Canvas rootCanvas;
    private RectTransform canvasRect;
    private RectTransform tooltipRect;

    private bool referencesValid;

    private InventorySlotNetworkData displayedSlot;

    private PlayerEquipment observedEquipment;

    private struct EquipmentComparison
    {
        public bool available;
        public bool alreadyEquipped;
        public EquipmentSlot slot;

        public EquipmentData data;
        public ItemInstance item;
    }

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
            canvasRect =
                rootCanvas.transform as RectTransform;
        }

        if (panel != null)
        {
            tooltipRect =
                panel.GetComponent<RectTransform>();

            if (tooltipRect != null)
            {
                tooltipRect.anchorMin =
                    new Vector2(0, 1);

                tooltipRect.anchorMax =
                    new Vector2(0, 1);

                tooltipRect.pivot =
                    new Vector2(0, 1);
            }

            CanvasGroup group =
                panel.GetComponent<CanvasGroup>();

            if (group == null)
                group = panel.AddComponent<CanvasGroup>();

            group.blocksRaycasts = false;
            group.interactable = false;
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

        if (statsText != null)
            statsText.richText = true;

        if (descriptionText != null)
            descriptionText.richText = true;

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

        ItemInstance instance = CreateInstance(slot);

        if (!instance.IsValid(database))
        {
            Hide();
            return;
        }

        displayedSlot = slot;

        BindEquipment(
            data is EquipmentData
                ? GetLocalEquipment()
                : null
        );

        EquipmentComparison comparison = default;

        if (data is EquipmentData equipment)
        {
            comparison = GetComparison(
                equipment,
                instance
            );
        }

        // Item name

        itemName.text = GetDisplayName(
            data,
            instance
        );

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

        if (comparison.alreadyEquipped)
        {
            itemTypeText.text += " - Equipped";
        }

        // Statistics

        string statistics = GetItemStatistics(
            data,
            instance,
            comparison
        );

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

        // Description

        string description = GetItemDescription(
            data,
            comparison
        );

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

    private ItemInstance CreateInstance(
        InventorySlotNetworkData slot)
    {
        return new ItemInstance
        {
            instanceId = slot.InstanceId.ToString(),
            itemId = slot.ItemId.ToString(),
            rarity = (ItemRarity)slot.Rarity,
            upgradeLevel = slot.UpgradeLevel
        };
    }

    private string GetDisplayName(
        ItemData data,
        ItemInstance instance)
    {
        if (instance.upgradeLevel > 0)
        {
            return
                $"{data.itemName} +{instance.upgradeLevel}";
        }

        return data.itemName;
    }

    // ==============================
    // LOCAL PLAYER EQUIPMENT
    // ==============================

    private PlayerEquipment GetLocalEquipment()
    {
        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            !manager.IsClient ||
            manager.ShutdownInProgress)
            return null;

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null || !player.IsSpawned)
            return null;

        PlayerEquipment equipment =
            player.GetComponent<PlayerEquipment>();

        if (equipment == null ||
            !equipment.IsSpawned ||
            !equipment.IsOwner ||
            !equipment.IsEquipmentInitialized.Value)
            return null;

        return equipment;
    }

    private void BindEquipment(
        PlayerEquipment equipment)
    {
        if (observedEquipment == equipment)
            return;

        UnbindEquipment();

        observedEquipment = equipment;

        if (observedEquipment != null)
        {
            observedEquipment.OnEquipmentChanged +=
                OnEquipmentChanged;
        }
    }

    private void UnbindEquipment()
    {
        if (observedEquipment != null)
        {
            observedEquipment.OnEquipmentChanged -=
                OnEquipmentChanged;
        }

        observedEquipment = null;
    }

    private void OnEquipmentChanged()
    {
        // Slot data may have changed.
        // Hide until the hovered slot refreshes
        // and displays its current contents.

        Hide();
    }

    // ==============================
    // EQUIPMENT COMPARISON
    // ==============================

    private EquipmentComparison GetComparison(
        EquipmentData data,
        ItemInstance instance)
    {
        EquipmentComparison result = default;

        PlayerEquipment equipment =
            observedEquipment;

        if (equipment == null)
            return result;

        EquipmentSlot[] allSlots =
            PlayerEquipment.GetAllSlots();

        // Check whether this exact item
        // is already equipped.

        foreach (EquipmentSlot slot in allSlots)
        {
            InventorySlotNetworkData equipped =
                equipment.GetSyncedSlot(slot);

            if (equipped.IsEmpty)
                continue;

            if (string.Equals(
                equipped.InstanceId.ToString(),
                instance.instanceId,
                System.StringComparison.OrdinalIgnoreCase))
            {
                result.alreadyEquipped = true;
                result.slot = slot;

                return result;
            }
        }

        if (!enableComparison)
            return result;

        bool foundCompatibleSlot = false;

        EquipmentSlot selectedSlot = default;

        // Prefer an empty compatible slot.
        // If all compatible slots are occupied,
        // select the first compatible slot.

        foreach (EquipmentSlot slot in allSlots)
        {
            if (!EquipmentSlotValidator.CanEquip(
                data,
                slot))
                continue;

            if (!foundCompatibleSlot)
            {
                selectedSlot = slot;
                foundCompatibleSlot = true;
            }

            InventorySlotNetworkData equipped =
                equipment.GetSyncedSlot(slot);

            if (equipped.IsEmpty)
            {
                selectedSlot = slot;
                break;
            }
        }

        if (!foundCompatibleSlot)
            return result;

        result.available = true;
        result.slot = selectedSlot;

        InventorySlotNetworkData current =
            equipment.GetSyncedSlot(selectedSlot);

        // Empty equipment slot.
        // Compare against zero bonuses.

        if (current.IsEmpty)
            return result;

        EquipmentData currentData =
            database.GetItem(
                current.ItemId.ToString()
            ) as EquipmentData;

        if (currentData == null)
            return default;

        ItemInstance currentItem =
            CreateInstance(current);

        if (!currentItem.IsValid(database))
            return default;

        result.data = currentData;
        result.item = currentItem;

        return result;
    }

    // ==============================
    // ITEM STATISTICS
    // ==============================

    private string GetItemStatistics(
        ItemData data,
        ItemInstance instance,
        EquipmentComparison comparison)
    {
        StringBuilder builder = new StringBuilder();

        if (data is EquipmentData equipment)
        {
            AppendEquipmentStats(
                builder,
                equipment,
                instance,
                comparison
            );
        }

        if (data is WeaponData weapon)
        {
            AppendWeaponStats(
                builder,
                weapon,
                comparison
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
        ItemInstance instance,
        EquipmentComparison comparison)
    {
        CharacterStats stats =
            equipment.GetStatBonuses(instance);

        CharacterStats oldStats =
            new CharacterStats();

        int oldArmor = 0;
        int oldMagicResistance = 0;

        if (comparison.available &&
            comparison.data != null &&
            comparison.item != null)
        {
            oldStats = comparison.data.GetStatBonuses(
                comparison.item
            );

            oldArmor = comparison.data.GetArmor(
                comparison.item
            );

            oldMagicResistance =
                comparison.data.GetMagicResistance(
                    comparison.item
                );
        }

        AppendStat(
            builder,
            "Strength",
            stats.strength,
            oldStats.strength,
            comparison.available
        );

        AppendStat(
            builder,
            "Dexterity",
            stats.dexterity,
            oldStats.dexterity,
            comparison.available
        );

        AppendStat(
            builder,
            "Intelligence",
            stats.intelligence,
            oldStats.intelligence,
            comparison.available
        );

        AppendStat(
            builder,
            "Vitality",
            stats.vitality,
            oldStats.vitality,
            comparison.available
        );

        AppendStat(
            builder,
            "Precision",
            stats.precision,
            oldStats.precision,
            comparison.available
        );

        AppendStat(
            builder,
            "Faith",
            stats.faith,
            oldStats.faith,
            comparison.available
        );

        AppendStat(
            builder,
            "Armor",
            equipment.GetArmor(instance),
            oldArmor,
            comparison.available
        );

        AppendStat(
            builder,
            "Magic Resistance",
            equipment.GetMagicResistance(instance),
            oldMagicResistance,
            comparison.available
        );
        var res=equipment.GetResistances(instance);
        var old=comparison.available&&comparison.data!=null?comparison.data.GetResistances(comparison.item):default;
        foreach(var type in new[]{DamageType.Fire,DamageType.Frost,DamageType.Lightning,DamageType.Poison,DamageType.Holy,DamageType.Shadow})
            AppendStat(builder,type+" Resistance",Mathf.RoundToInt(res.Get(type)),Mathf.RoundToInt(old.Get(type)),comparison.available);
        if(equipment.combatModifiers!=null)
            foreach(var mod in equipment.combatModifiers)if(mod!=null)builder.AppendLine($"{mod.stat}: {mod.amount*instance.GetTotalMultiplier():+0.##;-0.##;0}");
    }

    private void AppendStat(
        StringBuilder builder,
        string statName,
        int value,
        int oldValue,
        bool compare)
    {
        if (value == 0 &&
            (!compare || oldValue == 0))
            return;

        string valueText =
            value > 0
                ? $"+{value}"
                : value.ToString();

        if (value < 0)
        {
            valueText = ColorText(
                valueText,
                negativeColor
            );
        }

        builder.Append(
            $"{statName}: {valueText}"
        );

        if (compare)
        {
            long difference =
                (long)value - oldValue;

            AppendDifference(
                builder,
                difference
            );
        }

        builder.AppendLine();
    }

    // ==============================
    // WEAPON STATISTICS
    // ==============================

    private void AppendWeaponStats(
        StringBuilder builder,
        WeaponData weapon,
        EquipmentComparison comparison)
    {
        WeaponData oldWeapon =
            comparison.data as WeaponData;

        bool compare =
            comparison.available &&
            oldWeapon != null;

        if (builder.Length > 0)
            builder.AppendLine();

        builder.AppendLine(
            ColorText(
                "Weapon Statistics",
                neutralColor
            )
        );

        builder.AppendLine($"Weapon: {weapon.weaponType}");
        if(weapon.damageChannels!=null&&weapon.damageChannels.Length>0)
        {
            foreach(var channel in weapon.damageChannels)
                if(channel!=null)builder.AppendLine($"{channel.type} — Base: {channel.baseDamage:0.##}");
        }
        else builder.AppendLine(weapon.IsMelee?$"Physical + {weapon.legacyMeleeElement} ({weapon.legacyMeleeElementPercent:0.#}%)":$"Damage: {weapon.damageType}");

        builder.AppendLine(
            $"Attack Type: {(weapon.IsMelee?"Melee":"Ranged")}"
        );

        AppendWeaponValue(
            builder,
            "Attack Speed",
            weapon.attackSpeed,
            compare ? oldWeapon.attackSpeed : 0f,
            compare
        );

        AppendWeaponValue(
            builder,
            "Attack Range",
            weapon.attackRange,
            compare ? oldWeapon.attackRange : 0f,
            compare
        );

        AppendWeaponValue(
            builder,
            "Critical Chance",
            weapon.criticalChance,
            compare ? oldWeapon.criticalChance : 0f,
            compare,
            "%"
        );

        AppendWeaponValue(
            builder,
            "Critical Multiplier",
            weapon.criticalMultiplier,
            compare ? oldWeapon.criticalMultiplier : 0f,
            compare,
            "x"
        );

        AppendWeaponValue(
            builder,
            "Stamina Cost",
            0,
            0,
            compare,
            "",
            true
        );

        AppendWeaponValue(
            builder,
            "Mana Cost",
            weapon.manaCost,
            compare ? oldWeapon.manaCost : 0f,
            compare,
            "",
            true
        );

        builder.AppendLine();

        builder.AppendLine(
            ColorText(
                "Damage Scaling",
                neutralColor
            )
        );

        if(weapon.damageChannels!=null&&weapon.damageChannels.Length>0)
        {
            foreach(var c in weapon.damageChannels)
            {
                if(c==null||c.scaling==null)continue;
                builder.AppendLine($"{c.type}: STR {c.scaling.strength:0.##}, VIT {c.scaling.vitality:0.##}, DEX {c.scaling.dexterity:0.##}, PRC {c.scaling.precision:0.##}, INT {c.scaling.intelligence:0.##}, FTH {c.scaling.faith:0.##}");
            }
            return;
        }
        AppendScaling(
            builder,
            "STR",
            weapon.strengthScaling,
            compare ? oldWeapon.strengthScaling : 0f,
            compare
        );

        AppendScaling(
            builder,
            "DEX",
            weapon.dexterityScaling,
            compare ? oldWeapon.dexterityScaling : 0f,
            compare
        );

        AppendScaling(
            builder,
            "INT",
            weapon.intelligenceScaling,
            compare ? oldWeapon.intelligenceScaling : 0f,
            compare
        );

        AppendScaling(
            builder,
            "VIT",
            weapon.vitalityScaling,
            compare ? oldWeapon.vitalityScaling : 0f,
            compare
        );

        AppendScaling(
            builder,
            "PRC",
            weapon.precisionScaling,
            compare ? oldWeapon.precisionScaling : 0f,
            compare
        );

        AppendScaling(
            builder,
            "FTH",
            weapon.faithScaling,
            compare ? oldWeapon.faithScaling : 0f,
            compare
        );
    }

    private void AppendScaling(
        StringBuilder builder,
        string statName,
        float value,
        float oldValue,
        bool compare)
    {
        if (Mathf.Approximately(value, 0f) &&
            (!compare ||
             Mathf.Approximately(oldValue, 0f)))
            return;

        AppendWeaponValue(
            builder,
            statName,
            value,
            oldValue,
            compare,
            "x"
        );
    }

    private void AppendWeaponValue(
        StringBuilder builder,
        string label,
        float value,
        float oldValue,
        bool compare,
        string suffix = "",
        bool lowerIsBetter = false)
    {
        builder.Append(
            $"{label}: {value:0.##}{suffix}"
        );

        if (compare)
        {
            float difference = value - oldValue;

            AppendDifference(
                builder,
                difference,
                suffix,
                lowerIsBetter
            );
        }

        builder.AppendLine();
    }

    // ==============================
    // COMPARISON COLORS
    // ==============================

    private void AppendDifference(
        StringBuilder builder,
        double difference,
        string suffix = "",
        bool lowerIsBetter = false)
    {
        if (System.Math.Abs(difference) < 0.0001)
        {
            if (showEqualStats)
            {
                builder.Append(
                    " " + ColorText(
                        "(0)",
                        neutralColor
                    )
                );
            }

            return;
        }

        bool improvement =
            lowerIsBetter
                ? difference < 0
                : difference > 0;

        Color color =
            improvement
                ? positiveColor
                : negativeColor;

        string sign =
            difference > 0 ? "+" : "";

        string text =
            $"({sign}{difference:0.##}{suffix})";

        builder.Append(
            " " + ColorText(text, color)
        );
    }

    private string ColorText(
        string text,
        Color color)
    {
        string hex =
            ColorUtility.ToHtmlStringRGB(color);

        return $"<color=#{hex}>{text}</color>";
    }

    // ==============================
    // ITEM DESCRIPTION
    // ==============================

    private string GetItemDescription(
        ItemData data,
        EquipmentComparison comparison)
    {
        StringBuilder builder = new StringBuilder();

        if (!string.IsNullOrWhiteSpace(data.description))
        {
            builder.Append(
                data.description.Trim()
            );
        }

        if (data is EquipmentData)
        {
            if (builder.Length > 0)
                builder.Append("\n\n");

            if (comparison.alreadyEquipped)
            {
                builder.AppendLine(
                    ColorText(
                        $"Equipped: {GetSlotName(comparison.slot)}",
                        positiveColor
                    )
                );

                builder.Append(
                    "<color=#F4AA35>Double-click to unequip</color>"
                );
            }
            else
            {
                if (comparison.available)
                {
                    if (comparison.data != null &&
                        comparison.item != null)
                    {
                        string currentName =
                            GetDisplayName(
                                comparison.data,
                                comparison.item
                            );

                        builder.AppendLine(
                            ColorText(
                                $"Compared to: {GetSlotName(comparison.slot)}",
                                neutralColor
                            )
                        );

                        builder.AppendLine(
                            ColorText(
                                currentName,
                                GetRarityColor(
                                    comparison.item.rarity
                                )
                            )
                        );
                    }
                    else
                    {
                        builder.AppendLine(
                            ColorText(
                                $"Empty slot: {GetSlotName(comparison.slot)}",
                                neutralColor
                            )
                        );
                    }
                }

                builder.Append(
                    "<color=#F4AA35>Double-click to equip</color>"
                );
            }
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

        return builder.ToString().TrimEnd();
    }

    private string GetSlotName(EquipmentSlot slot)
    {
        switch (slot)
        {
            case EquipmentSlot.Ring1:
                return "Ring 1";

            case EquipmentSlot.Ring2:
                return "Ring 2";

            default:
                return slot.ToString();
        }
    }

    // ==============================
    // CONSUMABLE VALIDATION
    // ==============================

    private bool HasSupportedConsumableEffects(
        ConsumableData consumable)
    {
        if (!consumable.HasValidEffects())
            return false;

        foreach (ConsumableEffect effect
                 in consumable.effects)
        {
            if (effect == null)
                return false;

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
    // CONSUMABLE EFFECTS
    // ==============================

    private void AppendConsumableEffects(
        StringBuilder builder,
        ConsumableData consumable)
    {
        if (consumable.effects == null)
            return;

        foreach (ConsumableEffect effect
                 in consumable.effects)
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

            case "PrecisionBuff":
                return $"+{effect.amount} Precision ({effect.duration}s)";

            case "FaithBuff":
                return $"+{effect.amount} Faith ({effect.duration}s)";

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

        float x =
            localPosition.x + cursorOffset.x;

        float y =
            localPosition.y + cursorOffset.y;

        // Right screen edge

        if (x + width >
            bounds.xMax - screenPadding)
        {
            x = localPosition.x -
                width -
                Mathf.Abs(cursorOffset.x);
        }

        // Bottom screen edge

        if (y - height <
            bounds.yMin + screenPadding)
        {
            y = localPosition.y +
                height +
                Mathf.Abs(cursorOffset.y);
        }

        float minX =
            bounds.xMin + screenPadding;

        float maxX =
            bounds.xMax - width - screenPadding;

        float minY =
            bounds.yMin + height + screenPadding;

        float maxY =
            bounds.yMax - screenPadding;

        x = maxX < minX
            ? minX
            : Mathf.Clamp(x, minX, maxX);

        y = minY > maxY
            ? maxY
            : Mathf.Clamp(y, minY, maxY);

        tooltipRect.position =
            canvasRect.TransformPoint(
                new Vector3(x, y, 0f)
            );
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
        UnbindEquipment();

        displayedSlot = default;

        if (panel != null)
            panel.SetActive(false);
    }

    private void OnDisable()
    {
        Hide();
    }

    private void OnDestroy()
    {
        UnbindEquipment();

        if (Instance == this)
            Instance = null;
    }
}