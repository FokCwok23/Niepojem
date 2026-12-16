using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

public static class UpgradeUIGenerator
{
    private static readonly Color PanelColor =
        new Color32(25, 28, 37, 255);

    private static readonly Color SectionColor =
        new Color32(34, 38, 48, 255);

    private static readonly Color GoldColor =
        new Color32(229, 197, 139, 255);

    private static readonly Color ButtonColor =
        new Color32(105, 82, 49, 255);

    private static readonly Color TextColor =
        new Color32(230, 230, 235, 255);

    [MenuItem("Tools/Crafting/Generate Upgrade UI")]
    public static void Generate()
    {
        Canvas canvas = GetOrCreateCanvas();

        Transform existing =
            canvas.transform.Find("UpgradeUI");

        if (existing != null)
        {
            bool replace =
                EditorUtility.DisplayDialog(
                    "Upgrade UI",
                    "Upgrade UI already exists. Replace it?",
                    "Replace",
                    "Cancel"
                );

            if (!replace)
                return;

            Undo.DestroyObjectImmediate(
                existing.gameObject
            );
        }

        GameObject root =
            CreateObject(
                "UpgradeUI",
                canvas.transform
            );

        Stretch(
            root.GetComponent<RectTransform>()
        );

        UpgradeUI ui =
            root.AddComponent<UpgradeUI>();

        root.AddComponent<UpgradeInteraction>();

        // ==============================
        // MAIN PANEL
        // ==============================

        GameObject panel =
            CreateImage(
                "UpgradePanel",
                root.transform,
                Vector2.zero,
                new Vector2(1060, 760),
                PanelColor
            );

        panel.GetComponent<Image>()
            .raycastTarget = true;

        Outline outline =
            panel.AddComponent<Outline>();

        outline.effectColor =
            new Color32(150, 115, 65, 255);

        outline.effectDistance =
            new Vector2(2f, -2f);

        ui.panel = panel;

        // ==============================
        // HEADER
        // ==============================

        CreateText(
            "Title",
            panel.transform,
            "EQUIPMENT UPGRADE",
            new Vector2(-40, 335),
            new Vector2(850, 48),
            32,
            GoldColor
        );

        ui.closeButton =
            CreateButton(
                "CloseButton",
                panel.transform,
                "X",
                new Vector2(490, 335),
                new Vector2(45, 45),
                new Color32(100, 45, 45, 255)
            );

        ui.stationLevelText =
            CreateText(
                "StationLevel",
                panel.transform,
                "Station Level I",
                new Vector2(0, 290),
                new Vector2(600, 32),
                21,
                GoldColor
            );

        CreateImage(
            "HeaderDivider",
            panel.transform,
            new Vector2(0, 262),
            new Vector2(1010, 2),
            GoldColor
        );

        // ==============================
        // LEFT EQUIPMENT SECTION
        // ==============================

        GameObject leftSection =
            CreateImage(
                "EquipmentSection",
                panel.transform,
                new Vector2(-295, -30),
                new Vector2(430, 550),
                SectionColor
            );

        CreateText(
            "EquipmentTitle",
            leftSection.transform,
            "EQUIPMENT",
            new Vector2(0, 245),
            new Vector2(400, 40),
            24,
            GoldColor
        );

        ui.equipmentContainer =
            CreateScrollView(
                "EquipmentScroll",
                leftSection.transform,
                new Vector2(0, -20),
                new Vector2(400, 470),
                6f
            );

        // ==============================
        // RIGHT DETAILS SECTION
        // ==============================

        GameObject rightSection =
            CreateImage(
                "DetailsSection",
                panel.transform,
                new Vector2(225, -30),
                new Vector2(570, 550),
                SectionColor
            );

        ui.itemNameText =
            CreateText(
                "ItemName",
                rightSection.transform,
                "Select equipment",
                new Vector2(0, 242),
                new Vector2(540, 40),
                28,
                TextColor
            );

        ui.locationText =
            CreateText(
                "ItemLocation",
                rightSection.transform,
                "Inventory",
                new Vector2(0, 208),
                new Vector2(540, 30),
                18,
                new Color32(160, 165, 175, 255)
            );

        // ==============================
        // UPGRADE LEVEL PREVIEW
        // ==============================

        GameObject currentBox =
            CreateImage(
                "CurrentLevelBox",
                rightSection.transform,
                new Vector2(-105, 140),
                new Vector2(115, 90),
                PanelColor
            );

        GameObject nextBox =
            CreateImage(
                "NextLevelBox",
                rightSection.transform,
                new Vector2(105, 140),
                new Vector2(115, 90),
                PanelColor
            );

        AddOutline(currentBox, GoldColor);
        AddOutline(nextBox, GoldColor);

        ui.currentLevelText =
            CreateText(
                "CurrentLevel",
                currentBox.transform,
                "+0",
                Vector2.zero,
                new Vector2(105, 80),
                38,
                TextColor
            );

        ui.nextLevelText =
            CreateText(
                "NextLevel",
                nextBox.transform,
                "+1",
                Vector2.zero,
                new Vector2(105, 80),
                38,
                new Color32(130, 215, 145, 255)
            );

        CreateText(
            "Arrow",
            rightSection.transform,
            "→",
            new Vector2(0, 140),
            new Vector2(70, 60),
            38,
            GoldColor
        );

        ui.multiplierText =
            CreateText(
                "Multiplier",
                rightSection.transform,
                "Upgrade multiplier: x1.0 → x1.1",
                new Vector2(0, 75),
                new Vector2(540, 32),
                20,
                TextColor
            );

        // ==============================
        // MATERIALS
        // ==============================

        CreateText(
            "MaterialsTitle",
            rightSection.transform,
            "REQUIRED MATERIALS",
            new Vector2(0, 35),
            new Vector2(540, 32),
            22,
            GoldColor
        );

        ui.ingredientContainer =
            CreateScrollView(
                "IngredientScroll",
                rightSection.transform,
                new Vector2(0, -48),
                new Vector2(510, 120),
                4f
            );

        // ==============================
        // CHANCES
        // ==============================

        ui.successText =
            CreateText(
                "SuccessChance",
                rightSection.transform,
                "Success: 100%",
                new Vector2(0, -125),
                new Vector2(510, 28),
                21,
                new Color32(130, 215, 145, 255)
            );

        ui.failureText =
            CreateText(
                "FailureChance",
                rightSection.transform,
                "Failure: 0%",
                new Vector2(0, -155),
                new Vector2(510, 28),
                21,
                new Color32(230, 190, 100, 255)
            );

        ui.downgradeText =
            CreateText(
                "DowngradeChance",
                rightSection.transform,
                "Downgrade: 0%",
                new Vector2(0, -185),
                new Vector2(510, 28),
                21,
                new Color32(235, 105, 105, 255)
            );

        // ==============================
        // UPGRADE BUTTON
        // ==============================

        ui.upgradeButton =
            CreateButton(
                "UpgradeButton",
                rightSection.transform,
                "UPGRADE",
                new Vector2(0, -235),
                new Vector2(510, 50),
                ButtonColor
            );

        ui.upgradeButton.interactable = false;

        // ==============================
        // FOOTER
        // ==============================

        ui.statusText =
            CreateText(
                "StatusText",
                panel.transform,
                "",
                new Vector2(0, -325),
                new Vector2(1000, 34),
                21,
                TextColor
            );

        CreateText(
            "WarningText",
            panel.transform,
            "Materials are consumed on every completed attempt.",
            new Vector2(0, -355),
            new Vector2(1000, 25),
            16,
            new Color32(160, 165, 175, 255)
        );

        EnsureEventSystem();

        EditorUtility.SetDirty(ui);

        EditorSceneManager.MarkSceneDirty(
            root.scene
        );

        Undo.RegisterCreatedObjectUndo(
            root,
            "Generate Upgrade UI"
        );

        Selection.activeGameObject = root;

        Debug.Log(
            "[Upgrade UI] Generated successfully."
        );
    }

