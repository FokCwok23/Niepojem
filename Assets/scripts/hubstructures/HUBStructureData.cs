using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "NewHUBStructure",
    menuName = "HUB/Structure Data",
    order = 0)]
public class HUBStructureData : ScriptableObject
{
    // ==============================
    // IDENTITY
    // ==============================

    [Header("Identity")]
    [SerializeField]
    private string structureId;

    [SerializeField]
    private string displayName;

    [SerializeField]
    private HUBStructureType structureType =
        HUBStructureType.CraftingStation;

    [SerializeField, TextArea(3, 8)]
    private string description;

    [SerializeField]
    private Sprite icon;

    // ==============================
    // CRAFTING STATION
    // ==============================

    [Header("Crafting Station")]
    [SerializeField]
    private CraftingStationType craftingStationType =
        CraftingStationType.EssenceExtractor;

    // ==============================
    // BLUEPRINT
    // ==============================

    [Header("Blueprint")]
    [SerializeField]
    private bool requiresBlueprint = true;

    [SerializeField]
    private string blueprintId;

    // ==============================
    // NPC
    // ==============================

    [Header("Assigned NPC")]
    [SerializeField]
    private bool requiresNPC = true;

    [SerializeField]
    private string assignedNpcId;

    [SerializeField]
    private string assignedNpcName;

    [SerializeField]
    private Sprite assignedNpcIcon;

    // ==============================
    // PROGRESSION
    // ==============================

    [Header("Progression")]
    [SerializeField]
    private bool canBeUpgraded = true;

    [SerializeField, Range(0, 3)]
    private int maxLevel = 3;

    // ==============================
    // INTERACTION
    // ==============================

    [Header("Interaction")]
    [SerializeField, Range(0.5f, 10f)]
    private float interactionRange = 3f;

    // ==============================
    // VISUALS
    // ==============================

    [Header("Visuals")]
    [SerializeField]
    private List<HUBStructureVisualData> visuals =
        new List<HUBStructureVisualData>
        {
            new HUBStructureVisualData(
                HUBStructureLevel.Ruins
            ),

            new HUBStructureVisualData(
                HUBStructureLevel.Level0
            ),

            new HUBStructureVisualData(
                HUBStructureLevel.Level1
            ),

            new HUBStructureVisualData(
                HUBStructureLevel.Level2
            ),

            new HUBStructureVisualData(
                HUBStructureLevel.Level3
            )
        };

    // ==============================
    // PUBLIC PROPERTIES
    // ==============================

    public string StructureId => structureId;

    public string DisplayName => displayName;

    public HUBStructureType StructureType =>
        structureType;

    public string Description => description;

    public Sprite Icon => icon;

    public bool IsCraftingStation =>
        structureType == HUBStructureType.CraftingStation;

    public CraftingStationType StationType =>
        craftingStationType;

    public bool RequiresBlueprint =>
        requiresBlueprint;

    public string BlueprintId => blueprintId;

    public bool RequiresNPC => requiresNPC;

    public string AssignedNpcId => assignedNpcId;

    public string AssignedNpcName => assignedNpcName;

    public Sprite AssignedNpcIcon => assignedNpcIcon;

    public bool CanBeUpgraded => canBeUpgraded;

    public int MaxLevel =>
        canBeUpgraded ? maxLevel : 0;

    public float InteractionRange =>
        interactionRange;

    public IReadOnlyList<HUBStructureVisualData> Visuals =>
        visuals;

    // ==============================
    // PROGRESSION
    // ==============================

    public bool CanUpgradeFrom(int currentLevel)
    {
        if (!canBeUpgraded)
            return false;

        if (!HUBStructureConstants.IsValidBuiltLevel(
            currentLevel))
            return false;

        return currentLevel < MaxLevel;
    }

    public bool IsValidLevel(int level)
    {
        return level >= 0 &&
               level <= MaxLevel &&
               HUBStructureConstants.IsValidBuiltLevel(
                   level
               );
    }

    // ==============================
    // VISUALS
    // ==============================

    public HUBStructureVisualData GetVisual(
        HUBStructureLevel level)
    {
        if (visuals == null ||
            !HUBStructureConstants.IsValidVisualLevel(
                level))
            return null;

        HUBStructureVisualData result = null;

        foreach (HUBStructureVisualData visual in visuals)
        {
            if (visual == null ||
                visual.level != level)
                continue;

            if (result != null)
            {
                // Duplicate visual level.
                return null;
            }

            result = visual;
        }

        return result;
    }

    public HUBStructureVisualData GetVisual(
        bool isBuilt,
        CraftingStationLevel stationLevel)
    {
        if (!isBuilt)
        {
            return GetVisual(
                HUBStructureLevel.Ruins
            );
        }

        if (!IsValidLevel((int)stationLevel))
            return null;

        return GetVisual(
            (HUBStructureLevel)(int)stationLevel
        );
    }

    public Sprite GetPreviewIcon(
        HUBStructureLevel level)
    {
        HUBStructureVisualData visual =
            GetVisual(level);

        if (visual != null)
        {
            Sprite preview =
                visual.GetPreviewIcon();

            if (preview != null)
                return preview;
        }

        return icon;
    }

