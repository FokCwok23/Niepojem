using System;
using UnityEngine;
using Unity.Netcode;

[Serializable]
public class HUBStructureVisualData
{
    [Header("Level")]
    public HUBStructureLevel level =
        HUBStructureLevel.Ruins;

    [Header("Visual")]
    public Sprite sprite;

    public GameObject visualPrefab;

    [Header("Transform")]
    public Vector3 localPosition = Vector3.zero;

    public Vector3 localRotation = Vector3.zero;

    public Vector3 localScale = Vector3.one;

    [Header("UI")]
    public Sprite previewIcon;

    [TextArea(2, 5)]
    public string levelDescription;

    public bool HasSprite => sprite != null;

    public bool HasPrefab => visualPrefab != null;

    public bool HasVisual => HasSprite || HasPrefab;

    public HUBStructureVisualData()
    {
    }

    public HUBStructureVisualData(
        HUBStructureLevel level)
    {
        this.level = level;
    }

    public Sprite GetPreviewIcon()
    {
        if (previewIcon != null)
            return previewIcon;

        return sprite;
    }

    public bool IsValid()
    {
        return Validate(out _);
    }

    public bool Validate(out string error)
    {
        error = string.Empty;

        if (!HUBStructureConstants.IsValidVisualLevel(
            level))
        {
            error = "Invalid visual level.";
            return false;
        }

        if (HasSprite && HasPrefab)
        {
            error =
                "Assign a sprite OR a visual prefab, not both.";

            return false;
        }

        if (!IsFiniteVector(localPosition) ||
            !IsFiniteVector(localRotation) ||
            !IsFiniteVector(localScale))
        {
            error = "Invalid visual transform.";
            return false;
        }

        if (localScale.x <= 0f ||
            localScale.y <= 0f ||
            localScale.z <= 0f)
        {
            error = "Visual scale must be positive.";
            return false;
        }

        if (visualPrefab != null)
        {
            NetworkObject networkObject =
                visualPrefab.GetComponentInChildren<
                    NetworkObject
                >(true);

            if (networkObject != null)
            {
                error =
                    "Visual prefab cannot contain NetworkObject.";

                return false;
            }

            NetworkBehaviour networkBehaviour =
                visualPrefab.GetComponentInChildren<
                    NetworkBehaviour
                >(true);

            if (networkBehaviour != null)
            {
                error =
                    "Visual prefab cannot contain NetworkBehaviour.";

                return false;
            }
        }

        return true;
    }

    private static bool IsFiniteVector(Vector3 value)
    {
        return IsFinite(value.x) &&
               IsFinite(value.y) &&
               IsFinite(value.z);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) &&
               !float.IsInfinity(value);
    }
}