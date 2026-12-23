using System;
using UnityEngine;

[Serializable]
public class QuestRoomRule
{
    [Tooltip("Unique content ID within this expedition. Same ID spawns only once.")]
    public string contentId;
    [Tooltip("Room prefab with a Room component; no NetworkObjects in the room geometry.")]
    public GameObject roomPrefab;
    public QuestContentRules requirements = new QuestContentRules();
    [Range(0f, 100f)] public float spawnChance = 100f;
}

public enum DungeonEntryMode
{
    Auto = 0,          // Old gated profiles remain story maps.
    HubTickets = 1,    // One shared HUB ticket per expedition.
    Unlimited = 2,
    StoryQuest = 3     // Every player must meet personal story access rules.
}

[CreateAssetMenu(fileName = "QuestDungeonProfile", menuName = "Quests/Dungeon Profile")]
public class QuestDungeonProfile : ScriptableObject
{
    [Tooltip("Stable unique ID. Assign this asset in RoomManager's Available Profiles.")]
    public string profileId;

    [Header("Map selection")]
    public string mapName;
    [TextArea(3, 10)] public string description;
    public Sprite mapPreview;
    public string DisplayName => string.IsNullOrWhiteSpace(mapName) ? profileId : mapName;

    [Header("HUB entry")]
    [Tooltip("Auto: Forest is unlimited, existing quest-gated profiles are StoryQuest, other maps use HUB tickets.")]
    public DungeonEntryMode entryMode = DungeonEntryMode.Auto;

    public DungeonEntryMode EffectiveEntryMode
    {
        get
        {
            if (string.Equals(profileId, "forest", StringComparison.OrdinalIgnoreCase))
                return DungeonEntryMode.Unlimited;
            if (entryMode == DungeonEntryMode.Auto)
                return entryRequirements != null && entryRequirements.HasConditions
                    ? DungeonEntryMode.StoryQuest : DungeonEntryMode.HubTickets;
            return entryMode;
        }
    }

    public bool UsesHubEntryTickets => EffectiveEntryMode == DungeonEntryMode.HubTickets;
    public bool RequiresStoryAccess => EffectiveEntryMode == DungeonEntryMode.StoryQuest;

    [Header("Generation / requirements")]
    [Tooltip("All/Any personal requirements for StoryQuest entry. Ignored for explicit normal maps.")]
    public QuestContentRules entryRequirements = new QuestContentRules();
    [Tooltip("Leave empty to use RoomManager's ordinary room prefabs.")]
    public GameObject[] roomVariants = Array.Empty<GameObject>();
    [Tooltip("Additional special room rules specific to this map profile.")]
    public QuestRoomRule[] questRooms = Array.Empty<QuestRoomRule>();
    public bool includeDefaultQuestRooms = true;

    [Header("Biome prefab overrides")]
    [Tooltip("Leave any field empty to use RoomManager's default prefab.")]
    public GameObject startingRoomPrefab;
    public GameObject teleportationRoomPrefab;
    public GameObject horizontalCorridorPrefab;
    public GameObject verticalCorridorPrefab;

    [Header("Biome generator settings")]
    [Tooltip("Enable to use the settings below instead of the RoomManager defaults.")]
    public bool overrideGenerationSettings;
    [Range(1, 100)] public int minRooms = 5;
    [Range(1, 100)] public int maxRooms = 15;
    [Range(2, 64)] public int maxRoomDistanceFromStart = 4;
    [Range(5, 64)] public int gridSizeX = 10;
    [Range(5, 64)] public int gridSizeY = 10;
    [Range(0f, 100f)] public float extraConnectionChance = 35f;
    [Min(0.01f)] public float roomWidth = 30f;
    [Min(0.01f)] public float roomHeight = 20f;
    [Min(0.01f)] public float corridorWidth = 15f;
    [Min(0.01f)] public float corridorHeight = 10f;

    [Header("Black filler")]
    public bool generateBlackRooms = true;
    [Range(0, 32)] public int blackBorderSize = 4;

    private static bool ValidSize(float value) =>
        !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0.01f && value <= 10000f;

    public bool TryValidateGenerationOverrides(out string reason)
    {
        reason = null;
        if (startingRoomPrefab != null && (startingRoomPrefab.GetComponent<Room>() == null ||
            startingRoomPrefab.transform.Find("PlayerSpawnPoint") == null))
        {
            reason = "Invalid starting room prefab (Room and PlayerSpawnPoint required).";
            return false;
        }
        if (teleportationRoomPrefab != null && teleportationRoomPrefab.GetComponent<Room>() == null)
        {
            reason = "Invalid teleportation room prefab (Room required).";
            return false;
        }
        if (!overrideGenerationSettings) return true;
        if (minRooms < 1 || maxRooms < minRooms || maxRooms > 100 ||
            gridSizeX < 5 || gridSizeX > 64 || gridSizeY < 5 || gridSizeY > 64 ||
            maxRoomDistanceFromStart < 2 || maxRoomDistanceFromStart > 64 ||
            float.IsNaN(extraConnectionChance) || extraConnectionChance < 0f || extraConnectionChance > 100f ||
            !ValidSize(roomWidth) || !ValidSize(roomHeight) ||
            !ValidSize(corridorWidth) || !ValidSize(corridorHeight) ||
            blackBorderSize < 0 || blackBorderSize > 32)
        {
            reason = "Invalid biome generator settings.";
            return false;
        }
        return true;
    }

    public bool IsValidId => ItemDatabase.IsValidItemId(profileId);
}
