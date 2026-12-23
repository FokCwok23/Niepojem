using TMPro;
using UnityEngine;
using UnityEngine.UI;

// This scene template owns its appearance. QuestUI only chooses a template,
// positions its instance and decides when it should be visible.
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class QuestMarkerView : MonoBehaviour
{
    [Header("Visual")]
    public Image markerImage;
    public TMP_Text fallbackLabel;

    [Header("Position")]
    [Tooltip("Offset from the NPC prompt anchor, measured in Canvas units.")]
    public Vector2 screenOffset = new Vector2(0f, 42f);

    public RectTransform Rect => (RectTransform)transform;

    public bool IsConfigured => markerImage != null &&
        markerImage.transform.IsChildOf(transform) &&
        (fallbackLabel == null || fallbackLabel.transform.IsChildOf(transform));

    public void RefreshVisual()
    {
        if (markerImage == null) return;

        bool hasSprite = markerImage.sprite != null;
        markerImage.enabled = hasSprite;
        if (fallbackLabel != null)
            fallbackLabel.enabled = !hasSprite;
    }
}
