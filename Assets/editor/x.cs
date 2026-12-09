using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using TMPro;

public static class InventoryHierarchyGenerator
{
    private static readonly Color PanelColor =
        new Color32(23, 27, 35, 250);

    private static readonly Color SectionColor =
        new Color32(32, 37, 47, 255);

    private static readonly Color ButtonColor =
        new Color32(52, 60, 72, 255);

    private static readonly Color GoldColor =
        new Color32(229, 201, 146, 255);

    [MenuItem("Tools/Inventory/Generate Inventory UI")]
    public static void Generate()
    {
        if (GameObject.Find("InventoryCanvas") != null)
        {
            EditorUtility.DisplayDialog(
                "Inventory Generator",
                "InventoryCanvas already exists!",
                "OK"
            );

            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();

        // ==============================
        // CANVAS
        // ==============================

        GameObject canvasObject = new GameObject(
            "InventoryCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster)
        );

        Undo.RegisterCreatedObjectUndo(
            canvasObject,
            "Create Inventory Canvas"
        );

        Canvas canvas = canvasObject.GetComponent<Canvas>();

        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;

        CanvasScaler scaler =
            canvasObject.GetComponent<CanvasScaler>();

        scaler.uiScaleMode =
            CanvasScaler.ScaleMode.ScaleWithScreenSize;

        scaler.referenceResolution =
            new Vector2(1920, 1080);

        scaler.screenMatchMode =
            CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

        scaler.matchWidthOrHeight = 0.5f;

        // ==============================
        // MAIN PANEL
        // ==============================

        GameObject inventoryPanel = CreatePanel(
            "InventoryPanel",
            canvasObject.transform,
            new Vector2(1100, 650),
            Vector2.zero,
            PanelColor
        );

        CreateText(
            "Title",
            inventoryPanel.transform,
            "INVENTORY",
            32,
            GoldColor,
            new Vector2(400, 50),
            new Vector2(-320, 290),
            TextAlignmentOptions.Left
        );

        Button closeButton = CreateButton(
            "CloseButton",
            inventoryPanel.transform,
            "X",
            new Vector2(48, 40),
            new Vector2(504, 289)
        );

        CreatePanel(
            "HeaderDivider",
            inventoryPanel.transform,
            new Vector2(1060, 2),
            new Vector2(0, 255),
            ButtonColor
        );

        // ==============================
        // EQUIPMENT PANEL
        // ==============================

        GameObject equipmentPanel = CreatePanel(
            "EquipmentPanel",
            inventoryPanel.transform,
            new Vector2(350, 540),
            new Vector2(-355, -35),
            SectionColor
        );

        CreateText(
            "EquipmentTitle",
            equipmentPanel.transform,
            "EQUIPMENT",
            26,
            GoldColor,
            new Vector2(300, 40),
            new Vector2(0, 240),
            TextAlignmentOptions.Center
        );

        GameObject equipmentSlots = CreateUIObject(
            "EquipmentSlots",
            equipmentPanel.transform,
            new Vector2(250, 440),
            new Vector2(0, -10)
        );

        GridLayoutGroup equipmentGrid =
            equipmentSlots.AddComponent<GridLayoutGroup>();

        equipmentGrid.cellSize = new Vector2(96, 96);
        equipmentGrid.spacing = new Vector2(12, 12);

        equipmentGrid.constraint =
            GridLayoutGroup.Constraint.FixedColumnCount;

        equipmentGrid.constraintCount = 2;

        equipmentGrid.childAlignment =
            TextAnchor.UpperCenter;

        // ==============================
        // BACKPACK PANEL
        // ==============================

        GameObject backpackPanel = CreatePanel(
            "BackpackPanel",
            inventoryPanel.transform,
            new Vector2(690, 540),
            new Vector2(185, -35),
            SectionColor
        );

        CreateText(
            "BackpackTitle",
            backpackPanel.transform,
            "BACKPACK",
            26,
            GoldColor,
            new Vector2(300, 40),
            new Vector2(-175, 240),
            TextAlignmentOptions.Left
        );

        CreateText(
            "CapacityText",
            backpackPanel.transform,
            "0/20",
            24,
            Color.white,
            new Vector2(120, 40),
            new Vector2(260, 240),
            TextAlignmentOptions.Right
        );

        // ==============================
        // SCROLL VIEW
        // ==============================

        GameObject scrollObject = CreatePanel(
            "BackpackScrollView",
            backpackPanel.transform,
            new Vector2(620, 420),
            Vector2.zero,
            PanelColor
        );

        ScrollRect scrollRect =
            scrollObject.AddComponent<ScrollRect>();

        scrollRect.horizontal = false;
        scrollRect.vertical = true;

        scrollRect.movementType =
            ScrollRect.MovementType.Clamped;

        scrollRect.scrollSensitivity = 30f;

        // Viewport

        GameObject viewport = CreateUIObject(
            "Viewport",
            scrollObject.transform,
            Vector2.zero,
            Vector2.zero
        );

        RectTransform viewportRect =
            viewport.GetComponent<RectTransform>();

        viewportRect.anchorMin = Vector2.zero;
        viewportRect.anchorMax = Vector2.one;

        viewportRect.offsetMin = new Vector2(5, 5);
        viewportRect.offsetMax = new Vector2(-5, -5);

        viewport.AddComponent<RectMask2D>();

        // Content

        GameObject content = CreateUIObject(
            "Content",
            viewport.transform,
            Vector2.zero,
            Vector2.zero
        );

        RectTransform contentRect =
            content.GetComponent<RectTransform>();

        contentRect.anchorMin = new Vector2(0, 1);
        contentRect.anchorMax = new Vector2(1, 1);
        contentRect.pivot = new Vector2(0.5f, 1);

        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = Vector2.zero;

        GridLayoutGroup backpackGrid =
            content.AddComponent<GridLayoutGroup>();

        backpackGrid.cellSize = new Vector2(96, 96);
        backpackGrid.spacing = new Vector2(12, 8);

        backpackGrid.padding =
            new RectOffset(5, 5, 5, 5);

        backpackGrid.constraint =
            GridLayoutGroup.Constraint.FixedColumnCount;

        backpackGrid.constraintCount = 5;

        backpackGrid.childAlignment =
            TextAnchor.UpperCenter;

        ContentSizeFitter fitter =
            content.AddComponent<ContentSizeFitter>();

        fitter.horizontalFit =
            ContentSizeFitter.FitMode.Unconstrained;

        fitter.verticalFit =
            ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.viewport = viewportRect;
        scrollRect.content = contentRect;

        // ==============================
        // SORT BUTTON
        // ==============================

        CreateButton(
            "SortButton",
            backpackPanel.transform,
            "SORT",
            new Vector2(125, 38),
            new Vector2(260, -234)
        );

        // ==============================
        // INVENTORY UI SCRIPT
        // ==============================

        InventoryUI inventoryUI =
            canvasObject.AddComponent<InventoryUI>();

        SerializedObject serializedUI =
            new SerializedObject(inventoryUI);

        SerializedProperty panelProperty =
            serializedUI.FindProperty("inventoryPanel");

        if (panelProperty != null)
        {
            panelProperty.objectReferenceValue =
                inventoryPanel;

            serializedUI.ApplyModifiedProperties();
        }

        UnityEventTools.AddPersistentListener(
            closeButton.onClick,
            inventoryUI.CloseInventory
        );

        // ==============================
        // EVENT SYSTEM
        // ==============================

        if (Object.FindFirstObjectByType<EventSystem>(
            FindObjectsInactive.Include) == null)
        {
            GameObject eventSystem = new GameObject(
                "EventSystem",
                typeof(EventSystem),
                typeof(InputSystemUIInputModule)
            );

            Undo.RegisterCreatedObjectUndo(
                eventSystem,
                "Create EventSystem"
            );
        }

        // ==============================
        // FINISH
        // ==============================

        inventoryPanel.SetActive(false);

        Selection.activeGameObject = canvasObject;

        EditorSceneManager.MarkSceneDirty(
            canvasObject.scene
        );

        Undo.CollapseUndoOperations(undoGroup);

        Debug.Log(
            "[Inventory Generator] " +
            "Inventory UI successfully generated!"
        );

        EditorUtility.DisplayDialog(
            "Inventory Generator",
            "Inventory UI successfully generated!",
            "OK"
        );
    }

    // ==============================
    // CREATE UI OBJECT
    // ==============================

    private static GameObject CreateUIObject(
        string name,
        Transform parent,
        Vector2 size,
        Vector2 position)
    {
        GameObject obj = new GameObject(
            name,
            typeof(RectTransform)
        );

        obj.transform.SetParent(parent, false);

        RectTransform rect =
            obj.GetComponent<RectTransform>();

        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);

        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        rect.localScale = Vector3.one;

        return obj;
    }

