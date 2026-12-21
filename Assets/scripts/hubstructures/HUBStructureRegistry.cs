using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class HUBStructureRegistry : MonoBehaviour
{
    [Header("Database")]
    [SerializeField]
    private HUBStructureDatabase database;

    [Header("Scene Structures")]
    [SerializeField]
    private List<HUBStructure> structures =
        new List<HUBStructure>();

    [SerializeField]
    private bool autoCollectStructures = true;

    public HUBStructureDatabase Database => database;

    public IReadOnlyList<HUBStructure> Structures =>
        structures;

    private void Awake()
    {
        if (autoCollectStructures)
        {
            RefreshRegistry();
        }
    }

    public void RefreshRegistry()
    {
        structures.Clear();

        HUBStructure[] found =
            FindObjectsByType<HUBStructure>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None
            );

        foreach (HUBStructure structure in found)
        {
            if (structure == null ||
                structure.gameObject.scene != gameObject.scene)
                continue;

            structures.Add(structure);
        }

        structures.Sort(
            (a, b) => string.CompareOrdinal(
                a.StructureId,
                b.StructureId
            )
        );
    }

    public HUBStructure GetStructure(string structureId)
    {
        if (structures == null ||
            !HUBStructureConstants.IsValidId(structureId))
            return null;

        HUBStructure result = null;

        foreach (HUBStructure structure in structures)
        {
            if (structure == null ||
                structure.StructureId != structureId)
                continue;

            if (result != null)
            {
                Debug.LogError(
                    $"Duplicate scene structure: {structureId}"
                );

                return null;
            }

            result = structure;
        }

        return result;
    }

    public HUBStructure GetStructure(
        CraftingStationType stationType)
    {
        if (database == null)
            return null;

        HUBStructureData data =
            database.GetStructure(stationType);

        return data != null
            ? GetStructure(data.StructureId)
            : null;
    }

    public HUBStructure GetNearestStructure(
        Transform player,
        bool ruinsOnly = false)
    {
        if (player == null)
            return null;

        HUBStructure nearest = null;

        float nearestDistance = float.MaxValue;

        foreach (HUBStructure structure in structures)
        {
            if (structure == null ||
                !structure.IsConfigurationValid() ||
                !structure.IsInRange(player))
                continue;

            if (ruinsOnly && structure.IsBuilt)
                continue;

            float distance = Vector2.Distance(
                player.position,
                structure.InteractionPoint.position
            );

            if (distance >= nearestDistance)
                continue;

            nearest = structure;
            nearestDistance = distance;
        }

        return nearest;
    }

    public bool Validate(out string error)
    {
        error = string.Empty;

        if (database == null)
        {
            error = "Missing HUBStructureDatabase.";
            return false;
        }

        if (!database.Validate(out string databaseError))
        {
            error = databaseError;
            return false;
        }

        HashSet<string> ids =
            new HashSet<string>();

        foreach (HUBStructure structure in structures)
        {
            if (structure == null ||
                !structure.IsConfigurationValid())
            {
                error = "Invalid scene structure.";
                return false;
            }

            if (structure.gameObject.scene != gameObject.scene)
            {
                error = "Structure belongs to another scene.";
                return false;
            }

            if (!ids.Add(structure.StructureId))
            {
                error =
                    $"Duplicate structure: " +
                    structure.StructureId;

                return false;
            }

            if (database.GetStructure(
                structure.StructureId) != structure.Data)
            {
                error =
                    $"Unregistered structure: " +
                    structure.StructureId;

                return false;
            }
        }

        foreach (HUBStructureData data in database.Structures)
        {
            if (GetStructure(data.StructureId) == null)
            {
                error =
                    $"Missing scene structure: " +
                    data.StructureId;

                return false;
            }
        }

        return true;
    }

    [ContextMenu("Collect Scene Structures")]
    private void CollectSceneStructures()
    {
        RefreshRegistry();

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif

        Debug.Log(
            $"[HUB Registry] Collected " +
            $"{structures.Count} structures.",
            this
        );
    }

    [ContextMenu("Validate Registry")]
    private void ValidateRegistry()
    {
        if (Validate(out string error))
        {
            Debug.Log(
                "[HUB Registry] VALID.",
                this
            );
        }
        else
        {
            Debug.LogError(
                $"[HUB Registry] INVALID: {error}",
                this
            );
        }
    }
}