    // ==============================
    // CANVAS
    // ==============================

    private static Canvas GetOrCreateCanvas()
    {
        Canvas[] canvases =
            Object.FindObjectsByType<Canvas>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        foreach (Canvas canvas in canvases)
        {
            if (canvas.gameObject.name ==
                "CraftingCanvas" &&
                canvas.isRootCanvas)
            {
                return canvas;
            }
        }

        GameObject obj =
            new GameObject(
                "CraftingCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster)
            );

        Canvas newCanvas =
            obj.GetComponent<Canvas>();

        newCanvas.renderMode =
            RenderMode.ScreenSpaceOverlay;

        newCanvas.sortingOrder = 20;

        CanvasScaler scaler =
            obj.GetComponent<CanvasScaler>();

        scaler.uiScaleMode =
            CanvasScaler.ScaleMode.ScaleWithScreenSize;

        scaler.referenceResolution =
            new Vector2(1920, 1080);

        scaler.matchWidthOrHeight = 0.5f;

        Undo.RegisterCreatedObjectUndo(
            obj,
            "Create Crafting Canvas"
        );

        return newCanvas;
    }

    // ==============================
    // OBJECT CREATION
    // ==============================

    private static GameObject CreateObject(
        string objectName,
        Transform parent)
    {
        GameObject obj =
            new GameObject(
                objectName,
                typeof(RectTransform)
            );

        obj.transform.SetParent(parent, false);

        int uiLayer =
            LayerMask.NameToLayer("UI");

        if (uiLayer >= 0)
            obj.layer = uiLayer;

        return obj;
    }

