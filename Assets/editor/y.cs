using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using TMPro;

public static class InventorySlotGenerator
{
    private const string PrefabPath =
        "Assets/Prefabs/UI/InventorySlot.prefab";

    [MenuItem("Tools/Inventory/Generate Slot Prefab")]
    public static void Generate()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(
            PrefabPath) != null)
        {
            EditorUtility.DisplayDialog(
                "Inventory Slot",
                "InventorySlot prefab already exists!",
                "OK"
            );

            return;
        }

        // Create folders

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
        {
            AssetDatabase.CreateFolder(
                "Assets", "Prefabs");
        }

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/UI"))
        {
            AssetDatabase.CreateFolder(
                "Assets/Prefabs", "UI");
        }

        // ==============================
        // ROOT SLOT
        // ==============================

        GameObject slot = new GameObject(
            "InventorySlot",
            typeof(RectTransform),
            typeof(Image)
        );

        RectTransform slotRect =
            slot.GetComponent<RectTransform>();

        slotRect.sizeDelta = new Vector2(96, 96);

        Image border = slot.GetComponent<Image>();

        border.color = new Color32(81, 89, 103, 255);
        border.raycastTarget = true;

        // ==============================
        // BACKGROUND
        // ==============================

        Image background = CreateImage(
            "Background",
            slot.transform,
            new Vector2(90, 90),
            Vector2.zero,
            new Color32(41, 47, 59, 255)
        );

        // ==============================
        // ITEM ICON
        // ==============================

        Image icon = CreateImage(
            "Icon",
            slot.transform,
            new Vector2(64, 64),
            Vector2.zero,
            Color.white
        );

        icon.preserveAspect = true;
        icon.enabled = false;

        // ==============================
        // HIGHLIGHT
        // ==============================

        Image highlight = CreateImage(
            "Highlight",
            slot.transform,
            new Vector2(90, 90),
            Vector2.zero,
            new Color32(255, 255, 255, 35)
        );

        highlight.enabled = false;

        // ==============================
        // STACK AMOUNT
        // ==============================

        TextMeshProUGUI amountText = CreateText(
            "AmountText",
            slot.transform,
            new Vector2(80, 24),
            new Vector2(0, -32),
            20,
            Color.white,
            TextAlignmentOptions.Right
        );

        // ==============================
        // UPGRADE LEVEL
        // ==============================

        TextMeshProUGUI upgradeText = CreateText(
            "UpgradeText",
            slot.transform,
            new Vector2(80, 24),
            new Vector2(0, 32),
            18,
            new Color32(229, 201, 146, 255),
            TextAlignmentOptions.Right
        );

        // ==============================
        // INVENTORY SLOT UI
        // ==============================

        InventorySlotUI slotUI =
            slot.AddComponent<InventorySlotUI>();

        SerializedObject serialized =
            new SerializedObject(slotUI);

        serialized.FindProperty("icon")
            .objectReferenceValue = icon;

        serialized.FindProperty("rarityBorder")
            .objectReferenceValue = border;

        serialized.FindProperty("highlight")
            .objectReferenceValue = highlight;

        serialized.FindProperty("amountText")
            .objectReferenceValue = amountText;

        serialized.FindProperty("upgradeText")
            .objectReferenceValue = upgradeText;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        // ==============================
        // SAVE PREFAB
        // ==============================

        GameObject prefab =
            PrefabUtility.SaveAsPrefabAsset(
                slot,
                PrefabPath
            );

        Object.DestroyImmediate(slot);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (prefab == null)
        {
            Debug.LogError(
                "[Inventory] Failed to create slot prefab."
            );

            return;
        }

        Selection.activeObject = prefab;

        EditorGUIUtility.PingObject(prefab);

        Debug.Log(
            "[Inventory] Slot prefab generated!"
        );

        EditorUtility.DisplayDialog(
            "Inventory Slot",
            "InventorySlot prefab successfully created!",
            "OK"
        );
    }

    private static Image CreateImage(
        string name,
        Transform parent,
        Vector2 size,
        Vector2 position,
        Color color)
    {
        GameObject obj = new GameObject(
            name,
            typeof(RectTransform),
            typeof(Image)
        );

        obj.transform.SetParent(parent, false);

        RectTransform rect =
            obj.GetComponent<RectTransform>();

        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);

        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        Image image = obj.GetComponent<Image>();

        image.color = color;
        image.raycastTarget = false;

        return image;
    }

    private static TextMeshProUGUI CreateText(
        string name,
        Transform parent,
        Vector2 size,
        Vector2 position,
        float fontSize,
        Color color,
        TextAlignmentOptions alignment)
    {
        GameObject obj = new GameObject(
            name,
            typeof(RectTransform),
            typeof(TextMeshProUGUI)
        );

        obj.transform.SetParent(parent, false);

        RectTransform rect =
            obj.GetComponent<RectTransform>();

        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);

        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        TextMeshProUGUI text =
            obj.GetComponent<TextMeshProUGUI>();

        text.text = "";
        text.fontSize = fontSize;
        text.fontStyle = FontStyles.Bold;
        text.color = color;
        text.alignment = alignment;
        text.raycastTarget = false;

        return text;
    }
}