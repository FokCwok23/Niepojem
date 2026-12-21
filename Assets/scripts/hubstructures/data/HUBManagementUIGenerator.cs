using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEditor;
using UnityEditor.SceneManagement;
using TMPro;

public static class HUBManagementUIGenerator
{
    private static readonly Color Gold =
        new Color32(226, 200, 155, 255);

    private static readonly Color Frame =
        new Color32(116, 98, 71, 255);

    private static readonly Color Background =
        new Color32(20, 23, 21, 255);

    private static readonly Color Card =
        new Color32(32, 36, 31, 255);

    private static readonly Color TextColor =
        new Color32(229, 213, 185, 255);

    private const string PrefabFolder =
        "Assets/HUBManagementUI";

    private const string PrefabPath =
        "Assets/HUBManagementUI/HUBStationListItem.prefab";

    [MenuItem("Tools/HUB/Generate Management UI")]
    public static void Generate()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("Exit Play Mode first.");
            return;
        }

        GameObject selected = Selection.activeGameObject;

        if (selected == null)
        {
            Debug.LogError(
                "Select CraftingCanvas in Hierarchy."
            );

            return;
        }

        Canvas canvas = selected.GetComponent<Canvas>();

        if (canvas == null)
        {
            Debug.LogError(
                "Selected object must have a Canvas."
            );

            return;
        }

        if (canvas.GetComponentInChildren<HUBManagementUI>(
            true) != null)
        {
            Debug.LogWarning(
                "HUBManagementUI already exists. " +
                "Remove the old component or UI first."
            );

            return;
        }

        Button itemPrefab = GetOrCreatePrefab();

        if (itemPrefab == null)
            return;

        // Ensure that the canvas receives clicks.

        GraphicRaycaster raycaster =
            canvas.GetComponent<GraphicRaycaster>();

        if (raycaster == null)
        {
            raycaster =
                Undo.AddComponent<GraphicRaycaster>(
                    canvas.gameObject
                );
        }

        Undo.RecordObject(
            raycaster,
            "Enable Graphic Raycaster"
        );

        raycaster.enabled = true;

        // ==============================
        // CONTROLLER
        // ==============================

        GameObject uiObject = CreateObject(
            "HUBManagementUI",
            canvas.transform
        );

        Stretch(
            uiObject.GetComponent<RectTransform>()
        );

        HUBManagementUI controller =
            uiObject.AddComponent<HUBManagementUI>();

        // ==============================
        // PANEL
        // ==============================

        GameObject panel = CreateObject(
            "ManagementPanel",
            uiObject.transform
        );

        Stretch(
            panel.GetComponent<RectTransform>()
        );

        Image backdrop = panel.AddComponent<Image>();

        backdrop.color = new Color(0, 0, 0, 0.65f);
        backdrop.raycastTarget = true;

        CanvasGroup canvasGroup =
            panel.AddComponent<CanvasGroup>();

        canvasGroup.alpha = 1f;
        canvasGroup.interactable = true;
        canvasGroup.blocksRaycasts = true;
        canvasGroup.ignoreParentGroups = true;

        // ==============================
        // MAIN WINDOW
        // ==============================

        GameObject window = CreateBox(
            "Window",
            panel.transform,
            Frame,
            0, 0, 1100, 680
        );

        RectTransform windowRect =
            window.GetComponent<RectTransform>();

        windowRect.anchorMin = new Vector2(0.5f, 0.5f);
        windowRect.anchorMax = new Vector2(0.5f, 0.5f);
        windowRect.pivot = new Vector2(0.5f, 0.5f);
        windowRect.anchoredPosition = Vector2.zero;
        windowRect.sizeDelta = new Vector2(1100, 680);

        GameObject body = CreateBox(
            "Background",
            window.transform,
            Background,
            3, 3, 1094, 674
        );

        Transform root = body.transform;

        // ==============================
        // HEADER
        // ==============================

        GameObject header = CreateBox(
            "Header",
            root,
            Card,
            0, 0, 1094, 65
        );

        TMP_Text title = CreateText(
            "Title",
            header.transform,
            24, 8, 970, 48,
            "HUB MANAGEMENT",
            34,
            Gold,
            TextAlignmentOptions.Left
        );

        title.fontStyle = FontStyles.Bold;

        Button closeButton = CreateButton(
            "CloseButton",
            header.transform,
            1030, 10, 48, 44,
            "X",
            new Color32(100, 54, 45, 255)
        );

        TMP_Text tableInfo = CreateText(
            "TableInfoText",
            root,
            24, 72, 540, 40,
            "Construction Table - Level 0",
            24,
            Gold,
            TextAlignmentOptions.Left
        );

        TMP_Text discount = CreateText(
            "DiscountText",
            root,
            570, 72, 500, 40,
            "Construction discount: 0%",
            24,
            new Color32(141, 189, 121, 255),
            TextAlignmentOptions.Right
        );

        // ==============================
        // SCROLL VIEW
        // ==============================

        GameObject scrollObject = CreateBox(
            "StationList",
            root,
            Card,
            24, 122, 396, 500
        );

        scrollObject.GetComponent<Image>()
            .raycastTarget = true;

        ScrollRect scrollRect =
            scrollObject.AddComponent<ScrollRect>();

        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.scrollSensitivity = 30;

        scrollRect.movementType =
            ScrollRect.MovementType.Clamped;

        GameObject viewport = CreateObject(
            "Viewport",
            scrollObject.transform
        );

        RectTransform viewportRect =
            viewport.GetComponent<RectTransform>();

        Stretch(viewportRect);

        viewportRect.offsetMin =
            new Vector2(5, 5);

        viewportRect.offsetMax =
            new Vector2(-5, -5);

        viewport.AddComponent<RectMask2D>();

        GameObject content = CreateObject(
            "Content",
            viewport.transform
        );

        RectTransform contentRect =
            content.GetComponent<RectTransform>();

        contentRect.anchorMin = new Vector2(0, 1);
        contentRect.anchorMax = new Vector2(1, 1);
        contentRect.pivot = new Vector2(0.5f, 1);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = Vector2.zero;

        VerticalLayoutGroup layout =
            content.AddComponent<VerticalLayoutGroup>();

        layout.padding =
            new RectOffset(6, 6, 6, 6);

        layout.spacing = 6;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter =
            content.AddComponent<ContentSizeFitter>();

        fitter.verticalFit =
            ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.viewport = viewportRect;
        scrollRect.content = contentRect;

        // ==============================
        // STATION DETAILS
        // ==============================

        GameObject details = CreateBox(
            "StationDetails",
            root,
            Card,
            438, 122, 632, 500
        );

        TMP_Text stationTitle = CreateText(
            "StationTitleText",
            details.transform,
            18, 12, 596, 44,
            "Construction Table",
            30,
            Gold,
            TextAlignmentOptions.Left
        );

        stationTitle.fontStyle = FontStyles.Bold;

        CreateBox(
            "TitleDivider",
            details.transform,
            Frame,
            18, 62, 596, 2
        );

        TMP_Text stationInfo = CreateText(
            "StationInfoText",
            details.transform,
            18, 78, 596, 132,
            "Current level: 0 / 3\n" +
            "Blueprint: Unlocked\n" +
            "NPC: Rescued\n" +
            "Assigned NPC: Architect",
            23,
            TextColor,
            TextAlignmentOptions.TopLeft
        );

        CreateBox(
            "InfoDivider",
            details.transform,
            Frame,
            18, 220, 596, 2
        );

        TMP_Text nextLevel = CreateText(
            "NextLevelText",
            details.transform,
            18, 234, 596, 38,
            "UPGRADE TO LEVEL 1",
            26,
            Gold,
            TextAlignmentOptions.Left
        );

        nextLevel.fontStyle = FontStyles.Bold;

        TMP_Text materials = CreateText(
            "MaterialsText",
            details.transform,
            18, 282, 596, 150,
            "Ferrite: 0 / 10\nDewleaf: 0 / 5",
            23,
            TextColor,
            TextAlignmentOptions.TopLeft
        );

        TMP_Text status = CreateText(
            "StatusText",
            details.transform,
            18, 440, 596, 48,
            "Visit this station and press Shift + W.",
            20,
            TextColor,
            TextAlignmentOptions.Center
        );

        CreateText(
            "ControlsText",
            root,
            24, 632, 1046, 30,
            "W / ESC - Close",
            20,
            TextColor,
            TextAlignmentOptions.Center
        );

        // ==============================
        // ASSIGN REFERENCES
        // ==============================

        SerializedObject serialized =
            new SerializedObject(controller);

        Assign(
            serialized,
            "database",
            FindDatabase()
        );

        Assign(
            serialized,
            "constructionUI",
            canvas.GetComponentInChildren
                <HUBConstructionUI>(true)
        );

        Assign(serialized, "panel", panel);
        Assign(serialized, "closeButton", closeButton);

        Assign(serialized, "listContent", contentRect);
        Assign(serialized, "scrollRect", scrollRect);
        Assign(serialized, "stationItemPrefab", itemPrefab);

        Assign(serialized, "tableInfoText", tableInfo);
        Assign(serialized, "discountText", discount);

        Assign(serialized, "stationTitleText", stationTitle);
        Assign(serialized, "stationInfoText", stationInfo);
        Assign(serialized, "nextLevelText", nextLevel);
        Assign(serialized, "materialsText", materials);
        Assign(serialized, "statusText", status);

        serialized.ApplyModifiedPropertiesWithoutUndo();

        panel.SetActive(false);

        Undo.RegisterCreatedObjectUndo(
            uiObject,
            "Generate HUB Management UI"
        );

        EditorUtility.SetDirty(controller);

        EditorSceneManager.MarkSceneDirty(
            uiObject.scene
        );

        Selection.activeGameObject = uiObject;

        if (Object.FindFirstObjectByType<EventSystem>() == null)
        {
            Debug.LogWarning(
                "No active EventSystem in scene."
            );
        }

        Debug.Log(
            "[HUBManagement] UI generated successfully."
        );
    }

    // ==============================
    // STATION ITEM PREFAB
    // ==============================

    private static Button GetOrCreatePrefab()
    {
        GameObject existing =
            AssetDatabase.LoadAssetAtPath<GameObject>(
                PrefabPath
            );

        if (existing != null)
        {
            Button existingButton =
                existing.GetComponent<Button>();

            if (existingButton == null ||
                existing.GetComponentInChildren<TMP_Text>(
                    true) == null)
            {
                Debug.LogError(
                    "Existing station prefab is invalid."
                );

                return null;
            }

            return existingButton;
        }

        if (!AssetDatabase.IsValidFolder(PrefabFolder))
        {
            AssetDatabase.CreateFolder(
                "Assets",
                "HUBManagementUI"
            );
        }

        GameObject item = CreateBox(
            "HUBStationListItem",
            null,
            Card,
            0, 0, 370, 72
        );

        Image image = item.GetComponent<Image>();
        image.raycastTarget = true;

        Button button = item.AddComponent<Button>();
        button.targetGraphic = image;

        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;

        LayoutElement layout =
            item.AddComponent<LayoutElement>();

        layout.preferredHeight = 72;
        layout.minHeight = 72;

        TMP_Text label = CreateText(
            "StationText",
            item.transform,
            12, 4, 346, 64,
            "Station Name\nLevel 0",
            23,
            TextColor,
            TextAlignmentOptions.Left
        );

        RectTransform textRect =
            label.GetComponent<RectTransform>();

        Stretch(textRect);

        textRect.offsetMin = new Vector2(12, 4);
        textRect.offsetMax = new Vector2(-12, -4);

        GameObject savedPrefab =
            PrefabUtility.SaveAsPrefabAsset(
                item,
                PrefabPath
            );

        Object.DestroyImmediate(item);

        AssetDatabase.SaveAssets();

        return savedPrefab != null
            ? savedPrefab.GetComponent<Button>()
            : null;
    }

    // ==============================
    // UI HELPERS
    // ==============================

    private static GameObject CreateObject(
        string objectName,
        Transform parent)
    {
        GameObject obj = new GameObject(
            objectName,
            typeof(RectTransform)
        );

        obj.transform.SetParent(parent, false);

        return obj;
    }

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

    private static GameObject CreateBox(
        string objectName,
        Transform parent,
        Color color,
        float x,
        float y,
        float width,
        float height)
    {
        GameObject obj =
            CreateObject(objectName, parent);

        SetRect(
            obj.GetComponent<RectTransform>(),
            x, y, width, height
        );

        Image image = obj.AddComponent<Image>();

        image.color = color;
        image.raycastTarget = false;

        return obj;
    }

    private static TMP_Text CreateText(
        string objectName,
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
        GameObject obj =
            CreateObject(objectName, parent);

        SetRect(
            obj.GetComponent<RectTransform>(),
            x, y, width, height
        );

        TextMeshProUGUI text =
            obj.AddComponent<TextMeshProUGUI>();

        text.text = content;
        text.color = color;
        text.alignment = alignment;

        text.fontSize = fontSize;
        text.enableAutoSizing = true;
        text.fontSizeMin = 14;
        text.fontSizeMax = fontSize;

        text.richText = true;
        text.raycastTarget = false;

        if (TMP_Settings.defaultFontAsset != null)
            text.font = TMP_Settings.defaultFontAsset;

        return text;
    }

    private static Button CreateButton(
        string objectName,
        Transform parent,
        float x,
        float y,
        float width,
        float height,
        string content,
        Color color)
    {
        GameObject obj = CreateBox(
            objectName,
            parent,
            color,
            x, y, width, height
        );

        Image image = obj.GetComponent<Image>();

        image.raycastTarget = true;

        Button button = obj.AddComponent<Button>();

        button.targetGraphic = image;

        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;

        CreateText(
            "Text",
            obj.transform,
            2, 2, width - 4, height - 4,
            content,
            24,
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
        string[] guids =
            AssetDatabase.FindAssets(
                "t:HUBStructureDatabase"
            );

        if (guids.Length != 1)
        {
            Debug.LogWarning(
                "Assign HUBStructureDatabase manually."
            );

            return null;
        }

        return AssetDatabase.LoadAssetAtPath
            <HUBStructureDatabase>(
                AssetDatabase.GUIDToAssetPath(guids[0])
            );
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
                "Missing serialized field: " + fieldName
            );

            return;
        }

        property.objectReferenceValue = value;
    }
}