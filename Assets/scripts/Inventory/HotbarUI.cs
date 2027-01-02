using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TMPro;

public class HotbarUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject hotbarPanel;
    [SerializeField] private RectTransform hotbarSlots;
    [SerializeField] private InventorySlotUI slotPrefab;
    [SerializeField] private ItemDatabase database;
    [SerializeField] private InventoryUI inventoryUI;

    [Header("Slot Settings")]
    [SerializeField] private float slotSize = 64f;
    [SerializeField] private float keyFontSize = 14f;

    private PlayerInventory playerInventory;
    private PlayerCombat2D combat;

    private InventorySlotUI[] slots =
        new InventorySlotUI[InventoryData.HotbarCapacity];

    private CanvasGroup canvasGroup;

    // ==============================
    // INITIALIZATION
    // ==============================

    private void Awake()
    {
        if (hotbarPanel == null ||
            hotbarSlots == null ||
            slotPrefab == null ||
            database == null ||
            inventoryUI == null)
        {
            Debug.LogError(
                "[HotbarUI] Missing references!",
                this
            );

            enabled = false;
            return;
        }

        canvasGroup =
            hotbarPanel.GetComponent<CanvasGroup>();

        if (canvasGroup == null)
        {
            canvasGroup =
                hotbarPanel.AddComponent<CanvasGroup>();
        }

        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;

        GenerateSlots();

        hotbarPanel.SetActive(false);
    }

    private void Update()
    {
        FindLocalInventory();

        bool canShow = CanShowHotbar();

        if (hotbarPanel.activeSelf != canShow)
            hotbarPanel.SetActive(canShow);

        if (!canShow)
            return;

        UpdateInteraction();
    }

    // ==============================
    // GENERATE SLOTS
    // ==============================

    private void GenerateSlots()
    {
        for (int i = 0; i < slots.Length; i++)
        {
            InventorySlotUI slot = Instantiate(
                slotPrefab,
                hotbarSlots
            );

            slot.gameObject.name =
                $"HotbarSlot_{i + 1}";

            slot.Initialize(i);

            RectTransform rect =
                slot.GetComponent<RectTransform>();

            rect.sizeDelta =
                new Vector2(slotSize, slotSize);

            LayoutElement layout =
                slot.GetComponent<LayoutElement>();

            if (layout == null)
            {
                layout =
                    slot.gameObject.AddComponent<LayoutElement>();
            }

            layout.minWidth = slotSize;
            layout.minHeight = slotSize;

            layout.preferredWidth = slotSize;
            layout.preferredHeight = slotSize;

            layout.flexibleWidth = 0f;
            layout.flexibleHeight = 0f;

            CreateKeyLabel(slot.transform, i + 1);

            slots[i] = slot;
        }
    }

    // ==============================
    // KEY LABEL
    // ==============================

    private void CreateKeyLabel(
        Transform parent,
        int keyNumber)
    {
        GameObject labelObject = new GameObject(
            "KeyLabel",
            typeof(RectTransform),
            typeof(TextMeshProUGUI)
        );

        labelObject.transform.SetParent(
            parent,
            false
        );

        RectTransform rect =
            labelObject.GetComponent<RectTransform>();

        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);

        rect.anchoredPosition =
            new Vector2(4f, -3f);

        rect.sizeDelta =
            new Vector2(20f, 20f);

        TextMeshProUGUI label =
            labelObject.GetComponent<TextMeshProUGUI>();

        label.text = keyNumber.ToString();
        label.fontSize = keyFontSize;
        label.fontStyle = FontStyles.Bold;
        label.color = Color.white;

        label.alignment =
            TextAlignmentOptions.TopLeft;

        label.raycastTarget = false;

        labelObject.transform.SetAsLastSibling();
    }

    // ==============================
    // FIND LOCAL PLAYER
    // ==============================

    private void FindLocalInventory()
    {
        PlayerInventory foundInventory = null;

        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager != null &&
            manager.IsListening &&
            manager.IsClient &&
            manager.LocalClient != null)
        {
            NetworkObject player =
                manager.LocalClient.PlayerObject;

            if (player != null &&
                player.IsSpawned &&
                player.IsOwner)
            {
                foundInventory =
                    player.GetComponent<PlayerInventory>();

                if (foundInventory != null &&
                    !foundInventory.IsSpawned)
                {
                    foundInventory = null;
                }
            }
        }

        if (foundInventory == playerInventory)
            return;

        UnbindInventory();

        playerInventory = foundInventory;
        combat = playerInventory != null
            ? playerInventory.GetComponent<PlayerCombat2D>()
            : null;

        if (playerInventory == null)
        {
            ClearSlots();
            return;
        }

        playerInventory.NetworkSlots.OnListChanged +=
            OnInventoryChanged;

        RefreshHotbar();
    }

    // ==============================
    // VISIBILITY
    // ==============================

    private bool CanShowHotbar()
    {
        if (playerInventory == null ||
            !playerInventory.IsSpawned ||
            !playerInventory.IsOwner)
            return false;

        // Only show item slots during combat when the inventory is opened for
        // drag-and-drop management. HotbarInput still blocks all item shortcuts.
        if (combat != null && combat.IsCombatModeActive &&
            (inventoryUI == null || !inventoryUI.IsOpen))
            return false;

        PlayerStats stats =
            playerInventory.GetComponent<PlayerStats>();

        return stats != null &&
               stats.IsInitialized.Value &&
               !stats.IsPermanentlyDead;
    }

    // ==============================
    // INTERACTION
    // ==============================

