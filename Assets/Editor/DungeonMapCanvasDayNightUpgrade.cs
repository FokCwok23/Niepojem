#if UNITY_EDITOR
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class DungeonMapCanvasDayNightUpgrade
{
    [MenuItem("Tools/Expedition/Upgrade Map Selection Canvas (Day and Night)")]
    private static void Upgrade()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[Day/Night] Exit Play Mode first.");
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        DungeonMapSelectionUI view = Selection.activeGameObject != null
            ? Selection.activeGameObject.GetComponentInParent<DungeonMapSelectionUI>(true) : null;
        if (view == null || view.gameObject.scene != scene)
        {
            view = null;
            foreach (var candidate in Object.FindObjectsByType<DungeonMapSelectionUI>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (candidate.gameObject.scene != scene) continue;
                if (view != null)
                {
                    Debug.LogError("[Day/Night] More than one Map Selection Canvas. Select the intended canvas in Hierarchy.");
                    return;
                }
                view = candidate;
            }
        }
        if (view == null || !view.gameObject.scene.IsValid())
        {
            Debug.LogError("[Day/Night] Open Menu scene and select DungeonMapCanvas in Hierarchy.");
            return;
        }

        if (view.dayButton != null && view.nightButton != null && view.timePreview != null)
        {
            Debug.Log("[Day/Night] Controls are already assigned; nothing changed.", view);
            Selection.activeGameObject = view.dayButton.gameObject;
            return;
        }
        if (view.dayButton != null || view.nightButton != null || view.timePreview != null)
        {
            Debug.LogError("[Day/Night] A partial manual setup already exists. Finish assigning references or remove only the unfinished controls before using this tool.", view);
            return;
        }

        var panel = view.tierOptionsPanel != null ? view.tierOptionsPanel.transform as RectTransform : null;
        if (panel == null || view.tier1Button == null || view.tier2Button == null ||
            view.tier3Button == null || view.normalModeButton == null ||
            view.depthModeButton == null || view.expeditionProgress == null)
        {
            Debug.LogError("[Day/Night] Missing tier/mode UI. Install the previous Tiers and Depth Canvas upgrade first.", view);
            return;
        }
        if (panel.GetComponent<LayoutGroup>() != null)
        {
            Debug.LogError("[Day/Night] This is a custom layout-group panel. No changes were made.", view);
            return;
        }

        RectTransform[] existing =
        {
            view.tier1Button.transform as RectTransform, view.tier2Button.transform as RectTransform,
            view.tier3Button.transform as RectTransform, view.normalModeButton.transform as RectTransform,
            view.depthModeButton.transform as RectTransform, view.expeditionProgress.rectTransform
        };
        var used = new HashSet<Transform>();
        foreach (var rect in existing)
        {
            if (rect == null || rect.parent != panel || !used.Add(rect))
            {
                Debug.LogError("[Day/Night] Existing controls do not match the generated tier panel; no changes made.", view);
                return;
            }
        }
        // Avoid overlapping a custom control or accidentally duplicating prior controls.
        foreach (Transform child in panel)
        {
            if (!used.Contains(child))
            {
                Debug.LogError("[Day/Night] Additional element in ExpeditionOptions: " + child.name +
                    ". This is a custom/partially updated layout; no changes made.", view);
                return;
            }
        }

        TMP_Text sample = view.normalModeButton.GetComponentInChildren<TMP_Text>(true);
        if (sample == null) sample = view.expeditionProgress;
        if (!EditorUtility.DisplayDialog("Install Day / Night Buttons",
            "The original tier and mode buttons and the progress label will be resized within ExpeditionOptions to fit a third row. Other panels, references and artwork are preserved. Undo is supported.",
            "Upgrade Canvas", "Cancel"))
            return;

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Install Day and Night controls");
        Undo.RecordObject(view, "Assign day/night controls");
        foreach (var rect in existing) Undo.RecordObject(rect, "Reposition option");
        Undo.RecordObject(view.expeditionProgress, "Fit progress text");

        // Existing generated panel: 3 tiers; 2 modes; new day/night row; 4 lines of progress.
        SetRect(existing[0], new Vector2(0f, .83f), new Vector2(.32f, 1f));
        SetRect(existing[1], new Vector2(.34f, .83f), new Vector2(.66f, 1f));
        SetRect(existing[2], new Vector2(.68f, .83f), new Vector2(1f, 1f));
        SetRect(existing[3], new Vector2(0f, .64f), new Vector2(.49f, .81f));
        SetRect(existing[4], new Vector2(.51f, .64f), new Vector2(1f, .81f));
        SetRect(existing[5], new Vector2(.01f, 0f), new Vector2(.99f, .43f));
        view.expeditionProgress.enableAutoSizing = true;
        view.expeditionProgress.fontSizeMin = Mathf.Min(view.expeditionProgress.fontSizeMin, 12f);
        view.expeditionProgress.fontSizeMax = Mathf.Max(view.expeditionProgress.fontSizeMin, view.expeditionProgress.fontSizeMax);

        view.dayButton = CreateButton(panel, "DayButton", "Day", view.normalModeButton, sample,
            new Vector2(0f, .45f), new Vector2(.32f, .62f));
        view.nightButton = CreateButton(panel, "NightButton", "Night", view.normalModeButton, sample,
            new Vector2(.34f, .45f), new Vector2(.66f, .62f));

        var status = CreateRect(panel, "TimeStatus", new Vector2(.68f, .45f), new Vector2(1f, .62f));
        CreateLabel(status, "Caption", "Selected time", sample, new Vector2(0f, .50f), Vector2.one, 12f, 16f);
        view.timePreview = CreateLabel(status, "TimePreview", "Day", sample,
            Vector2.zero, new Vector2(1f, .50f), 12f, 18f);
        view.timePreview.color = view.selectedColor;

        foreach (var rect in existing) PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
        PrefabUtility.RecordPrefabInstancePropertyModifications(view.expeditionProgress);
        PrefabUtility.RecordPrefabInstancePropertyModifications(view);
        EditorUtility.SetDirty(view);
        EditorSceneManager.MarkSceneDirty(view.gameObject.scene);
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = panel.gameObject;
        Debug.Log("[Day/Night] Day, Night and Time Preview assigned. Save Menu (Ctrl+S).", view);
    }

    private static void SetRect(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static RectTransform CreateRect(Transform parent, string name, Vector2 min, Vector2 max)
    {
        var go = new GameObject(name, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        Undo.SetTransformParent(go.transform, parent, "Parent " + name);
        var rect = (RectTransform)go.transform;
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        SetRect(rect, min, max);
        var position = rect.anchoredPosition3D;
        position.z = 0f;
        rect.anchoredPosition3D = position;
        return rect;
    }

    private static TMP_Text CreateLabel(Transform parent, string name, string text, TMP_Text sample,
        Vector2 min, Vector2 max, float minFont, float maxFont)
    {
        var rect = CreateRect(parent, name, min, max);
        var label = Undo.AddComponent<TextMeshProUGUI>(rect.gameObject);
        if (sample.font != null) label.font = sample.font;
        if (sample.fontSharedMaterial != null) label.fontSharedMaterial = sample.fontSharedMaterial;
        label.color = sample.color;
        label.text = text;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.enableAutoSizing = true;
        label.fontSizeMin = minFont;
        label.fontSizeMax = maxFont;
        label.fontSize = maxFont;
        label.overflowMode = TextOverflowModes.Ellipsis;
        return label;
    }

    private static Button CreateButton(Transform parent, string name, string text,
        Button template, TMP_Text sample, Vector2 min, Vector2 max)
    {
        var rect = CreateRect(parent, name, min, max);
        var image = Undo.AddComponent<Image>(rect.gameObject);
        var templateImage = template.targetGraphic as Image;
        if (templateImage != null)
        {
            image.sprite = templateImage.sprite;
            image.color = templateImage.color;
            image.type = templateImage.type;
            image.preserveAspect = templateImage.preserveAspect;
            image.material = templateImage.material;
        }
        else image.color = new Color32(58, 50, 42, 255);
        var button = Undo.AddComponent<Button>(rect.gameObject);
        button.targetGraphic = image;
        button.transition = template.transition == Selectable.Transition.Animation
            ? Selectable.Transition.ColorTint : template.transition;
        button.colors = template.colors;
        button.spriteState = template.spriteState;
        // Do not copy persistent OnClick, navigation to old sibling buttons or behaviours.
        CreateLabel(rect, "Label", text, sample, new Vector2(.03f, .02f),
            new Vector2(.97f, .98f), 12f, 21f);
        return button;
    }
}
#endif
