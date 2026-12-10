using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Unity.Netcode;
using TMPro;

public class InventoryDragManager : MonoBehaviour
{
    public static InventoryDragManager Instance
    {
        get;
        private set;
    }

    [Header("Drag Settings")]
    [SerializeField] private Vector2 iconSize =
        new Vector2(64, 64);

    [SerializeField, Range(0f, 1f)]
    private float iconAlpha = 0.85f;

    [Header("Drop Settings")]
    [SerializeField] private RectTransform inventoryPanel;

    private Canvas canvas;
private InventoryUI inventoryUI;
private HotbarUI hotbarUI;
    private GameObject dragObject;
    private RectTransform dragRect;

    private InventorySlotNetworkData sourceData;
    private bool isSplitDrag;

    public InventorySlotUI SourceSlot
    {
        get;
        private set;
    }

    public bool IsDragging => SourceSlot != null;

    private void Awake()
    {
        Instance = this;
inventoryUI = GetComponent<InventoryUI>();
hotbarUI = GetComponent<HotbarUI>();
        canvas = GetComponentInParent<Canvas>();

        if (canvas != null)
            canvas = canvas.rootCanvas;

        if (canvas == null)
        {
            Debug.LogError(
                "[InventoryDrag] Canvas not found!"
            );
        }

        if (inventoryPanel == null)
        {
            Debug.LogError(
                "[InventoryDrag] Inventory Panel not assigned!"
            );
        }
    }
private bool CanInteractWithInventory()
{
    return inventoryUI != null &&
           inventoryUI.CanInteract;
}
    // ==============================
    // BEGIN DRAG
    // ==============================

    public bool BeginDrag(
        InventorySlotUI source,
        Sprite sprite,
        int amount,
        Vector2 screenPosition,
        bool splitDrag = false)
    {
        if (!CanInteractWithInventory())
    return false;

if (!inventoryUI.IsValidStorageSlot(source))
    return false;
        if (source == null ||
            sprite == null ||
            canvas == null ||
            source.IsEmpty)
            return false;

        if (PauseMenu.IsPaused)
            return false;

        if (SplitStackUI.Instance != null &&
            SplitStackUI.Instance.IsOpen)
            return false;

        if (splitDrag && amount <= 1)
            return false;

        if (source.GetComponent<EquipmentSlotUI>() != null)
            return false;

        CancelDrag();

        SourceSlot = source;
        sourceData = source.SlotData;
        isSplitDrag = splitDrag;

        dragObject = new GameObject(
            "DraggedItem",
            typeof(RectTransform),
            typeof(CanvasGroup)
        );

        dragObject.transform.SetParent(
            canvas.transform,
            false
        );

        dragObject.transform.SetAsLastSibling();

        dragRect =
            dragObject.GetComponent<RectTransform>();

        dragRect.anchorMin = new Vector2(0.5f, 0.5f);
        dragRect.anchorMax = new Vector2(0.5f, 0.5f);
        dragRect.pivot = new Vector2(0.5f, 0.5f);

        dragRect.sizeDelta = iconSize;

        CanvasGroup group =
            dragObject.GetComponent<CanvasGroup>();

        group.blocksRaycasts = false;
        group.interactable = false;
        group.alpha = iconAlpha;

        GameObject iconObject = new GameObject(
            "Icon",
            typeof(RectTransform),
            typeof(Image)
        );

        iconObject.transform.SetParent(
            dragObject.transform,
            false
        );

        RectTransform iconRect =
            iconObject.GetComponent<RectTransform>();

        iconRect.anchorMin = Vector2.zero;
        iconRect.anchorMax = Vector2.one;

        iconRect.offsetMin = Vector2.zero;
        iconRect.offsetMax = Vector2.zero;

        Image image =
            iconObject.GetComponent<Image>();

        image.sprite = sprite;
        image.preserveAspect = true;
        image.raycastTarget = false;

        if (amount > 1)
            CreateAmountText(amount);

        SourceSlot.SetDraggingVisual(true);

        UpdateDragPosition(screenPosition);

        return true;
    }

    // ==============================
    // AMOUNT TEXT
    // ==============================

