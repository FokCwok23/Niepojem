using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using TMPro;

public static class EquipmentPanelGenerator
{
    private const string SlotPrefabPath =
        "Assets/Prefabs/UI/InventorySlot.prefab";

    [MenuItem("Tools/Inventory/Generate Equipment Slots")]
    public static void Generate()
    {
        GameObject selected = Selection.activeGameObject;

        if (selected == null ||
            selected.name != "EquipmentSlots")
        {
            EditorUtility.DisplayDialog(
                "Equipment Generator",
                "Select EquipmentSlots in Hierarchy.",
                "OK"
            );

            return;
        }

        Transform parent = selected.transform;

        if (parent.childCount > 0)
        {
            EditorUtility.DisplayDialog(
                "Equipment Generator",
                "EquipmentSlots already contains objects.",
                "OK"
            );

            return;
        }

        GameObject prefab = null;

string[] guids =
    AssetDatabase.FindAssets("InventorySlot t:Prefab");

foreach (string guid in guids)
{
    string path = AssetDatabase.GUIDToAssetPath(guid);

    GameObject candidate =
        AssetDatabase.LoadAssetAtPath<GameObject>(path);

    if (candidate != null &&
        candidate.name == "InventorySlot" &&
        candidate.GetComponent<InventorySlotUI>() != null)
    {
        prefab = candidate;
        break;
    }
}

        if (prefab == null)
        {
            Debug.LogError(
                "[Equipment] InventorySlot prefab not found!"
            );

            return;
        }

        // Remove automatic grid layout.

        GridLayoutGroup grid =
            parent.GetComponent<GridLayoutGroup>();

        if (grid != null)
            Undo.DestroyObjectImmediate(grid);

        // Generate equipment slots.

        CreateSlot(
            prefab, parent,
            EquipmentSlot.Helmet,
            "Helmet",
            new Vector2(0, 144)
        );

        CreateSlot(
            prefab, parent,
            EquipmentSlot.Weapon,
            "Weapon",
            new Vector2(-96, 60)
        );

        CreateSlot(
            prefab, parent,
            EquipmentSlot.Chestplate,
            "Chestplate",
            new Vector2(0, 60)
        );

        CreateSlot(
            prefab, parent,
            EquipmentSlot.Necklace,
            "Necklace",
            new Vector2(96, 60)
        );

        CreateSlot(
            prefab, parent,
            EquipmentSlot.Ring1,
            "Ring 1",
            new Vector2(-96, -24)
        );

        CreateSlot(
            prefab, parent,
            EquipmentSlot.Leggings,
            "Leggings",
            new Vector2(0, -24)
        );

        CreateSlot(
            prefab, parent,
            EquipmentSlot.Ring2,
            "Ring 2",
            new Vector2(96, -24)
        );

        CreateSlot(
            prefab, parent,
            EquipmentSlot.Boots,
            "Boots",
            new Vector2(0, -108)
        );

        Debug.Log(
            "[Equipment] All 8 equipment slots generated!"
        );

        EditorUtility.DisplayDialog(
            "Equipment Generator",
            "Equipment slots generated successfully!",
            "OK"
        );
    }

    private static void CreateSlot(
        GameObject prefab,
        Transform parent,
        EquipmentSlot slotType,
        string label,
        Vector2 position)
    {
        GameObject obj =
            (GameObject)PrefabUtility.InstantiatePrefab(
                prefab,
                parent
            );

        Undo.RegisterCreatedObjectUndo(
            obj,
            "Create Equipment Slot"
        );

        obj.name = slotType + "Slot";

        RectTransform rect =
            obj.GetComponent<RectTransform>();

        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);

        rect.sizeDelta = new Vector2(64, 64);
        rect.anchoredPosition = position;
        rect.localScale = Vector3.one;

        // Create slot label.

        GameObject labelObject = new GameObject(
            "SlotLabel",
            typeof(RectTransform),
            typeof(TextMeshProUGUI)
        );

        labelObject.transform.SetParent(
            obj.transform,
            false
        );

        RectTransform labelRect =
            labelObject.GetComponent<RectTransform>();

        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;

        labelRect.offsetMin = new Vector2(3, 3);
        labelRect.offsetMax = new Vector2(-3, -3);

        TextMeshProUGUI text =
            labelObject.GetComponent<TextMeshProUGUI>();

        text.text = label;
        text.fontSize = 10;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color32(160, 168, 180, 255);
        text.raycastTarget = false;

        // Add equipment component.

        EquipmentSlotUI equipmentUI =
            Undo.AddComponent<EquipmentSlotUI>(obj);

        SerializedObject serialized =
            new SerializedObject(equipmentUI);

        serialized.FindProperty("equipmentSlot")
            .intValue = (int)slotType;

        serialized.FindProperty("slotLabel")
            .objectReferenceValue = text;

        serialized.ApplyModifiedProperties();

        EditorUtility.SetDirty(obj);
    }
}