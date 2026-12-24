using System;
using UnityEngine;

[Serializable]
public class QuestRoomRule
{
    [Tooltip("Unique content ID within this expedition.")]
    public string contentId;

    [Tooltip("Room prefab with a Room component.")]
    public GameObject roomPrefab;

    public QuestContentRules requirements =
        new QuestContentRules();

    [Range(0f, 100f)]
    public float spawnChance = 100f;
}

public enum DungeonEntryMode
{
    Auto = 0,
    HubTickets = 1,
    Unlimited = 2,
    StoryQuest = 3
}

[CreateAssetMenu(
    fileName = "QuestDungeonProfile",
    menuName = "Quests/Dungeon Profile")]
public class QuestDungeonProfile : ScriptableObject
{
    [Tooltip("Stable unique ID.")]
    public string profileId;

    [Header("Map selection")]
    public string mapName;

    [TextArea(3, 10)]
    public string description;

    public Sprite mapPreview;

    public string DisplayName =>
        string.IsNullOrWhiteSpace(mapName)
            ? profileId
            : mapName;

    // ==============================
    // HUB ENTRY
    // ==============================

    [Header("HUB entry")]
    public DungeonEntryMode entryMode =
        DungeonEntryMode.Auto;

    public DungeonEntryMode EffectiveEntryMode
    {
        get
        {
            if (string.Equals(
                profileId,
                "forest",
                StringComparison.OrdinalIgnoreCase))
                return DungeonEntryMode.Unlimited;

            if (entryMode == DungeonEntryMode.Auto)
            {
                return entryRequirements != null &&
                       entryRequirements.HasConditions
                    ? DungeonEntryMode.StoryQuest
                    : DungeonEntryMode.HubTickets;
            }

            return entryMode;
        }
    }

    public bool UsesHubEntryTickets =>
        EffectiveEntryMode ==
        DungeonEntryMode.HubTickets;

    public bool RequiresStoryAccess =>
        EffectiveEntryMode ==
        DungeonEntryMode.StoryQuest;

    // ==============================
    // MAP TIERS
    // ==============================

    [Header("Map Tiers")]
    public MapTierProgression tierProgression =
        new MapTierProgression();

    // ==============================
    // ENCOUNTERS
    // ==============================

    [Header("Encounter Pool")]
    public EncounterPoolEntry[] encounterPool =
        Array.Empty<EncounterPoolEntry>();

    // ==============================
    // NEXT DUNGEONS
    // ==============================

    [Header("Next Dungeon Pool")]
    public NextDungeonPoolEntry[] nextDungeonPool =
        Array.Empty<NextDungeonPoolEntry>();

    // ==============================
    // QUEST GENERATION
    // ==============================

    [Header("Generation / requirements")]

    [Tooltip("Personal requirements for StoryQuest entry.")]
    public QuestContentRules entryRequirements =
        new QuestContentRules();

    public GameObject[] roomVariants =
        Array.Empty<GameObject>();

    public QuestRoomRule[] questRooms =
        Array.Empty<QuestRoomRule>();

    public bool includeDefaultQuestRooms = true;

    // ==============================
    // BIOME PREFABS
    // ==============================

    [Header("Biome prefab overrides")]
    public GameObject startingRoomPrefab;
    public GameObject teleportationRoomPrefab;
    public GameObject horizontalCorridorPrefab;
    public GameObject verticalCorridorPrefab;

    // ==============================
    // GENERATION SETTINGS
    // ==============================

    [Header("Biome generator settings")]
    public bool overrideGenerationSettings;

    [Range(1, 100)]
    public int minRooms = 5;

    [Range(1, 100)]
    public int maxRooms = 15;

    [Range(2, 64)]
    public int maxRoomDistanceFromStart = 4;

    [Range(5, 64)]
    public int gridSizeX = 10;

    [Range(5, 64)]
    public int gridSizeY = 10;

    [Range(0f, 100f)]
    public float extraConnectionChance = 35f;

    [Min(0.01f)]
    public float roomWidth = 30f;

    [Min(0.01f)]
    public float roomHeight = 20f;

    [Min(0.01f)]
    public float corridorWidth = 15f;

    [Min(0.01f)]
    public float corridorHeight = 10f;

    // ==============================
    // BLACK FILLER
    // ==============================

    [Header("Black filler")]
    public bool generateBlackRooms = true;

    [Range(0, 32)]
    public int blackBorderSize = 4;

    // ==============================
    // TIER AND MODE VALIDATION
    // ==============================

