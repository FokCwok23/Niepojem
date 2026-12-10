using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using UnityEngine.SceneManagement;
using TMPro;

public class SplitStackUI : MonoBehaviour
{
    public static SplitStackUI Instance { get; private set; }

    private enum SelectionMode
    {
        Split,
        Drop
    }

    [Header("Panel")]
    [SerializeField] private GameObject panel;

    [Header("Item Information")]
    [SerializeField] private Image itemIcon;
    [SerializeField] private TMP_Text itemName;
    [SerializeField] private TMP_Text availableText;

    [Header("Amount")]
    [SerializeField] private TMP_Text amountText;
    [SerializeField] private TMP_Text remainingText;
    [SerializeField] private Slider amountSlider;

    [Header("Mode Information")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text confirmButtonText;

    [Header("References")]
    [SerializeField] private ItemDatabase database;

    private PlayerInventory playerInventory;
    private InventorySlotNetworkData sourceData;

    private int sourceIndex = -1;
    private int targetIndex = -1;
    private int selectedAmount = 1;
private InventoryUI inventoryUI;
    private SelectionMode currentMode = SelectionMode.Split;

    private Vector2 dropPosition;
    private int dropSceneHandle = -1;

    public bool IsOpen =>
        panel != null && panel.activeSelf;

    public bool IsDropMode =>
        IsOpen && currentMode == SelectionMode.Drop;

    private int MaxSelectableAmount =>
        currentMode == SelectionMode.Drop
            ? sourceData.Amount
            : sourceData.Amount - 1;

    private void Awake()
    {
        Instance = this;
inventoryUI = GetComponent<InventoryUI>();
        amountSlider.wholeNumbers = true;

        amountSlider.onValueChanged.AddListener(
            OnAmountChanged
        );

        Close();
    }
private bool CanInteractWithInventory()
{
    return inventoryUI != null &&
           inventoryUI.CanInteract;
}
    private void Update()
    {
        if (!IsOpen)
            return;

        if (!IsSelectionValid())
            Close();
    }

    // ==============================
    // GET LOCAL INVENTORY
    // ==============================

    private PlayerInventory GetLocalInventory()
    {
        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsClient ||
            !manager.IsListening)
            return null;

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null || !player.IsSpawned)
            return null;

        PlayerInventory inventory =
            player.GetComponent<PlayerInventory>();

        if (inventory == null ||
            !inventory.IsOwner ||
            !inventory.IsSpawned)
            return null;

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive)
            return null;

        return inventory;
    }

    // ==============================
    // SHIFT + CLICK
    // ==============================

