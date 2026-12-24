using UnityEngine;

[DisallowMultipleComponent]
public class EncounterRoomLayout : MonoBehaviour
{
    [Header("Required spawn markers")]
    public Transform playerSpawnPoint;
    public Transform nextPortal1;
    public Transform nextPortal2;
    public Transform nextPortal3;
    public Transform extractionPortal;

    [Header("Depth Mode only")]
    public Transform depthPortal;

    public Transform GetNextPortal(int slot)
    {
        switch (slot)
        {
            case 0: return nextPortal1;
            case 1: return nextPortal2;
            case 2: return nextPortal3;
            default: return null;
        }
    }

    public bool TryValidate(out string reason) => TryValidate(false, out reason);

    public bool TryValidate(bool requireDepthPortal, out string reason)
    {
        if (requireDepthPortal && depthPortal == null)
        {
            reason = name + ": missing Depth Portal marker.";
            return false;
        }

        string[] labels = { "Player Spawn Point", "Next Portal 1", "Next Portal 2",
            "Next Portal 3", "Extraction Portal", "Depth Portal" };
        Transform[] markers = { playerSpawnPoint, nextPortal1, nextPortal2,
            nextPortal3, extractionPortal, depthPortal };

        int count = depthPortal != null ? 6 : 5;
        Vector3[] positions = new Vector3[count];

        for (int i = 0; i < count; i++)
        {
            Transform marker = markers[i];
            if (marker == null || marker == transform || !marker.IsChildOf(transform))
            {
                reason = name + ": " + labels[i] +
                    " must reference a child of this room prefab.";
                return false;
            }

            // Use room-relative coordinates built from the serialized local
            // transforms. This also works for nested children in prefab assets.
            positions[i] = GetRoomPosition(marker);

            for (int j = 0; j < i; j++)
            {
                if (marker == markers[j])
                {
                    reason = name + ": " + labels[j] + " and " + labels[i] +
                        " reference the SAME Transform (" + marker.name + ").";
                    return false;
                }

                float distance = Vector2.Distance(
                    (Vector2)positions[j], (Vector2)positions[i]);

                if (distance < 0.01f)
                {
                    reason = $"{name}: {labels[j]} ({markers[j].name}) at " +
                        $"{positions[j].ToString("F4")} overlaps {labels[i]} " +
                        $"({marker.name}) at {positions[i].ToString("F4")}. " +
                        $"XY distance: {distance:F4}. Positions relative to room.";
                    return false;
                }
            }
        }

        reason = null;
        return true;
    }

    private Vector3 GetRoomPosition(Transform marker)
    {
        Vector3 result = Vector3.zero;
        Transform current = marker;

        while (current != transform)
        {
            result = current.localPosition +
                current.localRotation * Vector3.Scale(current.localScale, result);
            current = current.parent;
        }

        return result;
    }

    [ContextMenu("Debug/Validate Spawn Markers")]
    private void DebugValidateMarkers()
    {
        if (!TryValidate(depthPortal != null, out string reason))
        {
            Debug.LogError("[Encounter markers] " + reason, this);
            return;
        }

        Debug.Log("[Encounter markers] " + name +
            ": all assigned markers are valid and separated.", this);
    }
}