    public bool SupportsExpedition(
        DungeonTier tier,
        ExpeditionMode mode)
    {
        if (!IsValidId)
            return false;

        if (!DungeonExpeditionRoller.IsValidRun(
            tier, mode, 1))
            return false;

        // Story maps remain separate from
        // normal tier progression.

        if (RequiresStoryAccess)
        {
            return tier == DungeonTier.T1 &&
                   mode == ExpeditionMode.Normal;
        }

        if (mode == ExpeditionMode.Depth)
        {
            return tier == DungeonTier.T3 &&
                   tierProgression != null &&
                   tierProgression.enableDepthMode;
        }

        return true;
    }

    public bool IsTierUnlocked(
        DungeonTier tier,
        long tier1Completions,
        long tier2Completions)
    {
        if (!SupportsExpedition(
            tier, ExpeditionMode.Normal))
            return false;

        if (tier == DungeonTier.T1)
            return true;

        return tierProgression != null &&
            tierProgression.IsTierUnlocked(
                tier,
                tier1Completions,
                tier2Completions
            );
    }

    // ==============================
    // GENERATOR VALIDATION
    // ==============================

    private static bool ValidSize(float value)
    {
        return !float.IsNaN(value) &&
               !float.IsInfinity(value) &&
               value >= 0.01f &&
               value <= 10000f;
    }

    public bool TryValidateGenerationOverrides(
        out string reason)
    {
        reason = null;

        if (startingRoomPrefab != null &&
            (startingRoomPrefab.GetComponent<Room>() == null ||
             startingRoomPrefab.transform.Find(
                 "PlayerSpawnPoint") == null))
        {
            reason =
                "Invalid starting room prefab " +
                "(Room and PlayerSpawnPoint required).";

            return false;
        }

        if (teleportationRoomPrefab != null &&
            teleportationRoomPrefab.GetComponent<Room>() == null)
        {
            reason =
                "Invalid teleportation room prefab " +
                "(Room required).";

            return false;
        }

        if (!overrideGenerationSettings)
            return true;

        if (minRooms < 1 ||
            maxRooms < minRooms ||
            maxRooms > 100 ||
            gridSizeX < 5 ||
            gridSizeX > 64 ||
            gridSizeY < 5 ||
            gridSizeY > 64 ||
            maxRoomDistanceFromStart < 2 ||
            maxRoomDistanceFromStart > 64 ||
            float.IsNaN(extraConnectionChance) ||
            extraConnectionChance < 0f ||
            extraConnectionChance > 100f ||
            !ValidSize(roomWidth) ||
            !ValidSize(roomHeight) ||
            !ValidSize(corridorWidth) ||
            !ValidSize(corridorHeight) ||
            blackBorderSize < 0 ||
            blackBorderSize > 32)
        {
            reason = "Invalid biome generator settings.";
            return false;
        }

        return true;
    }

    public bool IsValidId =>
        ItemDatabase.IsValidItemId(profileId);

    // ==============================
    // EDITOR PREVIEW
    // ==============================

#if UNITY_EDITOR

    [Header("Expedition Debug Preview")]

    public DungeonTier previewTier = DungeonTier.T1;

    public ExpeditionMode previewMode =
        ExpeditionMode.Normal;

    [Min(1)]
    public int previewDepth = 1;

    public int previewSeed = 12345;

    [ContextMenu("Debug/Preview Expedition Roll")]
    private void PreviewExpeditionRoll()
    {
        if (!SupportsExpedition(
            previewTier, previewMode) ||
            !DungeonExpeditionRoller.IsValidRun(
                previewTier, previewMode, previewDepth))
        {
            Debug.LogWarning(
                "[Expedition] Invalid tier or mode.",
                this
            );

            return;
        }

        var random =
            new System.Random(previewSeed);

        EncounterProfile encounter =
            DungeonExpeditionRoller.RollEncounter(
                this,
                previewTier,
                previewMode,
                previewDepth,
                random
            );

        QuestDungeonProfile[] nextMaps =
            DungeonExpeditionRoller.RollNextMaps(
                this,
                previewTier,
                previewMode,
                previewDepth,
                random,

                // Preview only: simulate unlocked tiers.
                (profile, tier) => true
            );

        Debug.Log(
            $"[Expedition] {DisplayName} | " +
            $"{previewTier} | {previewMode} | " +
            $"Depth {previewDepth}",
            this
        );

        Debug.Log(
            "[Expedition] Encounter: " +
            (encounter != null
                ? encounter.DisplayName
                : "No eligible encounter"),
            this
        );

        for (int i = 0; i < nextMaps.Length; i++)
        {
            Debug.Log(
                $"[Expedition] Portal {i + 1}: " +
                nextMaps[i].DisplayName,
                this
            );
        }

        if (nextMaps.Length == 0)
        {
            Debug.LogWarning(
                "[Expedition] No eligible next maps.",
                this
            );
        }
    }

#endif
}