public void Open(InventorySlotUI sourceSlot)
{
    if (!CanInteractWithInventory())
        return;

    if (sourceSlot == null ||
        sourceSlot.IsEmpty ||
        sourceSlot.SlotData.Amount <= 1 ||
        IsOpen ||
        PauseMenu.IsPaused)
        return;

    if (!inventoryUI.IsValidStorageSlot(sourceSlot))
        return;

    PlayerInventory inventory =
        GetLocalInventory();

    if (inventory == null)
        return;

    InventorySlotUI firstEmptySlot = null;

    int capacity = inventory.GetSyncedCapacity();

    // Hotbar first, backpack second.

    for (int i = 0; i < capacity; i++)
    {
        if (i == sourceSlot.SlotIndex)
            continue;

        if (!inventory.GetSyncedSlot(i).IsEmpty)
            continue;

        InventorySlotUI slot =
            inventoryUI.GetSlotByGlobalIndex(i);

        if (slot == null ||
            !slot.IsEmpty ||
            !inventoryUI.IsValidStorageSlot(slot))
            continue;

        firstEmptySlot = slot;
        break;
    }

    if (firstEmptySlot == null)
    {
        Debug.Log("[SplitStack] Inventory is full!");
        return;
    }

    Open(sourceSlot, firstEmptySlot);
}
    // ==============================
    // SHIFT + DRAG TO SLOT
    // ==============================

    public void Open(
        InventorySlotUI sourceSlot,
        InventorySlotUI targetSlot)
    {
        if (!CanInteractWithInventory())
    return;

if (!inventoryUI.IsValidStorageSlot(sourceSlot) ||
    !inventoryUI.IsValidStorageSlot(targetSlot))
    return;
        if (sourceSlot == null ||
            targetSlot == null ||
            IsOpen ||
            PauseMenu.IsPaused)
            return;

        if (sourceSlot == targetSlot)
            return;

        if (sourceSlot.IsEmpty ||
            !targetSlot.IsEmpty ||
            sourceSlot.SlotData.Amount <= 1)
            return;

        if (sourceSlot.GetComponent<EquipmentSlotUI>() != null ||
            targetSlot.GetComponent<EquipmentSlotUI>() != null)
            return;

        PlayerInventory inventory =
            GetLocalInventory();

        if (inventory == null)
            return;

        int capacity =
            inventory.GetSyncedCapacity();

        if (sourceSlot.SlotIndex < 0 ||
            sourceSlot.SlotIndex >= capacity ||
            targetSlot.SlotIndex < 0 ||
            targetSlot.SlotIndex >= capacity)
            return;

        if (sourceSlot.SlotIndex == targetSlot.SlotIndex)
            return;

        if (!inventory.GetSyncedSlot(sourceSlot.SlotIndex)
            .Equals(sourceSlot.SlotData))
            return;

        if (!inventory.GetSyncedSlot(targetSlot.SlotIndex).IsEmpty)
            return;

        OpenSelection(
            inventory,
            sourceSlot,
            targetSlot.SlotIndex,
            SelectionMode.Split,
            Vector2.zero
        );
    }

    // ==============================
    // SHIFT + DRAG OUTSIDE INVENTORY
    // ==============================

    public void OpenDrop(
        InventorySlotUI sourceSlot,
        Vector2 worldPosition)
    {
        if (!CanInteractWithInventory())
    return;

if (!inventoryUI.IsValidStorageSlot(sourceSlot))
    return;
        if (sourceSlot == null ||
            sourceSlot.IsEmpty ||
            sourceSlot.SlotData.Amount <= 1 ||
            IsOpen ||
            PauseMenu.IsPaused)
            return;

        if (sourceSlot.GetComponent<EquipmentSlotUI>() != null)
            return;

        if (!IsFinitePosition(worldPosition))
            return;

        PlayerInventory inventory =
            GetLocalInventory();

        if (inventory == null)
            return;

        int capacity =
            inventory.GetSyncedCapacity();

        if (sourceSlot.SlotIndex < 0 ||
            sourceSlot.SlotIndex >= capacity)
            return;

        if (!inventory.GetSyncedSlot(sourceSlot.SlotIndex)
            .Equals(sourceSlot.SlotData))
            return;

        OpenSelection(
            inventory,
            sourceSlot,
            -1,
            SelectionMode.Drop,
            worldPosition
        );
    }

    // ==============================
    // OPEN SELECTION PANEL
    // ==============================

    private void OpenSelection(
        PlayerInventory inventory,
        InventorySlotUI sourceSlot,
        int destinationIndex,
        SelectionMode mode,
        Vector2 worldPosition)
    {
        if (database == null)
            return;

        ItemData data = database.GetItem(
            sourceSlot.SlotData.ItemId.ToString()
        );

        if (data == null)
            return;

        playerInventory = inventory;

        sourceIndex = sourceSlot.SlotIndex;
        targetIndex = destinationIndex;

        sourceData = sourceSlot.SlotData;

        currentMode = mode;

        dropPosition = worldPosition;

        dropSceneHandle =
            SceneManager.GetActiveScene().handle;

        itemIcon.sprite = data.icon;
        itemIcon.enabled = data.icon != null;

        itemName.text = data.itemName;

        if (sourceData.UpgradeLevel > 0)
        {
            itemName.text +=
                $" +{sourceData.UpgradeLevel}";
        }

        availableText.text =
            $"Available: {sourceData.Amount}";

        RefreshMode();

        amountSlider.minValue = 1;
        amountSlider.maxValue = MaxSelectableAmount;

        selectedAmount = Mathf.Clamp(
            sourceData.Amount / 2,
            1,
            MaxSelectableAmount
        );

        amountSlider.SetValueWithoutNotify(
            selectedAmount
        );

        RefreshAmount();

        if (ItemTooltipUI.Instance != null)
            ItemTooltipUI.Instance.Hide();

        panel.SetActive(true);
        panel.transform.SetAsLastSibling();
    }

    // ==============================
    // MODE VISUALS
    // ==============================

    private void RefreshMode()
    {
        bool dropping =
            currentMode == SelectionMode.Drop;

        if (titleText != null)
        {
            titleText.text = dropping
                ? "Drop Items"
                : "Split Stack";
        }

        if (confirmButtonText != null)
        {
            confirmButtonText.text = dropping
                ? "Drop"
                : "Split";
        }
    }

    // ==============================
    // VALIDATION
    // ==============================

    private bool IsSelectionValid()
    {
        if (!CanInteractWithInventory())
    return false;
        if (PauseMenu.IsPaused)
            return false;

        if (playerInventory == null ||
            !playerInventory.IsSpawned ||
            !playerInventory.IsOwner)
            return false;

        if (GetLocalInventory() != playerInventory)
            return false;

        if (SceneManager.GetActiveScene().handle !=
            dropSceneHandle)
            return false;

        int capacity =
            playerInventory.GetSyncedCapacity();

        if (sourceIndex < 0 ||
            sourceIndex >= capacity)
            return false;

        if (!playerInventory.GetSyncedSlot(sourceIndex)
            .Equals(sourceData))
            return false;

        if (currentMode == SelectionMode.Drop)
        {
            return IsFinitePosition(dropPosition);
        }

        if (targetIndex < 0 ||
            targetIndex >= capacity ||
            targetIndex == sourceIndex)
            return false;

        if (!playerInventory.GetSyncedSlot(targetIndex).IsEmpty)
            return false;

        return true;
    }

    private bool IsFinitePosition(Vector2 position)
    {
        return
            !float.IsNaN(position.x) &&
            !float.IsNaN(position.y) &&
            !float.IsInfinity(position.x) &&
            !float.IsInfinity(position.y);
    }

    // ==============================
    // CHANGE AMOUNT
    // ==============================

    public void OnAmountChanged(float value)
    {
        selectedAmount = Mathf.Clamp(
            Mathf.RoundToInt(value),
            1,
            Mathf.Max(1, MaxSelectableAmount)
        );

        RefreshAmount();
    }

    public void IncreaseAmount()
    {
        if (!IsOpen)
            return;

        amountSlider.value = Mathf.Min(
            selectedAmount + 1,
            MaxSelectableAmount
        );
    }

    public void DecreaseAmount()
    {
        if (!IsOpen)
            return;

        amountSlider.value = Mathf.Max(
            selectedAmount - 1,
            1
        );
    }

    private void RefreshAmount()
    {
        amountText.text =
            selectedAmount.ToString();

        remainingText.text =
            $"Remaining: {sourceData.Amount - selectedAmount}";
    }

    // ==============================
    // CONFIRM SPLIT OR DROP
    // ==============================

    public void ConfirmSplit()
    {
        if (!IsOpen)
            return;

        if (!IsSelectionValid())
        {
            Close();
            return;
        }

        if (selectedAmount <= 0 ||
            selectedAmount > MaxSelectableAmount)
            return;

        if (currentMode == SelectionMode.Drop)
        {
            playerInventory.RequestDropItemRpc(
                sourceIndex,
                selectedAmount,
                dropPosition,
                sourceData
            );
        }
        else
        {
            playerInventory.RequestSplitStackRpc(
                sourceIndex,
                targetIndex,
                selectedAmount,
                sourceData
            );
        }

        Close();
    }

    // ==============================
    // CLOSE PANEL
    // ==============================

    public void Close()
    {
        if (panel != null)
            panel.SetActive(false);

        playerInventory = null;

        sourceIndex = -1;
        targetIndex = -1;

        sourceData = default;

        selectedAmount = 1;

        currentMode = SelectionMode.Split;

        dropPosition = Vector2.zero;
        dropSceneHandle = -1;

        RefreshMode();
    }

    private void OnDestroy()
    {
        if (amountSlider != null)
        {
            amountSlider.onValueChanged.RemoveListener(
                OnAmountChanged
            );
        }

        if (Instance == this)
            Instance = null;
    }
}