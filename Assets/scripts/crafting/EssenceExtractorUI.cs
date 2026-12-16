using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TMPro;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class EssenceExtractorUI : MonoBehaviour
{
    [Header("Main Panel")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Button closeButton;

    [Header("Essence List")]
    [SerializeField] private Transform slotContainer;
    [SerializeField] private EssenceSlotUI slotPrefab;

    [Header("Selected Essence")]
    [SerializeField] private TMP_Text essenceName;
    [SerializeField] private TMP_Text tierText;
    [SerializeField] private Image materialIcon;
    [SerializeField] private Image essenceIcon;

    [Header("Quality")]
    [SerializeField] private Button[] qualityButtons;
    [SerializeField] private TMP_Text qualityText;

    [Header("Amounts")]
    [SerializeField] private TMP_Text amountText;
    [SerializeField] private TMP_Text materialAmountText;
    [SerializeField] private TMP_Text availableAmountText;
    [SerializeField] private TMP_Text resultAmountText;

    [Header("Controls")]
    [SerializeField] private Button minusButton;
    [SerializeField] private Button plusButton;
    [SerializeField] private Button maxButton;
    [SerializeField] private Button extractButton;

    private readonly List<EssenceSlotUI> slots = new();

    private EssenceExtractor extractor;
    private PlayerInventory inventory;
    private PlayerStats stats;

    private EssenceData selectedEssence;
    private ItemQuality selectedQuality;

    private int quantity = 1;
    private bool isOpen;
    private float nextRefresh;

    public bool IsOpen => isOpen;

    private void Awake()
    {
        if (closeButton != null)
            closeButton.onClick.AddListener(Close);

        if (minusButton != null)
            minusButton.onClick.AddListener(Decrease);

        if (plusButton != null)
            plusButton.onClick.AddListener(Increase);

        if (maxButton != null)
            maxButton.onClick.AddListener(SelectMax);

        if (extractButton != null)
            extractButton.onClick.AddListener(Extract);

        if (qualityButtons != null)
        {
            for (int i = 0;
                 i < qualityButtons.Length && i < 4;
                 i++)
            {
                int quality = i;

                if (qualityButtons[i] != null)
                {
                    qualityButtons[i].onClick.AddListener(
                        () => SelectQuality(quality)
                    );
                }
            }
        }

        if (panel != null)
            panel.SetActive(false);
    }

    private void Update()
    {
        if (!isOpen)
            return;

        if (!CanInteract() || EscapePressed())
        {
            Close();
            return;
        }

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + 0.1f;
            Refresh();
        }
    }

    private bool EscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    public void Open(EssenceExtractor target)
    {
        if (target == null ||
            !target.IsSpawned ||
            !target.CanUse ||
            target.Database == null)
            return;

        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsClient ||
            manager.LocalClient == null)
            return;

        NetworkObject player =
            manager.LocalClient.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            !player.IsOwner)
            return;

        if (isOpen)
            Close();

        extractor = target;

        inventory =
            player.GetComponent<PlayerInventory>();

        stats =
            player.GetComponent<PlayerStats>();

        if (!CanInteract())
        {
            Close();
            return;
        }

        selectedQuality = ItemQuality.Normal;
        selectedEssence = null;
        quantity = 1;

        isOpen = true;

        if (panel != null)
            panel.SetActive(true);

        GenerateSlots();
        Refresh();
    }

    public void Close()
    {
        isOpen = false;

        if (panel != null)
            panel.SetActive(false);

        ClearSlots();

        extractor = null;
        inventory = null;
        stats = null;
        selectedEssence = null;
    }

    private bool CanInteract()
    {
        return extractor != null &&
            extractor.IsSpawned &&
            extractor.CanUse &&
            inventory != null &&
            inventory.IsSpawned &&
            inventory.IsOwner &&
            inventory.IsInventoryLoaded.Value &&
            stats != null &&
            stats.IsSpawned &&
            stats.IsInitialized.Value &&
            stats.IsAlive &&
            stats.CurrentHealth.Value > 0 &&
            extractor.IsInRange(inventory.transform);
    }

    private void GenerateSlots()
    {
        ClearSlots();

        if (slotContainer == null ||
            slotPrefab == null ||
            extractor == null)
            return;

        List<EssenceData> essences =
            extractor.Database.GetAllEssences();

        essences.Sort((a, b) =>
        {
            int tierComparison =
                a.tier.CompareTo(b.tier);

            if (tierComparison != 0)
                return tierComparison;

            return string.CompareOrdinal(
                a.itemName,
                b.itemName
            );
        });

        foreach (EssenceData essence in essences)
        {
            EssenceSlotUI slot = Instantiate(
                slotPrefab,
                slotContainer
            );

            slot.Initialize(essence, this);
            slots.Add(slot);
        }

        if (essences.Count > 0)
            SelectEssence(essences[0]);
    }

    private void ClearSlots()
    {
        foreach (EssenceSlotUI slot in slots)
        {
            if (slot != null)
            {
                slot.gameObject.SetActive(false);
                Destroy(slot.gameObject);
            }
        }

        slots.Clear();
    }

    public void SelectEssence(EssenceData essence)
    {
        if (!isOpen ||
            essence == null ||
            extractor == null ||
            extractor.Database.GetEssence(
                essence.itemId) != essence)
            return;

        selectedEssence = essence;
        quantity = 1;

        foreach (EssenceSlotUI slot in slots)
        {
            slot.SetSelected(
                slot.Essence == selectedEssence
            );
        }

        Refresh();
    }

    public void SelectQuality(int value)
    {
        ItemQuality quality = (ItemQuality)value;

        if (!isOpen ||
            !ItemInstance.IsValidQuality(quality))
            return;

        selectedQuality = quality;
        quantity = 1;

        Refresh();
    }

    private int GetMaxQuantity()
    {
        if (!CanInteract() ||
            selectedEssence == null)
            return 0;

        return extractor.GetMaxCraftable(
            inventory,
            selectedEssence,
            selectedQuality
        );
    }

    private void Increase()
    {
        quantity = Mathf.Min(
            quantity + 1,
            Mathf.Max(1, GetMaxQuantity())
        );

        Refresh();
    }

    private void Decrease()
    {
        quantity = Mathf.Max(1, quantity - 1);
        Refresh();
    }

    private void SelectMax()
    {
        quantity = Mathf.Max(1, GetMaxQuantity());
        Refresh();
    }

    private void Extract()
    {
        if (!CanInteract() ||
            selectedEssence == null ||
            quantity < 1 ||
            quantity > GetMaxQuantity())
            return;

        extractor.RequestConversion(
            selectedEssence.itemId,
            selectedQuality,
            quantity
        );

        Refresh();
    }

    private void Refresh()
    {
        if (selectedEssence == null ||
            !CanInteract())
        {
            if (extractButton != null)
                extractButton.interactable = false;

            return;
        }

        int available =
            extractor.GetAvailableMaterials(
                inventory,
                selectedEssence,
                selectedQuality
            );

        int maximum = GetMaxQuantity();

        quantity = Mathf.Clamp(
            quantity,
            1,
            Mathf.Max(1, maximum)
        );

        int unitCost = extractor.MaterialCost;
        int required = quantity * unitCost;

        if (essenceName != null)
        {
            essenceName.text =
                selectedEssence.itemName +
                $" | Station Lv. {(int)extractor.CurrentLevel}";
        }

        if (tierText != null)
            tierText.text = "T" + selectedEssence.TierLevel;

        if (qualityText != null)
            qualityText.text = "+" + (int)selectedQuality;

        if (materialIcon != null)
            materialIcon.sprite =
                selectedEssence.SourceMaterial.icon;

        if (essenceIcon != null)
            essenceIcon.sprite = selectedEssence.icon;

        if (amountText != null)
            amountText.text = quantity.ToString();

        if (materialAmountText != null)
            materialAmountText.text = required.ToString();

        if (availableAmountText != null)
        {
            availableAmountText.text =
                available + " / " + required;

            availableAmountText.color =
                available >= required
                    ? Color.white
                    : Color.red;
        }

        if (resultAmountText != null)
            resultAmountText.text = quantity.ToString();

        if (extractButton != null)
            extractButton.interactable =
                maximum >= quantity;

        if (plusButton != null)
            plusButton.interactable =
                quantity < maximum;

        if (minusButton != null)
            minusButton.interactable =
                quantity > 1;

        if (maxButton != null)
            maxButton.interactable =
                maximum > 0;

        if (qualityButtons != null)
        {
            for (int i = 0;
                 i < qualityButtons.Length && i < 4;
                 i++)
            {
                if (qualityButtons[i] != null)
                {
                    qualityButtons[i].interactable =
                        i != (int)selectedQuality;
                }
            }
        }
    }
}