private void UpdateInteraction()
{
    bool canInteract =
        inventoryUI != null &&
        inventoryUI.CanInteract;

    canvasGroup.blocksRaycasts = canInteract;
    canvasGroup.interactable = canInteract;
}

    // ==============================
    // REFRESH HOTBAR
    // ==============================

    public void RefreshHotbar()
    {
        if (playerInventory == null)
        {
            ClearSlots();
            return;
        }

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] == null)
                continue;

            InventorySlotNetworkData data =
                playerInventory.GetSyncedHotbarSlot(i);

            slots[i].Refresh(data, database);
        }
    }

    // ==============================
    // NETWORK EVENTS
    // ==============================

    private void OnInventoryChanged(
        NetworkListEvent<InventorySlotNetworkData> change)
    {
        if (playerInventory == null)
            return;

        if (change.Type ==
            NetworkListEvent<InventorySlotNetworkData>
                .EventType.Value)
        {
            if (change.Index < 0 ||
                change.Index >= slots.Length)
                return;

            InventorySlotUI slot =
                slots[change.Index];

            if (slot != null)
            {
                slot.Refresh(
                    playerInventory.GetSyncedHotbarSlot(
                        change.Index
                    ),
                    database
                );
            }

            return;
        }

        RefreshHotbar();
    }

    // ==============================
    // SLOT ACCESS
    // ==============================

    public InventorySlotUI GetSlot(int index)
    {
        if (index < 0 || index >= slots.Length)
            return null;

        return slots[index];
    }
    public RectTransform PanelRect =>
    hotbarPanel != null
        ? hotbarPanel.GetComponent<RectTransform>()
        : null;

    // ==============================
    // CLEAR SLOTS
    // ==============================

    private void ClearSlots()
    {
        foreach (InventorySlotUI slot in slots)
        {
            if (slot != null)
                slot.Clear();
        }
    }

    // ==============================
    // UNBIND
    // ==============================

    private void UnbindInventory()
    {
        if (playerInventory != null &&
            playerInventory.NetworkSlots != null)
        {
            playerInventory.NetworkSlots.OnListChanged -=
                OnInventoryChanged;
        }

        playerInventory = null;
        combat = null;
    }

    private void OnDisable()
    {
        UnbindInventory();
        ClearSlots();

        if (hotbarPanel != null)
            hotbarPanel.SetActive(false);
    }

    private void OnDestroy()
    {
        UnbindInventory();
    }
}