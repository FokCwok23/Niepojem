using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using TMPro;

public static class HUBConstructionUIGenerator
{
    private static readonly Color Gold =
        new Color32(226, 200, 155, 255);

    private static readonly Color Frame =
        new Color32(116, 98, 71, 255);

    private static readonly Color Background =
        new Color32(20, 23, 21, 255);

    private static readonly Color CardBackground =
        new Color32(32, 36, 31, 255);

    private static readonly Color TextColor =
        new Color32(229, 213, 185, 255);

    private static readonly Color SecondaryText =
        new Color32(180, 165, 140, 255);

    private static readonly Color ButtonColor =
        new Color32(55, 85, 49, 255);

    [MenuItem("Tools/HUB/Generate Construction UI")]
    public static void Generate()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning(
                "Exit Play Mode before generating the UI."
            );

            return;
        }

        HUBConstructionUI[] existing =
            Object.FindObjectsByType<HUBConstructionUI>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

        foreach (HUBConstructionUI ui in existing)
        {
            if (ui.gameObject.scene ==
                SceneManager.GetActiveScene())
            {
                Selection.activeGameObject = ui.gameObject;

                Debug.LogWarning(
                    "Construction UI already exists in this scene. " +
                    "Remove the old UI before generating a new one."
                );

                return;
            }
        }

        // ==============================
        // CANVAS
        // ==============================

        GameObject canvasObject = new GameObject(
            "HUB_ConstructionCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster)
        );

        Canvas canvas = canvasObject.GetComponent<Canvas>();

        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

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
        // UI CONTROLLER
        // ==============================

        GameObject uiObject = CreateObject(
            "ConstructionUI",
            canvasObject.transform
        );

        Stretch(uiObject.GetComponent<RectTransform>());

        HUBConstructionUI controller =
            uiObject.AddComponent<HUBConstructionUI>();

        // ==============================
        // FULLSCREEN BACKDROP
        // ==============================

        GameObject panel = CreateObject(
            "ConstructionPanel",
            uiObject.transform
        );

        Stretch(panel.GetComponent<RectTransform>());

        Image backdrop = panel.AddComponent<Image>();

        backdrop.color = new Color(0f, 0f, 0f, 0.55f);
        backdrop.raycastTarget = true;

        // ==============================
        // MAIN WINDOW
        // ==============================

        GameObject window = CreateObject(
            "Window",
            panel.transform
        );

        RectTransform windowRect =
            window.GetComponent<RectTransform>();

        windowRect.anchorMin = new Vector2(0.5f, 0.5f);
        windowRect.anchorMax = new Vector2(0.5f, 0.5f);
        windowRect.pivot = new Vector2(0.5f, 0.5f);
        windowRect.anchoredPosition = Vector2.zero;
        windowRect.sizeDelta = new Vector2(820, 670);

        Image windowImage = window.AddComponent<Image>();
        windowImage.color = Frame;

        // Inner background.

        GameObject inner = CreateRectangle(
            "Background",
            window.transform,
            3, 3, 814, 664,
            Background
        );

        Transform root = inner.transform;

        // ==============================
        // HEADER
        // ==============================

        CreateRectangle(
            "Header",
            root,
            0, 0, 814, 70,
            CardBackground
        );

        TMP_Text titleText = CreateText(
            "TitleText",
            root,
            24, 12, 710, 46,
            "CONSTRUCTION TABLE",
            32,
            Gold,
            TextAlignmentOptions.Left
        );

        titleText.fontStyle = FontStyles.Bold;

        Button closeButton = CreateButton(
            "CloseButton",
            root,
            750, 14, 46, 42,
            "X",
            new Color32(100, 54, 45, 255),
            out TMP_Text closeText
        );

        CreateRectangle(
            "HeaderLine",
            root,
            20, 70, 774, 2,
            Frame
        );

        // ==============================
        // CURRENT LEVEL CARD
        // ==============================

        GameObject currentCard = CreateRectangle(
            "CurrentLevelCard",
            root,
            24, 90, 370, 215,
            CardBackground
        );

        CreateText(
            "CurrentLabel",
            currentCard.transform,
            10, 8, 350, 28,
            "CURRENT LEVEL",
            20,
            SecondaryText,
            TextAlignmentOptions.Center
        );

        Image currentPreview = CreatePreview(
            "CurrentPreview",
            currentCard.transform,
            30, 42, 310, 120
        );

        TMP_Text currentLevelText = CreateText(
            "CurrentLevelText",
            currentCard.transform,
            10, 170, 350, 38,
            "Ruins",
            28,
            Gold,
            TextAlignmentOptions.Center
        );

        currentLevelText.fontStyle = FontStyles.Bold;

        // ==============================
        // NEXT LEVEL CARD
        // ==============================

        GameObject nextCard = CreateRectangle(
            "NextLevelCard",
            root,
            420, 90, 370, 215,
            CardBackground
        );

        CreateText(
            "NextLabel",
            nextCard.transform,
            10, 8, 350, 28,
            "NEXT LEVEL",
            20,
            SecondaryText,
            TextAlignmentOptions.Center
        );

        Image nextPreview = CreatePreview(
            "NextPreview",
            nextCard.transform,
            30, 42, 310, 120
        );

        TMP_Text nextLevelText = CreateText(
            "NextLevelText",
            nextCard.transform,
            10, 170, 350, 38,
            "Level 0",
            28,
            Gold,
            TextAlignmentOptions.Center
        );

        nextLevelText.fontStyle = FontStyles.Bold;

        // ==============================
        // BLUEPRINT
        // ==============================

        TMP_Text blueprintText = CreateText(
            "BlueprintText",
            root,
            24, 312, 766, 36,
            "Blueprint: Unlocked",
            23,
            TextColor,
            TextAlignmentOptions.Left
        );

        // ==============================
        // MATERIALS
        // ==============================

        GameObject materialsPanel = CreateRectangle(
            "MaterialsPanel",
            root,
            24, 356, 766, 168,
            CardBackground
        );

        TMP_Text materialTitle = CreateText(
            "MaterialsTitle",
            materialsPanel.transform,
            16, 8, 734, 28,
            "REQUIRED MATERIALS",
            21,
            Gold,
            TextAlignmentOptions.Left
        );

        materialTitle.fontStyle = FontStyles.Bold;

        CreateRectangle(
            "MaterialsLine",
            materialsPanel.transform,
            16, 42, 734, 1,
            Frame
        );

        TMP_Text materialsText = CreateText(
            "MaterialsText",
            materialsPanel.transform,
            16, 51, 734, 107,
            "Wood: 0 / 10\nOre: 0 / 5",
            23,
            TextColor,
            TextAlignmentOptions.TopLeft
        );

        materialsText.richText = true;

        // ==============================
        // STATUS
        // ==============================

        TMP_Text statusText = CreateText(
            "StatusText",
            root,
            24, 530, 766, 49,
            "Not enough materials",
            20,
            new Color32(219, 120, 104, 255),
            TextAlignmentOptions.Center
        );

        // ==============================
        // BUILD / UPGRADE BUTTON
        // ==============================

        Button actionButton = CreateButton(
            "ActionButton",
            root,
            24, 588, 766, 54,
            "BUILD - LEVEL 0",
            ButtonColor,
            out TMP_Text actionText
        );

        actionText.gameObject.name = "ActionText";
        actionText.fontStyle = FontStyles.Bold;

        // ==============================
        // ASSIGN REFERENCES
        // ==============================

        SerializedObject serialized =
            new SerializedObject(controller);

        Assign(serialized, "database", FindDatabase());
        Assign(serialized, "panel", panel);

        Assign(serialized, "titleText", titleText);
        Assign(serialized, "currentLevelText", currentLevelText);
        Assign(serialized, "nextLevelText", nextLevelText);
        Assign(serialized, "blueprintText", blueprintText);
        Assign(serialized, "materialsText", materialsText);
        Assign(serialized, "statusText", statusText);
        Assign(serialized, "actionText", actionText);

        Assign(serialized, "currentPreview", currentPreview);
        Assign(serialized, "nextPreview", nextPreview);

        Assign(serialized, "actionButton", actionButton);
        Assign(serialized, "closeButton", closeButton);

        serialized.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(controller);

        // Hidden until Shift + W is pressed.

        panel.SetActive(false);

        Undo.RegisterCreatedObjectUndo(
            canvasObject,
            "Generate Construction UI"
        );

        Selection.activeGameObject = uiObject;

        EditorSceneManager.MarkSceneDirty(
            canvasObject.scene
        );

        EventSystem eventSystem =
            Object.FindFirstObjectByType<EventSystem>();

        if (eventSystem == null)
        {
            Debug.LogWarning(
                "[ConstructionUI] No active EventSystem found. " +
                "Create one using GameObject > UI > Event System."
            );
        }

        Debug.Log(
            "[ConstructionUI] UI successfully generated!"
        );
    }

    // ==============================
    // CREATE UI OBJECT
    // ==============================

    private static GameObject CreateObject(
        string name,
        Transform parent)
    {
        GameObject obj = new GameObject(
            name,
            typeof(RectTransform)
        );

        obj.transform.SetParent(parent, false);

        return obj;
    }

    // ==============================
    // POSITION
    // ==============================

    private static void SetRect(
        RectTransform rect,
        float x,
        float y,
        float width,
        float height)
    {
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = new Vector2(0, 1);
        rect.pivot = new Vector2(0, 1);

        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);

        rect.localScale = Vector3.one;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;

        rect.pivot = new Vector2(0.5f, 0.5f);

        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        rect.localScale = Vector3.one;
    }

    // ==============================
    // RECTANGLE
    // ==============================

    private static GameObject CreateRectangle(
        string name,
        Transform parent,
        float x,
        float y,
        float width,
        float height,
        Color color)
    {
        GameObject obj = CreateObject(name, parent);

        SetRect(
            obj.GetComponent<RectTransform>(),
            x, y, width, height
        );

        Image image = obj.AddComponent<Image>();

        image.color = color;
        image.raycastTarget = false;

        return obj;
    }

    // ==============================
    // TEXT
    // ==============================

    private static TMP_Text CreateText(
        string name,
        Transform parent,
        float x,
        float y,
        float width,
        float height,
        string content,
        float fontSize,
        Color color,
        TextAlignmentOptions alignment)
    {
        GameObject obj = CreateObject(name, parent);

        SetRect(
            obj.GetComponent<RectTransform>(),
            x, y, width, height
        );

        TextMeshProUGUI text =
            obj.AddComponent<TextMeshProUGUI>();

        text.text = content;
        text.color = color;
        text.fontSize = fontSize;
        text.alignment = alignment;

        text.enableAutoSizing = true;
        text.fontSizeMin = 14;
        text.fontSizeMax = fontSize;

        text.raycastTarget = false;

        if (TMP_Settings.defaultFontAsset != null)
        {
            text.font = TMP_Settings.defaultFontAsset;
        }

        return text;
    }

    // ==============================
    // PREVIEW IMAGE
    // ==============================

    private static Image CreatePreview(
        string name,
        Transform parent,
        float x,
        float y,
        float width,
        float height)
    {
        GameObject obj = CreateObject(name, parent);

        SetRect(
            obj.GetComponent<RectTransform>(),
            x, y, width, height
        );

        Image image = obj.AddComponent<Image>();

        image.color = Color.white;
        image.preserveAspect = true;
        image.raycastTarget = false;
        image.enabled = false;

        return image;
    }

    // ==============================
    // BUTTON
    // ==============================

    private static Button CreateButton(
        string name,
        Transform parent,
        float x,
        float y,
        float width,
        float height,
        string content,
        Color color,
        out TMP_Text buttonText)
    {
        GameObject obj = CreateRectangle(
            name,
            parent,
            x, y, width, height,
            color
        );

        Image image = obj.GetComponent<Image>();
        image.raycastTarget = true;

        Button button = obj.AddComponent<Button>();

        button.targetGraphic = image;

        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;

        ColorBlock colors = button.colors;

        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(
            1f, 1f, 0.85f, 1f
        );

        colors.pressedColor = new Color(
            0.75f, 0.75f, 0.75f, 1f
        );

        colors.disabledColor = new Color(
            0.45f, 0.45f, 0.45f, 1f
        );

        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.1f;

        button.colors = colors;

        buttonText = CreateText(
            "Text",
            obj.transform,
            6, 2, width - 12, height - 4,
            content,
            26,
            TextColor,
            TextAlignmentOptions.Center
        );

        return button;
    }

    // ==============================
    // DATABASE
    // ==============================

    private static HUBStructureDatabase FindDatabase()
    {
        if (Selection.activeObject
            is HUBStructureDatabase selected)
        {
            return selected;
        }

        string[] guids =
            AssetDatabase.FindAssets(
                "t:HUBStructureDatabase"
            );

        if (guids.Length == 1)
        {
            string path =
                AssetDatabase.GUIDToAssetPath(guids[0]);

            return AssetDatabase.LoadAssetAtPath
                <HUBStructureDatabase>(path);
        }

        Debug.LogWarning(
            "[ConstructionUI] Assign HUBStructureDatabase " +
            "manually in the Inspector."
        );

        return null;
    }

    // ==============================
    // SERIALIZED REFERENCES
    // ==============================

    private static void Assign(
        SerializedObject serialized,
        string fieldName,
        Object value)
    {
        SerializedProperty property =
            serialized.FindProperty(fieldName);

        if (property == null)
        {
            Debug.LogWarning(
                "Missing UI field: " + fieldName
            );

            return;
        }

        property.objectReferenceValue = value;
    }
}