    public string GetLevelDescription(
        HUBStructureLevel level)
    {
        HUBStructureVisualData visual =
            GetVisual(level);

        if (visual != null &&
            !string.IsNullOrWhiteSpace(
                visual.levelDescription))
        {
            return visual.levelDescription;
        }

        if (level == HUBStructureLevel.Ruins)
            return "This structure requires restoration.";

        return $"Structure Level {(int)level}";
    }

    // ==============================
    // BLUEPRINT
    // ==============================

    public bool MatchesBlueprint(string id)
    {
        return requiresBlueprint &&
               HUBStructureConstants.IsValidId(id) &&
               string.Equals(
                   blueprintId,
                   id,
                   StringComparison.Ordinal
               );
    }

    // ==============================
    // NPC
    // ==============================

    public bool MatchesNPC(string npcId)
    {
        return requiresNPC &&
               HUBStructureConstants.IsValidId(npcId) &&
               string.Equals(
                   assignedNpcId,
                   npcId,
                   StringComparison.Ordinal
               );
    }

    // ==============================
    // VALIDATION
    // ==============================

    public bool IsValid()
    {
        return Validate(out _);
    }

    public bool Validate(out string error)
    {
        error = string.Empty;

        if (!HUBStructureConstants.IsValidId(
            structureId))
        {
            error = "Invalid Structure ID.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            error = "Missing structure display name.";
            return false;
        }

        if (!HUBStructureConstants.IsValidStructureType(
            structureType))
        {
            error = "Invalid structure type.";
            return false;
        }

        if (IsCraftingStation &&
            !Enum.IsDefined(
                typeof(CraftingStationType),
                craftingStationType))
        {
            error = "Invalid crafting station type.";
            return false;
        }

        if (requiresBlueprint &&
            !HUBStructureConstants.IsValidId(
                blueprintId))
        {
            error = "Invalid Blueprint ID.";
            return false;
        }

        if (requiresNPC)
        {
            if (!HUBStructureConstants.IsValidId(
                assignedNpcId))
            {
                error = "Invalid assigned NPC ID.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(
                assignedNpcName))
            {
                error = "Missing assigned NPC name.";
                return false;
            }
        }

        if (!HUBStructureConstants.IsValidBuiltLevel(
            maxLevel))
        {
            error = "Invalid maximum level.";
            return false;
        }

        if (canBeUpgraded && maxLevel < 1)
        {
            error =
                "Upgradeable structure requires max level >= 1.";

            return false;
        }

        if (IsCraftingStation &&
            (!canBeUpgraded || maxLevel != 3))
        {
            error =
                "Crafting stations must support levels 0-3.";

            return false;
        }

        if (!HUBStructureConstants.IsValidInteractionRange(
            interactionRange))
        {
            error = "Invalid interaction range.";
            return false;
        }

        if (visuals == null || visuals.Count == 0)
        {
            error = "Missing structure visual definitions.";
            return false;
        }

        HashSet<HUBStructureLevel> registeredLevels =
            new HashSet<HUBStructureLevel>();

        foreach (HUBStructureVisualData visual in visuals)
        {
            if (visual == null)
            {
                error = "Null visual definition.";
                return false;
            }

            if (!visual.Validate(out string visualError))
            {
                error =
                    $"Visual {visual.level}: {visualError}";

                return false;
            }

            if (!registeredLevels.Add(visual.level))
            {
                error =
                    $"Duplicate visual level: {visual.level}";

                return false;
            }
        }

        for (int level = -1;
             level <= MaxLevel;
             level++)
        {
            if (!registeredLevels.Contains(
                (HUBStructureLevel)level))
            {
                error =
                    $"Missing visual definition for level {level}.";

                return false;
            }
        }

        return true;
    }

    // ==============================
    // EDITOR TOOLS
    // ==============================

    [ContextMenu("Validate Structure Data")]
    private void ValidateStructureData()
    {
        if (Validate(out string error))
        {
            Debug.Log(
                $"[HUBStructureData] VALID: {structureId}",
                this
            );

            foreach (HUBStructureVisualData visual in visuals)
            {
                if (!visual.HasVisual)
                {
                    Debug.LogWarning(
                        $"[HUBStructureData] {structureId}: " +
                        $"No graphic assigned for {visual.level}.",
                        this
                    );
                }
            }
        }
        else
        {
            Debug.LogError(
                $"[HUBStructureData] INVALID: " +
                $"{structureId}. {error}",
                this
            );
        }
    }

    [ContextMenu("Add Missing Visual Levels")]
    private void AddMissingVisualLevels()
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(
            this,
            "Add Missing Visual Levels"
        );
#endif

        if (visuals == null)
        {
            visuals =
                new List<HUBStructureVisualData>();
        }

        for (int i = -1; i <= 3; i++)
        {
            HUBStructureLevel level =
                (HUBStructureLevel)i;

            bool exists = false;

            foreach (HUBStructureVisualData visual in visuals)
            {
                if (visual != null &&
                    visual.level == level)
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
            {
                visuals.Add(
                    new HUBStructureVisualData(level)
                );
            }
        }

        visuals.Sort(
            (a, b) =>
            {
                if (a == null && b == null)
                    return 0;

                if (a == null)
                    return 1;

                if (b == null)
                    return -1;

                return ((int)a.level).CompareTo(
                    (int)b.level
                );
            }
        );

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif

        Debug.Log(
            $"[HUBStructureData] Visual levels updated: " +
            structureId,
            this
        );
    }
}