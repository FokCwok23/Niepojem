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
    [SerializeField] private RectTransform equipmentPanel;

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

    public EquipmentSlotUI SourceEquipmentSlot
    {
        get;
        private set;
    }

    public bool IsDragging =>
        SourceSlot != null ||
        SourceEquipmentSlot != null;

    private void Awake()
    {
        Instance = this;

        inventoryUI = GetComponent<InventoryUI>();
        hotbarUI = GetComponent<HotbarUI>();

        canvas = GetComponentInParent<Canvas>();

        if (canvas != null)
            canvas = canvas.rootCanvas;
    }

    private bool CanInteractWithInventory()
    {
        return inventoryUI != null &&
               inventoryUI.CanInteract;
    }

    private bool CanBeginDrag()
    {
        return CanInteractWithInventory() &&
               canvas != null &&
               !PauseMenu.IsPaused &&
               (SplitStackUI.Instance == null ||
                !SplitStackUI.Instance.IsOpen);
    }

    private void Update()
    {
        if (IsDragging &&
            (!CanInteractWithInventory() ||
             PauseMenu.IsPaused))
        {
            CancelDrag();
        }
    }

    // ==============================
    // INVENTORY DRAG
    // ==============================

    public bool BeginDrag(
        InventorySlotUI source,
        Sprite sprite,
        int amount,
        Vector2 screenPosition,
        bool splitDrag = false)
    {
        if (!CanBeginDrag() ||
            source == null ||
            sprite == null ||
            source.IsEmpty ||
            !inventoryUI.IsValidStorageSlot(source))
            return false;

        if (splitDrag && amount <= 1)
            return false;

        CancelDrag();

        SourceSlot = source;
        sourceData = source.SlotData;
        isSplitDrag = splitDrag;

        CreateDragVisual(sprite, amount);

        SourceSlot.SetDraggingVisual(true);

        UpdateDragPosition(screenPosition);

        return true;
    }

    // ==============================
    // EQUIPMENT DRAG
    // ==============================

    public bool BeginDrag(
        EquipmentSlotUI source,
        Sprite sprite,
        Vector2 screenPosition)
    {
        if (!CanBeginDrag() ||
            source == null ||
            source.IsEmpty ||
            sprite == null ||
            source.EquipmentUI == null ||
            !source.EquipmentUI.CanInteract ||
            !source.EquipmentUI
                .IsValidEquipmentSlot(source))
            return false;

        CancelDrag();

        SourceEquipmentSlot = source;
        sourceData = source.SlotData;
        isSplitDrag = false;

        CreateDragVisual(sprite, 1);

        source.SetDraggingVisual(true);

        UpdateDragPosition(screenPosition);

        return true;
    }

    // ==============================
    // DRAG VISUAL
    // ==============================

    private void CreateDragVisual(
        Sprite sprite,
        int amount)
    {
        if (ItemTooltipUI.Instance != null)
            ItemTooltipUI.Instance.Hide();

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

        dragRect.anchorMin =
            new Vector2(0.5f, 0.5f);

        dragRect.anchorMax =
            new Vector2(0.5f, 0.5f);

        dragRect.pivot =
            new Vector2(0.5f, 0.5f);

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
    }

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
            canvas.renderMode ==
            RenderMode.ScreenSpaceOverlay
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
            !IsDragging ||
            eventData == null ||
            PauseMenu.IsPaused)
        {
            CancelDrag();
            return;
        }

        try
        {
            if (!ValidateSource())
                return;

            GameObject hitObject =
                eventData.pointerCurrentRaycast.gameObject;

            InventorySlotUI targetInventory = null;

            EquipmentSlotUI targetEquipment = null;

            if (hitObject != null)
            {
                targetEquipment =
                    hitObject.GetComponentInParent<
                        EquipmentSlotUI>();

                targetInventory =
                    hitObject.GetComponentInParent<
                        InventorySlotUI>();
            }

            // Equipment -> Equipment

            if (SourceEquipmentSlot != null &&
                targetEquipment != null)
            {
                if (SourceEquipmentSlot != targetEquipment &&
                    SourceEquipmentSlot.EquipmentUI ==
                    targetEquipment.EquipmentUI)
                {
                    SourceEquipmentSlot.EquipmentUI.TrySwap(
                        SourceEquipmentSlot,
                        targetEquipment
                    );
                }

                return;
            }

            // Inventory -> Equipment

            if (SourceSlot != null &&
                targetEquipment != null)
            {
                if (!isSplitDrag &&
                    targetEquipment.EquipmentUI != null)
                {
                    targetEquipment.EquipmentUI.TryTransfer(
                        SourceSlot,
                        targetEquipment
                    );
                }

                return;
            }

            // Equipment -> Inventory

            if (SourceEquipmentSlot != null &&
                targetInventory != null)
            {
                SourceEquipmentSlot.EquipmentUI.TryTransfer(
                    targetInventory,
                    SourceEquipmentSlot
                );

                return;
            }

            // Inventory -> Inventory

            if (SourceSlot != null &&
                targetInventory != null)
            {
                if (SourceSlot == targetInventory ||
                    !inventoryUI.IsValidStorageSlot(
                        targetInventory))
                    return;

                if (isSplitDrag)
                    TrySplitToSlot(targetInventory);
                else
                    TryMoveToSlot(targetInventory);

                return;
            }

            // Inventory -> World

            if (SourceSlot != null &&
                IsOutsideInventory(eventData.position) &&
                !IsBlockingUI(hitObject))
            {
                TryDropToWorld(eventData.position);
            }

            // Equipment cannot be dropped directly
            // into the world.
        }
        finally
        {
            CancelDrag();
        }
    }

    private bool ValidateSource()
    {
        if (SourceSlot != null)
        {
            if (!inventoryUI.IsValidStorageSlot(SourceSlot) ||
                !SourceSlot.SlotData.Equals(sourceData))
                return false;

            PlayerInventory inventory =
                GetLocalInventory();

            if (inventory == null ||
                SourceSlot.SlotIndex < 0 ||
                SourceSlot.SlotIndex >=
                    inventory.GetSyncedCapacity())
                return false;

            return inventory.GetSyncedSlot(
                SourceSlot.SlotIndex
            ).Equals(sourceData);
        }

        if (SourceEquipmentSlot != null)
        {
            EquipmentUI equipmentUI =
                SourceEquipmentSlot.EquipmentUI;

            if (equipmentUI == null ||
                !equipmentUI.CanInteract ||
                !equipmentUI.IsValidEquipmentSlot(
                    SourceEquipmentSlot) ||
                !SourceEquipmentSlot.SlotData.Equals(
                    sourceData))
                return false;

            return equipmentUI.PlayerEquipment
                .GetSyncedSlot(
                    SourceEquipmentSlot.SlotType
                ).Equals(sourceData);
        }

        return false;
    }

    // ==============================
    // INVENTORY BOUNDS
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
            canvas.renderMode ==
            RenderMode.ScreenSpaceOverlay
                ? null
                : canvas.worldCamera;

        if (ContainsPoint(
            inventoryPanel,
            screenPosition,
            eventCamera))
            return false;

        if (ContainsPoint(
            equipmentPanel,
            screenPosition,
            eventCamera))
            return false;

        if (hotbarUI != null &&
            ContainsPoint(
                hotbarUI.PanelRect,
                screenPosition,
                eventCamera))
            return false;

        return true;
    }

    private bool ContainsPoint(
        RectTransform panel,
        Vector2 position,
        Camera eventCamera)
    {
        return panel != null &&
               panel.gameObject.activeInHierarchy &&
               RectTransformUtility
                   .RectangleContainsScreenPoint(
                       panel,
                       position,
                       eventCamera
                   );
    }

    private bool IsBlockingUI(GameObject hitObject)
    {
        return hitObject != null &&
               hitObject.GetComponentInParent<Canvas>()
                   != null;
    }

    // ==============================
    // DROP TO WORLD
    // ==============================

    private void TryDropToWorld(
        Vector2 screenPosition)
    {
        if (!CanInteractWithInventory() ||
            SourceSlot == null ||
            SourceSlot.IsEmpty ||
            !ValidateSource())
            return;

        PlayerInventory inventory =
            GetLocalInventory();

        if (inventory == null)
            return;

        if (!TryGetWorldPosition(
            screenPosition,
            out Vector2 worldPosition))
            return;

        if (isSplitDrag)
        {
            if (sourceData.Amount <= 1 ||
                SplitStackUI.Instance == null ||
                SplitStackUI.Instance.IsOpen)
                return;

            SplitStackUI.Instance.OpenDrop(
                SourceSlot,
                worldPosition
            );

            return;
        }

        inventory.RequestDropItemRpc(
            SourceSlot.SlotIndex,
            sourceData.Amount,
            worldPosition,
            sourceData
        );
    }

    private bool TryGetWorldPosition(
        Vector2 screenPosition,
        out Vector2 worldPosition)
    {
        worldPosition = Vector2.zero;

        Camera worldCamera = Camera.main;

        if (worldCamera == null ||
            !worldCamera.pixelRect.Contains(screenPosition))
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

        Vector3 position = ray.GetPoint(distance);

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
    // LOCAL INVENTORY
    // ==============================

    private PlayerInventory GetLocalInventory()
    {
        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsClient ||
            !manager.IsListening ||
            manager.ShutdownInProgress)
            return null;

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null || !player.IsSpawned)
            return null;

        PlayerInventory inventory =
            player.GetComponent<PlayerInventory>();

        if (inventory == null ||
            !inventory.IsSpawned ||
            !inventory.IsOwner ||
            !inventory.IsInventoryLoaded.Value)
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
            targetSlot == null ||
            !targetSlot.IsEmpty ||
            sourceData.Amount <= 1 ||
            SplitStackUI.Instance == null ||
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
            targetSlot == null ||
            !ValidateSource())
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
            targetIndex >= capacity ||
            sourceIndex == targetIndex)
            return;

        if (!inventory.GetSyncedSlot(targetIndex)
            .Equals(targetSlot.SlotData))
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
            SourceSlot.SetDraggingVisual(false);

        if (SourceEquipmentSlot != null)
            SourceEquipmentSlot.SetDraggingVisual(false);

        SourceSlot = null;
        SourceEquipmentSlot = null;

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