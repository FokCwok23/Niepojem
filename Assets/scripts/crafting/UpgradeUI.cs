using System;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

public class UpgradeUI : MonoBehaviour
{
    [Header("Main Panel")]
    public GameObject panel;
    public Button closeButton;

    [Header("Equipment List")]
    public Transform equipmentContainer;

    [Header("Selected Equipment")]
    public TMP_Text itemNameText;
    public TMP_Text locationText;
    public TMP_Text currentLevelText;
    public TMP_Text nextLevelText;
    public TMP_Text multiplierText;

    [Header("Materials")]
    public Transform ingredientContainer;

    [Header("Chances")]
    public TMP_Text stationLevelText;
    public TMP_Text successText;
    public TMP_Text failureText;
    public TMP_Text downgradeText;

    [Header("Controls")]
    public Button upgradeButton;
    public TMP_Text statusText;

    [Header("Settings")]
    public float refreshInterval = 0.2f;
    public float requestTimeout = 5f;

    private UpgradeStation station;
    private PlayerInventory inventory;
    private PlayerEquipment equipment;
    private PlayerStats stats;

    private bool requestPending;
    private float requestStarted;
    private float nextRefresh;

    private string selectedInstanceId;

    private readonly List<UpgradeEntry> entries = new();

    private class UpgradeEntry
    {
        public bool equipped;
        public int slotIndex;
        public InventorySlotNetworkData data;
        public ItemData itemData;
        public Button button;
    }

    public bool IsOpen =>
        panel != null && panel.activeSelf;

    public UpgradeStation CurrentStation => station;

    private void Awake()
    {
        closeButton?.onClick.AddListener(Close);
        upgradeButton?.onClick.AddListener(RequestUpgrade);

        panel?.SetActive(false);
    }

    public bool Open(UpgradeStation targetStation)
    {
        if (targetStation == null ||
            !targetStation.IsSpawned ||
            !targetStation.CanUse ||
            targetStation.Database == null ||
            !targetStation.Database.IsDatabaseValid())
            return false;

        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsClient ||
            manager.LocalClient == null)
            return false;