    // ==============================
    // CREATE PANEL
    // ==============================

    private static GameObject CreatePanel(
        string name,
        Transform parent,
        Vector2 size,
        Vector2 position,
        Color color)
    {
        GameObject obj = CreateUIObject(
            name,
            parent,
            size,
            position
        );

        Image image = obj.AddComponent<Image>();

        image.color = color;

        return obj;
    }

    // ==============================
    // CREATE TEXT
    // ==============================

    private static TextMeshProUGUI CreateText(
        string name,
        Transform parent,
        string text,
        float fontSize,
        Color color,
        Vector2 size,
        Vector2 position,
        TextAlignmentOptions alignment)
    {
        GameObject obj = CreateUIObject(
            name,
            parent,
            size,
            position
        );

        TextMeshProUGUI tmp =
            obj.AddComponent<TextMeshProUGUI>();

        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;

        return tmp;
    }

    // ==============================
    // CREATE BUTTON
    // ==============================

    private static Button CreateButton(
        string name,
        Transform parent,
        string text,
        Vector2 size,
        Vector2 position)
    {
        GameObject obj = CreatePanel(
            name,
            parent,
            size,
            position,
            ButtonColor
        );

        Button button = obj.AddComponent<Button>();

        button.targetGraphic =
            obj.GetComponent<Image>();

        ColorBlock colors = button.colors;

        colors.normalColor = Color.white;

        colors.highlightedColor =
            new Color32(210, 210, 210, 255);

        colors.pressedColor =
            new Color32(160, 160, 160, 255);

        button.colors = colors;

        CreateText(
            "Text",
            obj.transform,
            text,
            22,
            Color.white,
            size,
            Vector2.zero,
            TextAlignmentOptions.Center
        );

        return button;
    }
}