    private void CreateAmountText(int amount)
    {
        GameObject textObject = new GameObject(
            "Amount",
            typeof(RectTransform),
            typeof(TextMeshProUGUI)
        );

        textObject.transform.SetParent(
            dragObject.transform,
            false
        );

        RectTransform rect =
            textObject.GetComponent<RectTransform>();

        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;

        rect.offsetMin = new Vector2(3, 3);
        rect.offsetMax = new Vector2(-3, -3);

        TextMeshProUGUI text =
            textObject.GetComponent<TextMeshProUGUI>();

        text.text = amount.ToString();
        text.fontSize = 14;
        text.fontStyle = FontStyles.Bold;
        text.color = Color.white;

        text.alignment =
            TextAlignmentOptions.BottomRight;

        text.raycastTarget = false;
    }

    // ==============================
    // UPDATE POSITION
    // ==============================

    public void UpdateDragPosition(
        Vector2 screenPosition)
    {
        if (dragRect == null || canvas == null)
            return;

        RectTransform canvasRect =
            canvas.transform as RectTransform;

        Camera eventCamera =
            canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null
                : canvas.worldCamera;

        if (RectTransformUtility
            .ScreenPointToLocalPointInRectangle(
                canvasRect,
                screenPosition,
                eventCamera,
                out Vector2 localPosition))
        {
            dragRect.localPosition = localPosition;
        }
    }

    // ==============================
    // END DRAG
    // ==============================

    public void EndDrag(PointerEventData eventData)
{
    if (!CanInteractWithInventory() ||
        SourceSlot == null ||
        eventData == null ||
        PauseMenu.IsPaused)
    {
        CancelDrag();
        return;
    }

    if (!inventoryUI.IsValidStorageSlot(SourceSlot) ||
        !SourceSlot.SlotData.Equals(sourceData))
    {
        CancelDrag();
        return;
    }

    GameObject hitObject =
        eventData.pointerCurrentRaycast.gameObject;

    InventorySlotUI targetSlot = null;

    if (hitObject != null)
    {
        targetSlot =
            hitObject.GetComponentInParent<InventorySlotUI>();
    }

    // Released over backpack or hotbar slot.

    if (targetSlot != null)
    {
        if (targetSlot == SourceSlot ||
            !inventoryUI.IsValidStorageSlot(targetSlot))
        {
            CancelDrag();
            return;
        }

        if (isSplitDrag)
        {
            TrySplitToSlot(targetSlot);
        }
        else
        {
            TryMoveToSlot(targetSlot);
        }

        CancelDrag();
        return;
    }

    // Released outside all inventory panels.

    if (IsOutsideInventory(eventData.position) &&
        !IsBlockingUI(hitObject))
    {
        TryDropToWorld(eventData.position);
    }

    CancelDrag();
}

    // ==============================
    // CHECK INVENTORY BOUNDS
    // ==============================

    private bool IsOutsideInventory(
    Vector2 screenPosition)
{
    if (!CanInteractWithInventory() ||
        inventoryPanel == null ||
        canvas == null ||
        !inventoryPanel.gameObject.activeInHierarchy)
        return false;

    Camera eventCamera =
        canvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : canvas.worldCamera;

    bool insideInventory =
        RectTransformUtility.RectangleContainsScreenPoint(
            inventoryPanel,
            screenPosition,
            eventCamera
        );

    if (insideInventory)
        return false;

    if (hotbarUI != null &&
        hotbarUI.PanelRect != null &&
        hotbarUI.PanelRect.gameObject.activeInHierarchy)
    {
        bool insideHotbar =
            RectTransformUtility.RectangleContainsScreenPoint(
                hotbarUI.PanelRect,
                screenPosition,
                eventCamera
            );

        if (insideHotbar)
            return false;
    }

    return true;
}

    // ==============================
    // CHECK OTHER UI
    // ==============================

    private bool IsBlockingUI(GameObject hitObject)
    {
        if (hitObject == null)
            return false;

        return hitObject.GetComponentInParent<Canvas>() != null;
    }

    // ==============================
    // DROP ITEM INTO WORLD
    // ==============================