        NetworkObject player =
            manager.LocalClient.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            !player.IsOwner)
            return false;

        Close();

        station = targetStation;

        inventory =
            player.GetComponent<PlayerInventory>();

        equipment =
            player.GetComponent<PlayerEquipment>();

        stats =
            player.GetComponent<PlayerStats>();

        if (!CanInteract())
        {
            Close();
            return false;
        }

        station.OnUpgradeCompleted +=
            HandleUpgradeCompleted;

        station.OnStationLevelChanged +=
            HandleStationLevelChanged;

        panel.SetActive(true);

        SetStatus("", Color.white);

        RebuildEquipmentList();
        RefreshDetails();

        return true;
    }

    public void Close()
    {
        if (station != null)
        {
            station.OnUpgradeCompleted -=
                HandleUpgradeCompleted;

            station.OnStationLevelChanged -=
                HandleStationLevelChanged;
        }

        station = null;
        inventory = null;
        equipment = null;
        stats = null;

        selectedInstanceId = null;
        requestPending = false;

        entries.Clear();

        ClearContainer(equipmentContainer);
        ClearContainer(ingredientContainer);

        panel?.SetActive(false);
    }

    private bool CanInteract()
    {
        return station != null &&
               station.IsSpawned &&
               station.CanUse &&
               inventory != null &&
               inventory.IsSpawned &&
               inventory.IsOwner &&
               inventory.IsInventoryLoaded.Value &&
               equipment != null &&
               equipment.IsEquipmentInitialized.Value &&
               stats != null &&
               stats.IsInitialized.Value &&
               stats.IsAlive &&
               stats.CurrentHealth.Value > 0 &&
               station.IsInRange(stats.transform);
    }

    private void Update()
    {
        if (!IsOpen)
            return;

        if (!CanInteract())
        {
            Close();
            return;
        }

        if (requestPending &&
            Time.unscaledTime - requestStarted >
            requestTimeout)
        {
            requestPending = false;

            SetStatus(
                "Request timed out. Check your equipment.",
                Color.yellow
            );
        }

        if (Time.unscaledTime < nextRefresh)
            return;

        nextRefresh =
            Time.unscaledTime +
            Mathf.Max(0.05f, refreshInterval);

        RefreshEquipmentList();
        RefreshDetails();
    }

    private List<UpgradeEntry> CollectEquipment()
    {
        List<UpgradeEntry> result = new();

        if (station == null ||
            station.Database == null ||
            equipment == null ||
            inventory == null)
            return result;

        foreach (EquipmentSlot slot in
                 PlayerEquipment.GetAllSlots())
        {
            AddEntry(
                result,
                true,
                (int)slot,
                equipment.GetSyncedSlot(slot)
            );
        }

        for (int i = 0;
             i < inventory.GetSyncedCapacity();
             i++)
        {
            AddEntry(
                result,
                false,
                i,
                inventory.GetSyncedSlot(i)
            );
        }

        return result;
    }

    private void AddEntry(
        List<UpgradeEntry> result,
        bool equipped,
        int slotIndex,
        InventorySlotNetworkData data)
    {
        if (data.IsEmpty || data.Amount != 1)
            return;

        ItemData itemData =
            station.Database.ItemDatabase.GetItem(
                data.ItemId.ToString()
            );

        if (!ItemInstance.IsEquipment(itemData))
            return;

        result.Add(new UpgradeEntry
        {
            equipped = equipped,
            slotIndex = slotIndex,
            data = data,
            itemData = itemData
        });
    }

    private void RefreshEquipmentList()
    {
        List<UpgradeEntry> current = CollectEquipment();

        bool changed = current.Count != entries.Count;

        if (!changed)
        {
            for (int i = 0; i < current.Count; i++)
            {
                if (current[i].equipped != entries[i].equipped ||
                    current[i].slotIndex != entries[i].slotIndex ||
                    !current[i].data.Equals(entries[i].data))
                {
                    changed = true;
                    break;
                }
            }
        }

        if (changed)
            RebuildEquipmentList();
    }

    private void RebuildEquipmentList()
    {
        ClearContainer(equipmentContainer);

        entries.Clear();
        entries.AddRange(CollectEquipment());

        foreach (UpgradeEntry entry in entries)
            CreateEquipmentRow(entry);

        if (FindSelectedEntry() == null)
        {
            selectedInstanceId =
                entries.Count > 0
                    ? entries[0].data.InstanceId.ToString()
                    : null;
        }

        RefreshSelection();
    }

    private void CreateEquipmentRow(UpgradeEntry entry)
    {
        if (equipmentContainer == null)
            return;

        GameObject row = new GameObject(
            "Equipment_" + entry.data.InstanceId,
            typeof(RectTransform),
            typeof(Image),
            typeof(Button),
            typeof(LayoutElement)
        );

        row.transform.SetParent(
            equipmentContainer,
            false
        );

        row.GetComponent<LayoutElement>()
            .preferredHeight = 68f;

        Image background = row.GetComponent<Image>();

        background.color =
            new Color32(38, 42, 53, 255);

        Button button = row.GetComponent<Button>();
        button.targetGraphic = background;

        TMP_Text label = CreateRowText(
            row.transform,
            "ItemLabel",
            20f
        );

        string location =
            entry.equipped
                ? ((EquipmentSlot)entry.slotIndex).ToString()
                : "Inventory";

        label.text =
            entry.itemData.itemName +
            " +" + entry.data.UpgradeLevel +
            "\n<size=15>" + location + "</size>";

        label.color = GetRarityColor(entry.data.Rarity);

        entry.button = button;

        string instanceId =
            entry.data.InstanceId.ToString();

        button.onClick.AddListener(
            () => SelectItem(instanceId)
        );
    }

    private TMP_Text CreateRowText(
        Transform parent,
        string objectName,
        float fontSize)
    {
        GameObject obj = new GameObject(
            objectName,
            typeof(RectTransform),
            typeof(TextMeshProUGUI)
        );

        obj.transform.SetParent(parent, false);

        RectTransform rect =
            obj.GetComponent<RectTransform>();

        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;

        rect.offsetMin = new Vector2(12f, 4f);
        rect.offsetMax = new Vector2(-12f, -4f);

        TMP_Text text = obj.GetComponent<TMP_Text>();

        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.raycastTarget = false;

        return text;
    }

    private void SelectItem(string instanceId)
    {
        if (requestPending)
            return;

        selectedInstanceId = instanceId;

        SetStatus("", Color.white);

        RefreshSelection();
        RefreshDetails();
    }

    private UpgradeEntry FindSelectedEntry()
    {
        if (string.IsNullOrEmpty(selectedInstanceId))
            return null;

        foreach (UpgradeEntry entry in entries)
        {
            if (string.Equals(
                entry.data.InstanceId.ToString(),
                selectedInstanceId,
                StringComparison.OrdinalIgnoreCase))
                return entry;
        }

        return null;
    }

    private void RefreshSelection()
    {
        foreach (UpgradeEntry entry in entries)
        {
            if (entry.button == null)
                continue;

            bool selected =
                entry.data.InstanceId.ToString() ==
                selectedInstanceId;

            entry.button.image.color =
                selected
                    ? new Color32(85, 68, 46, 255)
                    : new Color32(38, 42, 53, 255);

            entry.button.interactable = !requestPending;
        }
    }

    private void RefreshDetails()
    {
        if (station == null)
            return;

        int maximum = station.MaxUpgradeLevel;

        stationLevelText.text =
            $"Station Level {(int)station.CurrentLevel}" +
            $" | Max +{maximum}";

        UpgradeEntry entry = FindSelectedEntry();

        if (entry == null)
        {
            ShowEmptyDetails();
            return;
        }

        int currentLevel = entry.data.UpgradeLevel;

        itemNameText.text = entry.itemData.itemName;

        itemNameText.color =
            GetRarityColor(entry.data.Rarity);

        locationText.text =
            entry.equipped
                ? "Equipped: " +
                  (EquipmentSlot)entry.slotIndex
                : "Inventory";

        currentLevelText.text = "+" + currentLevel;

        // Absolute item limit.

        if (currentLevel >= ItemInstance.MaxUpgradeLevel)
        {
            ShowBlockedUpgrade(
                "MAX",
                "Maximum upgrade level"
            );

            return;
        }

        // Current station limit.

        if (!station.CanUpgradeItem(currentLevel))
        {
            ShowBlockedUpgrade(
                "LOCKED",
                $"Station limit: +{maximum}\n" +
                "Upgrade your station first."
            );

            return;
        }

        nextLevelText.text = "+" + (currentLevel + 1);

        float currentMultiplier =
            1f + currentLevel * 0.1f;

        float nextMultiplier =
            1f + (currentLevel + 1) * 0.1f;

        multiplierText.text =
            $"Upgrade multiplier: " +
            $"x{currentMultiplier:0.0} → " +
            $"x{nextMultiplier:0.0}";

        UpgradeRecipeData recipe =
            station.Database.GetRecipeForItem(
                entry.data.ItemId.ToString()
            );

        if (recipe == null || !recipe.IsValidRecipe())
        {
            ShowBlockedUpgrade(
                "—",
                "No upgrade recipe available"
            );

            return;
        }

        UpgradeSettings settings =
            station.Database.Settings;

        if (settings == null)
        {
            ShowBlockedUpgrade(
                "—",
                "Invalid upgrade settings"
            );

            return;
        }

        bool validChances =
            settings.TryGetChances(
                currentLevel,
                station.CurrentLevel,
                out float success,
                out float failure,
                out float downgrade
            );

        if (!validChances)
        {
            ShowBlockedUpgrade(
                "LOCKED",
                "Upgrade unavailable at this station"
            );

            return;
        }

        successText.text = $"Success: {success:0.#}%";
        failureText.text = $"Failure: {failure:0.#}%";
        downgradeText.text = $"Downgrade: {downgrade:0.#}%";

        bool enoughMaterials =
            RefreshIngredients(
                recipe,
                settings,
                currentLevel
            );

        upgradeButton.interactable =
            enoughMaterials &&
            !requestPending &&
            CanInteract();

        RefreshSelection();
    }

    private void ShowBlockedUpgrade(
        string nextLevel,
        string message)
    {
        nextLevelText.text = nextLevel;
        multiplierText.text = message;

        successText.text = "Success: —";
        failureText.text = "Failure: —";
        downgradeText.text = "Downgrade: —";

        ClearContainer(ingredientContainer);

        upgradeButton.interactable = false;

        RefreshSelection();
    }

    private void ShowEmptyDetails()
    {
        itemNameText.text = "Select equipment";
        itemNameText.color = Color.white;

        locationText.text = "";

        currentLevelText.text = "—";

        ShowBlockedUpgrade("—", "");
    }

    private bool RefreshIngredients(
        UpgradeRecipeData recipe,
        UpgradeSettings settings,
        int currentLevel)
    {
        if (ingredientContainer == null)
            return false;

        bool enough = true;
        int count = recipe.ingredients.Count;

        while (ingredientContainer.childCount > count)
        {
            Transform child =
                ingredientContainer.GetChild(
                    ingredientContainer.childCount - 1
                );

            child.SetParent(null);
            Destroy(child.gameObject);
        }

        for (int i = 0; i < count; i++)
        {
            UpgradeIngredient ingredient =
                recipe.ingredients[i];

            int required =
                recipe.GetRequiredAmount(
                    settings,
                    currentLevel,
                    i
                );

            int available =
                GetAvailableMaterial(ingredient.material);

            bool hasEnough =
                required > 0 && available >= required;

            if (!hasEnough)
                enough = false;

            TMP_Text row;

            if (i < ingredientContainer.childCount)
            {
                row = ingredientContainer
                    .GetChild(i)
                    .GetComponent<TMP_Text>();
            }
            else
            {
                GameObject rowObject = new GameObject(
                    "Ingredient",
                    typeof(RectTransform),
                    typeof(TextMeshProUGUI),
                    typeof(LayoutElement)
                );

                rowObject.transform.SetParent(
                    ingredientContainer,
                    false
                );

                rowObject.GetComponent<LayoutElement>()
                    .preferredHeight = 36f;

                row = rowObject.GetComponent<TMP_Text>();

                row.fontSize = 19f;

                row.alignment =
                    TextAlignmentOptions.MidlineLeft;

                row.raycastTarget = false;
            }

            row.text =
                ingredient.material.itemName +
                "    " + available +
                " / " + required;

            row.color =
                hasEnough
                    ? new Color32(130, 215, 145, 255)
                    : new Color32(235, 105, 105, 255);
        }

        return enough;
    }

    private int GetAvailableMaterial(ItemData material)
    {
        if (material == null || inventory == null)
            return 0;

        long total = 0;

        for (int i = 0;
             i < inventory.GetSyncedCapacity();
             i++)
        {
            InventorySlotNetworkData slot =
                inventory.GetSyncedSlot(i);

            if (slot.IsEmpty ||
                slot.ItemId.ToString() != material.itemId ||
                slot.Quality < 0 ||
                slot.Quality > ItemInstance.MaxQualityLevel)
                continue;

            if (!material.SupportsQuality &&
                slot.Quality != 0)
                continue;

            total += slot.Amount;
        }

        return (int)Math.Min(total, int.MaxValue);
    }

    private void RequestUpgrade()
    {
        if (requestPending || !CanInteract())
            return;

        UpgradeEntry entry = FindSelectedEntry();

        if (entry == null)
            return;

        if (!station.CanUpgradeItem(
            entry.data.UpgradeLevel))
        {
            SetStatus(
                $"Station limit: +{station.MaxUpgradeLevel}",
                Color.yellow
            );

            RefreshDetails();
            return;
        }

        InventorySlotNetworkData current =
            entry.equipped
                ? equipment.GetSyncedSlot(
                    (EquipmentSlot)entry.slotIndex
                  )
                : inventory.GetSyncedSlot(
                    entry.slotIndex
                  );

        if (!current.Equals(entry.data))
        {
            SetStatus(
                "Equipment changed. Select it again.",
                Color.yellow
            );

            RebuildEquipmentList();
            RefreshDetails();

            return;
        }

        requestPending = true;
        requestStarted = Time.unscaledTime;

        SetStatus("Upgrading...", Color.white);

        upgradeButton.interactable = false;

        RefreshSelection();

        bool sent = entry.equipped
            ? station.RequestEquippedUpgrade(
                (EquipmentSlot)entry.slotIndex
              )
            : station.RequestInventoryUpgrade(
                entry.slotIndex
              );

        if (!sent)
        {
            requestPending = false;

            SetStatus(
                "Could not send upgrade request.",
                Color.red
            );

            RefreshDetails();
        }
    }

    private void HandleUpgradeCompleted(
        UpgradeAttemptResult attempt)
    {
        requestPending = false;

        Color color = Color.yellow;

        if (attempt.IsSuccessful)
            color = new Color32(130, 215, 145, 255);
        else if (attempt.IsDowngraded)
            color = new Color32(235, 105, 105, 255);
        else if (!attempt.materialsConsumed)
            color = Color.red;

        SetStatus(
            UpgradeAttemptMessages.GetMessage(attempt),
            color
        );

        RefreshEquipmentList();
        RefreshDetails();
    }

    private void HandleStationLevelChanged(
        UpgradeStationLevel newLevel)
    {
        RefreshDetails();
    }

    private void SetStatus(
        string message,
        Color color)
    {
        if (statusText == null)
            return;

        statusText.text = message;
        statusText.color = color;
    }

    private static Color GetRarityColor(int rarity)
    {
        switch ((ItemRarity)rarity)
        {
            case ItemRarity.Common:
                return Color.white;

            case ItemRarity.Uncommon:
                return new Color32(90, 210, 110, 255);

            case ItemRarity.Rare:
                return new Color32(80, 155, 255, 255);

            case ItemRarity.Epic:
                return new Color32(185, 90, 255, 255);

            case ItemRarity.Legendary:
                return new Color32(255, 185, 65, 255);

            default:
                return Color.white;
        }
    }

    private void ClearContainer(Transform container)
    {
        if (container == null)
            return;

        for (int i = container.childCount - 1;
             i >= 0;
             i--)
        {
            Transform child = container.GetChild(i);

            child.gameObject.SetActive(false);
            child.SetParent(null);

            Destroy(child.gameObject);
        }
    }

    private void OnDisable()
    {
        Close();
    }
}