    private static void SetRect(
        RectTransform rect,
        Vector2 position,
        Vector2 size)
    {
        rect.anchorMin =
            new Vector2(0.5f, 0.5f);

        rect.anchorMax =
            new Vector2(0.5f, 0.5f);

        rect.pivot =
            new Vector2(0.5f, 0.5f);

        rect.anchoredPosition = position;

        rect.sizeDelta = size;
    }

    private static void Stretch(
        RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;

        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static GameObject CreateImage(
        string objectName,
        Transform parent,
        Vector2 position,
        Vector2 size,
        Color color)
    {
        GameObject obj =
            CreateObject(
                objectName,
                parent
            );

        SetRect(
            obj.GetComponent<RectTransform>(),
            position,
            size
        );

        Image image =
            obj.AddComponent<Image>();

        image.color = color;
        image.raycastTarget = false;

        return obj;
    }

    private static TMP_Text CreateText(
        string objectName,
        Transform parent,
        string content,
        Vector2 position,
        Vector2 size,
        float fontSize,
        Color color)
    {
        GameObject obj =
            CreateObject(
                objectName,
                parent
            );

        SetRect(
            obj.GetComponent<RectTransform>(),
            position,
            size
        );

        TextMeshProUGUI text =
            obj.AddComponent<TextMeshProUGUI>();

        text.text = content;
        text.fontSize = fontSize;
        text.color = color;

        text.alignment =
            TextAlignmentOptions.Center;

        text.raycastTarget = false;

        text.enableAutoSizing = true;

        text.fontSizeMin =
            Mathf.Max(12f, fontSize * 0.7f);

        text.fontSizeMax = fontSize;

        return text;
    }

    private static Button CreateButton(
        string objectName,
        Transform parent,
        string label,
        Vector2 position,
        Vector2 size,
        Color color)
    {
        GameObject obj =
            CreateImage(
                objectName,
                parent,
                position,
                size,
                color
            );

        Image image =
            obj.GetComponent<Image>();

        image.raycastTarget = true;

        Button button =
            obj.AddComponent<Button>();

        button.targetGraphic = image;

        ColorBlock colors = button.colors;

        colors.normalColor = Color.white;

        colors.highlightedColor =
            new Color(1f, 0.95f, 0.8f);

        colors.pressedColor =
            new Color(0.7f, 0.7f, 0.7f);

        colors.disabledColor =
            new Color(0.45f, 0.45f, 0.45f);

        button.colors = colors;

        TMP_Text text =
            CreateText(
                "Label",
                obj.transform,
                label,
                Vector2.zero,
                size,
                23,
                Color.white
            );

        Stretch(
            text.GetComponent<RectTransform>()
        );

        return button;
    }

    private static void AddOutline(
        GameObject obj,
        Color color)
    {
        Outline outline =
            obj.AddComponent<Outline>();

        outline.effectColor = color;

        outline.effectDistance =
            new Vector2(1f, -1f);
    }

    // ==============================
    // SCROLL VIEW
    // ==============================

    private static Transform CreateScrollView(
        string objectName,
        Transform parent,
        Vector2 position,
        Vector2 size,
        float spacing)
    {
        GameObject scroll =
            CreateImage(
                objectName,
                parent,
                position,
                size,
                PanelColor
            );

        scroll.GetComponent<Image>()
            .raycastTarget = true;

        ScrollRect scrollRect =
            scroll.AddComponent<ScrollRect>();

        scrollRect.horizontal = false;
        scrollRect.vertical = true;

        scrollRect.movementType =
            ScrollRect.MovementType.Clamped;

        scrollRect.scrollSensitivity = 30f;

        GameObject viewport =
            CreateObject(
                "Viewport",
                scroll.transform
            );

        RectTransform viewportRect =
            viewport.GetComponent<RectTransform>();

        Stretch(viewportRect);

        viewportRect.offsetMin =
            new Vector2(4, 4);

        viewportRect.offsetMax =
            new Vector2(-4, -4);

        viewport.AddComponent<RectMask2D>();

        GameObject content =
            CreateObject(
                "Content",
                viewport.transform
            );

        RectTransform contentRect =
            content.GetComponent<RectTransform>();

        contentRect.anchorMin =
            new Vector2(0, 1);

        contentRect.anchorMax =
            new Vector2(1, 1);

        contentRect.pivot =
            new Vector2(0.5f, 1);

        contentRect.anchoredPosition =
            Vector2.zero;

        contentRect.sizeDelta =
            Vector2.zero;

        VerticalLayoutGroup layout =
            content.AddComponent<
                VerticalLayoutGroup>();

        layout.padding =
            new RectOffset(6, 6, 6, 6);

        layout.spacing = spacing;

        layout.childAlignment =
            TextAnchor.UpperCenter;

        layout.childControlWidth = true;
        layout.childControlHeight = true;

        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter =
            content.AddComponent<
                ContentSizeFitter>();

        fitter.verticalFit =
            ContentSizeFitter.FitMode.PreferredSize;

        fitter.horizontalFit =
            ContentSizeFitter.FitMode.Unconstrained;

        scrollRect.viewport = viewportRect;
        scrollRect.content = contentRect;

        return content.transform;
    }

    // ==============================
    // EVENT SYSTEM
    // ==============================

    private static void EnsureEventSystem()
    {
        EventSystem existing =
            Object.FindFirstObjectByType<
                EventSystem>();

        if (existing != null)
            return;

        GameObject obj =
            new GameObject(
                "EventSystem",
                typeof(EventSystem)
            );

#if ENABLE_INPUT_SYSTEM
        InputSystemUIInputModule module =
            obj.AddComponent<
                InputSystemUIInputModule>();

        module.AssignDefaultActions();
#else
        obj.AddComponent<StandaloneInputModule>();
#endif

        Undo.RegisterCreatedObjectUndo(
            obj,
            "Create Event System"
        );
    }
}