    private void TryDropToWorld(
        Vector2 screenPosition)
    {
        if (!CanInteractWithInventory())
    return;
        if (SourceSlot == null ||
            SourceSlot.IsEmpty ||
            PauseMenu.IsPaused)
            return;

        if (!SourceSlot.SlotData.Equals(sourceData))
            return;

        PlayerInventory inventory =
            GetLocalInventory();

        if (inventory == null)
            return;

        int sourceIndex =
            SourceSlot.SlotIndex;

        if (sourceIndex < 0 ||
            sourceIndex >= inventory.GetSyncedCapacity())
            return;

        if (!inventory.GetSyncedSlot(sourceIndex)
            .Equals(sourceData))
            return;

        if (!TryGetWorldPosition(
            screenPosition,
            out Vector2 worldPosition))
            return;

        // SHIFT + DRAG:
        // Open amount selection.

        if (isSplitDrag)
        {
            if (sourceData.Amount <= 1)
                return;

            if (SplitStackUI.Instance == null ||
                SplitStackUI.Instance.IsOpen)
                return;

            SplitStackUI.Instance.OpenDrop(
                SourceSlot,
                worldPosition
            );

            return;
        }

        // NORMAL DRAG:
        // Drop entire stack.

        inventory.RequestDropItemRpc(
            sourceIndex,
            sourceData.Amount,
            worldPosition,
            sourceData
        );
    }

    // ==============================
    // SCREEN TO WORLD POSITION
    // ==============================

    private bool TryGetWorldPosition(
        Vector2 screenPosition,
        out Vector2 worldPosition)
    {
        worldPosition = Vector2.zero;

        Camera worldCamera = Camera.main;

        if (worldCamera == null)
        {
            Debug.LogWarning(
                "[InventoryDrag] Main Camera not found!"
            );

            return false;
        }

        if (!worldCamera.pixelRect.Contains(screenPosition))
            return false;

        Ray ray = worldCamera.ScreenPointToRay(
            screenPosition
        );

        Plane worldPlane = new Plane(
            Vector3.forward,
            Vector3.zero
        );

        if (!worldPlane.Raycast(
            ray,
            out float distance))
            return false;

        Vector3 position =
            ray.GetPoint(distance);

        worldPosition = new Vector2(
            position.x,
            position.y
        );

        return
            !float.IsNaN(worldPosition.x) &&
            !float.IsNaN(worldPosition.y) &&
            !float.IsInfinity(worldPosition.x) &&
            !float.IsInfinity(worldPosition.y);
    }

    // ==============================
    // LOCAL PLAYER INVENTORY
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
            !inventory.IsSpawned ||
            !inventory.IsOwner)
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
    // SPLIT STACK
    // ==============================

    private void TrySplitToSlot(
        InventorySlotUI targetSlot)
    {
        if (SourceSlot == null ||
            targetSlot == null)
            return;

        if (!targetSlot.IsEmpty)
            return;

        if (sourceData.Amount <= 1)
            return;

        if (SplitStackUI.Instance == null ||
            SplitStackUI.Instance.IsOpen)
            return;

        SplitStackUI.Instance.Open(
            SourceSlot,
            targetSlot
        );
    }

    // ==============================
    // MOVE ITEM
    // ==============================

    private void TryMoveToSlot(
        InventorySlotUI targetSlot)
    {
        if (SourceSlot == null ||
            targetSlot == null)
            return;

        if (SourceSlot.GetComponent<EquipmentSlotUI>() != null ||
            targetSlot.GetComponent<EquipmentSlotUI>() != null)
            return;

        if (!SourceSlot.SlotData.Equals(sourceData))
            return;

        PlayerInventory inventory =
            GetLocalInventory();

        if (inventory == null)
            return;

        int sourceIndex = SourceSlot.SlotIndex;
        int targetIndex = targetSlot.SlotIndex;

        int capacity =
            inventory.GetSyncedCapacity();

        if (sourceIndex < 0 ||
            sourceIndex >= capacity ||
            targetIndex < 0 ||
            targetIndex >= capacity)
            return;

        if (sourceIndex == targetIndex)
            return;

        inventory.RequestMoveItemRpc(
            sourceIndex,
            targetIndex,
            sourceData,
            targetSlot.SlotData
        );
    }

    // ==============================
    // CANCEL DRAG
    // ==============================

    public void CancelDrag()
    {
        if (SourceSlot != null)
        {
            SourceSlot.SetDraggingVisual(false);
        }

        SourceSlot = null;
        sourceData = default;
        isSplitDrag = false;

        if (dragObject != null)
        {
            dragObject.SetActive(false);
            Destroy(dragObject);
        }

        dragObject = null;
        dragRect = null;
    }

    private void OnDisable()
    {
        CancelDrag();
    }

    private void OnDestroy()
    {
        CancelDrag();

        if (Instance == this)
            Instance = null;
    }
}