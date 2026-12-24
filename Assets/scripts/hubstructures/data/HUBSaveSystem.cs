using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public readonly struct MapCompletionCounts
{
    public readonly long Tier1;
    public readonly long Tier2;
    public readonly long Tier3;

    public MapCompletionCounts(long tier1, long tier2, long tier3)
    {
        Tier1 = tier1;
        Tier2 = tier2;
        Tier3 = tier3;
    }

    public long GetCount(DungeonTier tier)
    {
        switch (tier)
        {
            case DungeonTier.T1: return Tier1;
            case DungeonTier.T2: return Tier2;
            case DungeonTier.T3: return Tier3;
            default: return 0;
        }
    }
}

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public class HUBSaveSystem : MonoBehaviour
{
    [Header("Debug")]
#if UNITY_EDITOR
    [SerializeField] private QuestDungeonProfile debugMapEntryProfile;
    [SerializeField] private long debugMapEntryAmount = 5;

    [Header("Map Progress Debug")]
    [SerializeField] private QuestDungeonProfile debugMapProgressProfile;
    [SerializeField] private DungeonTier debugMapProgressTier = DungeonTier.T1;
#endif
    [SerializeField] private bool debugLogs = true;

    private const int SaveVersion = 1;

    private readonly List<CraftingStationState> stations =
        new List<CraftingStationState>();

    private readonly Dictionary<string, StationRecord> records =
        new Dictionary<string, StationRecord>(
            StringComparer.Ordinal
        );

    private bool initialized;
    private bool initializationFailed;
    private string lastSavedJson;

    public bool IsInitialized => initialized;

    public static string SavePath =>
        Path.Combine(
            Application.persistentDataPath,
            "HUB",
            "hub_progress.json"
        );

    // ==============================
    // SAVE DATA
    // ==============================

    [Serializable]
    private class HUBSaveData
    {
        public int version = SaveVersion;

        public List<StationRecord> stations =
            new List<StationRecord>();

        public QuestProgressData questProgress = new QuestProgressData();
        public List<MapEntryRecord> mapEntries = new List<MapEntryRecord>();
        public List<MapProgressRecord> mapProgress = new List<MapProgressRecord>();
    }

    [Serializable]
    private class MapEntryRecord
    {
        public string profileId;
        public long balance;
    }

    private static bool ValidMapEntries(List<MapEntryRecord> entries)
    {
        // Old saves have no ledger. No tickets are granted automatically.
        if (entries == null) return true;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (MapEntryRecord entry in entries)
            if (entry == null || !ItemDatabase.IsValidItemId(entry.profileId) ||
                entry.balance < 0 || !ids.Add(entry.profileId))
                return false;
        return true;
    }

    [Serializable]
    private class MapProgressRecord
    {
        public string profileId;
        public long tier1Completions;
        public long tier2Completions;
        public long tier3Completions;

        // Retry protection for the latest credited floor of this map.
        public string lastCompletionId;
        public DungeonTier lastCompletionTier;
        public ExpeditionMode lastCompletionMode;

        public MapCompletionCounts Counts => new MapCompletionCounts(
            tier1Completions, tier2Completions, tier3Completions);
    }

    private static bool ValidMapProgress(List<MapProgressRecord> entries)
    {
        if (entries == null) return true;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var completionIds = new HashSet<Guid>();

        foreach (MapProgressRecord row in entries)
        {
            if (row == null ||
                !ItemDatabase.IsValidItemId(row.profileId) ||
                !ids.Add(row.profileId) ||
                row.tier1Completions < 0 ||
                row.tier2Completions < 0 ||
                row.tier3Completions < 0 ||
                !Guid.TryParseExact(row.lastCompletionId, "N", out Guid id) ||
                id == Guid.Empty ||
                !completionIds.Add(id) ||
                !DungeonExpeditionRoller.IsValidRun(
                    row.lastCompletionTier, row.lastCompletionMode, 1) ||
                row.Counts.GetCount(row.lastCompletionTier) <= 0)
                return false;
        }
        return true;
    }

    [Serializable]
    private class StationRecord
    {
        public string stationId;
        public CraftingStationType stationType;
        public CraftingStationLevel level;

        public bool blueprintUnlocked;
        public bool isBuilt;
        public bool npcUnlocked;

        public static StationRecord FromState(
            CraftingStationProgressData data)
        {
            return new StationRecord
            {
                stationId = data.stationId,
                stationType = data.stationType,
                level = data.level,
                blueprintUnlocked = data.blueprintUnlocked,
                isBuilt = data.isBuilt,
                npcUnlocked = data.npcUnlocked
            };
        }

        public CraftingStationProgressData ToState()
        {
            return new CraftingStationProgressData
            {
                stationId = stationId,
                stationType = stationType,
                level = level,
                blueprintUnlocked = blueprintUnlocked,
                isBuilt = isBuilt,
                npcUnlocked = npcUnlocked
            };
        }
    }

    // ==============================
    // INITIALIZATION
    // ==============================

    private void Update()
    {
        if (!IsHostAvailable())
        {
            if (initialized || initializationFailed)
                StopTracking();

            return;
        }

        if (initialized || initializationFailed)
            return;

        TryInitialize();
    }

    private bool IsHostAvailable()
    {
        NetworkManager manager =
            NetworkManager.Singleton;

        return manager != null &&
               manager.IsHost &&
               manager.IsListening &&
               !manager.ShutdownInProgress;
    }

    private void TryInitialize()
    {
        CraftingStationState[] found =
            FindObjectsByType<CraftingStationState>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None
            );

        List<CraftingStationState> sceneStations =
            new List<CraftingStationState>();

        HashSet<string> stationIds =
            new HashSet<string>(
                StringComparer.Ordinal
            );

        foreach (CraftingStationState station in found)
        {
            if (station.gameObject.scene !=
                gameObject.scene)
                continue;

            // Wait until all stations are network spawned.

            if (!station.IsSpawned)
                return;

            if (!station.IsConfigurationValid())
            {
                FailInitialization(
                    $"Invalid station: {station.name}"
                );

                return;
            }

            if (!stationIds.Add(station.StationId))
            {
                FailInitialization(
                    $"Duplicate station ID: {station.StationId}"
                );

                return;
            }

            sceneStations.Add(station);
        }

        if (sceneStations.Count == 0)
            return;

        if (!LoadSave())
        {
            FailInitialization(
                "Could not load HUB save. " +
                "Existing save will not be overwritten."
            );

            return;
        }

        // Validate existing records before restoring.

        foreach (CraftingStationState station in sceneStations)
        {
            if (!records.TryGetValue(
                station.StationId,
                out StationRecord record))
                continue;

            CraftingStationProgressData data =
                record.ToState();

            if (!data.IsValid() ||
                data.stationType != station.StationType ||
                !HUBStructureConstants.IsValidStationLevel(
                    data.level) ||
                (data.isBuilt && !data.blueprintUnlocked) ||
                (!data.isBuilt &&
                 data.level != CraftingStationLevel.Level0))
            {
                FailInitialization(
                    $"Invalid saved station: {station.StationId}"
                );

                return;
            }
        }

        // Restore loaded progression.

        foreach (CraftingStationState station in sceneStations)
        {
            if (records.TryGetValue(
                station.StationId,
                out StationRecord record))
            {
                if (!station.RestoreState(record.ToState()))
                {
                    FailInitialization(
                        $"Failed to restore {station.StationId}"
                    );

                    return;
                }
            }

            Log(
                $"Loaded {station.StationId} | " +
                $"Level: {(int)station.Level} | " +
                $"Built: {station.IsBuilt} | " +
                $"Blueprint: {station.BlueprintUnlocked} | " +
                $"NPC: {station.NPCUnlocked}"
            );
        }

        // Subscribe only after loading is finished.

        stations.AddRange(sceneStations);

        foreach (CraftingStationState station in stations)
        {
            station.OnStateChanged += HandleStateChanged;
        }

        initialized = true;

        SaveHUB();

        Log(
            $"Initialized. Stations: {stations.Count}"
        );

        Log($"Save path: {SavePath}");
    }

    // ==============================
    // LOAD SAVE
    // ==============================

    private bool LoadSave()
    {
        records.Clear();
        lastSavedJson = null;

        string path = SavePath;

        // Recover backup if the main file is missing.

        if (!File.Exists(path))
        {
            if (File.Exists(path + ".bak"))
            {
                path += ".bak";
            }
            else
            {
                Log("No HUB save found. Creating new save.");
                return true;
            }
        }

        try
        {
            string json = File.ReadAllText(path);

            HUBSaveData data =
                JsonUtility.FromJson<HUBSaveData>(json);

            if (data == null ||
                data.version != SaveVersion ||
                data.stations == null ||
                !QuestProgressData.IsStructurallyValid(data.questProgress) ||
                !ValidMapEntries(data.mapEntries) ||
                !ValidMapProgress(data.mapProgress))
            {
                return false;
            }

            foreach (StationRecord record in data.stations)
            {
                if (record == null ||
                    string.IsNullOrWhiteSpace(record.stationId))
                    return false;

                if (!record.ToState().IsValid())
                    return false;

                if (records.ContainsKey(record.stationId))
                    return false;

                records.Add(record.stationId, record);
            }

            Log("HUB save loaded.");

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "[HUBSave] Loading failed: " +
                exception.Message
            );

            return false;
        }
    }

    // ==============================
    // AUTO SAVE
    // ==============================

    private void HandleStateChanged()
    {
        if (!initialized || !IsHostAvailable())
            return;

        SaveHUB();
    }

    public bool SaveHUB()
    {
        if (!initialized ||
            initializationFailed ||
            !IsHostAvailable())
            return false;

        Dictionary<string, StationRecord> currentRecords =
            new Dictionary<string, StationRecord>(
                records,
                StringComparer.Ordinal
            );

        foreach (CraftingStationState station in stations)
        {
            if (station == null || !station.IsSpawned)
                return false;

            CraftingStationProgressData data =
                station.CaptureState();

            if (data == null || !data.IsValid())
                return false;

            currentRecords[station.StationId] =
                StationRecord.FromState(data);
        }

        // Preserve the latest shared quest state even if the quest was
        // advanced while the HUB scene was unloaded.
        if (!ReadHUBDocument(out HUBSaveData existingData))
            return false;

        HUBSaveData saveData = new HUBSaveData
        {
            version = SaveVersion,
            stations = new List<StationRecord>(
                currentRecords.Values
            ),
            questProgress = existingData.questProgress ?? new QuestProgressData(),
            mapEntries = existingData.mapEntries ?? new List<MapEntryRecord>(),
            mapProgress = existingData.mapProgress ?? new List<MapProgressRecord>()
        };

        // Keep the save order consistent.

        saveData.stations.Sort(
            (a, b) => string.CompareOrdinal(
                a.stationId,
                b.stationId
            )
        );

        string json = JsonUtility.ToJson(
            saveData,
            true
        );

        if (json == lastSavedJson &&
            File.Exists(SavePath))
            return true;

        try
        {
            string directory =
                Path.GetDirectoryName(SavePath);

            Directory.CreateDirectory(directory);

            string temporaryPath = SavePath + ".tmp";
            string backupPath = SavePath + ".bak";

            File.WriteAllText(
                temporaryPath,
                json
            );

            if (File.Exists(SavePath))
            {
                File.Replace(
                    temporaryPath,
                    SavePath,
                    backupPath
                );
            }
            else
            {
                File.Move(
                    temporaryPath,
                    SavePath
                );
            }

            records.Clear();

            foreach (var record in currentRecords)
            {
                records.Add(
                    record.Key,
                    record.Value
                );
            }

            lastSavedJson = json;

            Log(
                $"HUB saved successfully. " +
                $"Stations: {records.Count}"
            );

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "[HUBSave] Saving failed: " +
                exception.Message
            );

            return false;
        }
    }

    // ==============================
    // HOST QUEST PROGRESS
    // ==============================

    private static bool IsQuestHostAvailable()
    {
        NetworkManager manager = NetworkManager.Singleton;
        return manager != null && manager.IsHost && manager.IsListening &&
            !manager.ShutdownInProgress;
    }

    // Same file and recovery policy as the existing station save.
    private static bool ReadHUBDocument(out HUBSaveData data)
    {
        data = null;

        try
        {
            string path = SavePath;
            if (!File.Exists(path))
            {
                if (File.Exists(path + ".bak"))
                    path += ".bak";
                else
                {
                    data = new HUBSaveData();
                    return true;
                }
            }

            data = JsonUtility.FromJson<HUBSaveData>(File.ReadAllText(path));

            if (data == null || data.version != SaveVersion || data.stations == null ||
                !QuestProgressData.IsStructurallyValid(data.questProgress) ||
                !ValidMapEntries(data.mapEntries) ||
                !ValidMapProgress(data.mapProgress))
                return false;

            HashSet<string> stationIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (StationRecord record in data.stations)
            {
                if (record == null || string.IsNullOrWhiteSpace(record.stationId) ||
                    !record.ToState().IsValid() || !stationIds.Add(record.stationId))
                    return false;
            }

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("[HUBSave] Cannot read HUB document: " + exception.Message);
            return false;
        }
    }

    public static bool TryReadQuestProgress(out QuestProgressData progress)
    {
        progress = null;
        if (!IsQuestHostAvailable() || !ReadHUBDocument(out HUBSaveData data))
            return false;

        progress = data.questProgress ?? new QuestProgressData();
        return true;
    }

    // Writes the existing HUB document, preserving every station record.
    // Works without a HUB scene instance while players are in a dungeon.
    public static bool TryWriteQuestProgress(QuestProgressData progress)
    {
        if (!IsQuestHostAvailable() || progress == null ||
            !QuestProgressData.IsStructurallyValid(progress) ||
            !ReadHUBDocument(out HUBSaveData data))
            return false;

        try
        {
            data.questProgress = progress.Copy();

            string path = SavePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tempPath = path + ".tmp";
            string json = JsonUtility.ToJson(data, true);

            File.WriteAllText(tempPath, json);
            if (File.Exists(path))
                File.Replace(tempPath, path, path + ".bak");
            else
                File.Move(tempPath, path);

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("[HUBSave] Quest save failed: " + exception.Message);
            return false;
        }
    }

    // ==============================
    // SHARED HUB MAP TICKETS
    // ==============================

    // Read one fresh ledger snapshot for the station. No client-owned balance.
    public static bool TryReadMapEntries(out Dictionary<string, long> balances)
    {
        balances = null;
        if (!IsQuestHostAvailable() || !ReadHUBDocument(out HUBSaveData data))
            return false;
        balances = new Dictionary<string, long>(StringComparer.Ordinal);
        if (data.mapEntries != null)
            foreach (MapEntryRecord entry in data.mapEntries)
                balances.Add(entry.profileId, entry.balance);
        return true;
    }

    // Server/host-only reward integration. Can be called while in a dungeon,
    // so future drops, quests and exits can award tickets to the same HUB save.
    public static bool TryGrantMapEntries(QuestDungeonProfile profile, long amount)
    {
        return profile != null && profile.UsesHubEntryTickets && amount > 0 &&
            TryAdjustMapEntries(profile.profileId, amount);
    }

    // Only the HUB-to-dungeon entry portal is allowed to debit the purse.
    internal static bool TrySpendMapEntry(QuestDungeonProfile profile)
    {
        return profile != null && profile.UsesHubEntryTickets &&
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "MapaHUB" &&
            TryAdjustMapEntries(profile.profileId, -1);
    }

    internal static bool TryRefundMapEntry(QuestDungeonProfile profile)
    {
        return profile != null && profile.UsesHubEntryTickets &&
            TryAdjustMapEntries(profile.profileId, 1);
    }

    private static bool TryAdjustMapEntries(string profileId, long change)
    {
        if (!IsQuestHostAvailable() || !ItemDatabase.IsValidItemId(profileId) ||
            change == 0 || !ReadHUBDocument(out HUBSaveData data))
            return false;

        try
        {
            if (data.mapEntries == null)
                data.mapEntries = new List<MapEntryRecord>();
            MapEntryRecord record = data.mapEntries.Find(row => row.profileId == profileId);
            long previous = record != null ? record.balance : 0L;
            long next = checked(previous + change);
            if (next < 0) return false;
            if (record == null)
            {
                if (next > 0)
                    data.mapEntries.Add(new MapEntryRecord { profileId = profileId, balance = next });
            }
            else if (next == 0)
                data.mapEntries.Remove(record);
            else
                record.balance = next;

            data.mapEntries.Sort((a, b) => string.CompareOrdinal(a.profileId, b.profileId));
            string path = SavePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, JsonUtility.ToJson(data, true));
            if (File.Exists(path))
                File.Replace(tempPath, path, path + ".bak");
            else
                File.Move(tempPath, path);

            Debug.Log("[HUBEntries] " + profileId + ": " + previous + " -> " + next);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("[HUBEntries] Cannot update ledger: " + exception.Message);
            return false;
        }
    }

    // ==============================
    // SHARED MAP COMPLETIONS
    // ==============================

    public static bool TryReadMapProgress(
        out Dictionary<string, MapCompletionCounts> progress)
    {
        progress = null;
        if (!IsQuestHostAvailable() || !ReadHUBDocument(out HUBSaveData data))
            return false;

        progress = new Dictionary<string, MapCompletionCounts>(StringComparer.Ordinal);

        if (data.mapProgress != null)
            foreach (MapProgressRecord record in data.mapProgress)
                progress.Add(record.profileId, record.Counts);

        return true;
    }

    public static bool TryGetMapProgress(
        QuestDungeonProfile profile,
        out MapCompletionCounts counts)
    {
        counts = default;
        if (profile == null || !profile.IsValidId || profile.RequiresStoryAccess ||
            !TryReadMapProgress(out var progress))
            return false;

        progress.TryGetValue(profile.profileId, out counts);
        return true;
    }

    public static bool IsMapTierUnlocked(
        QuestDungeonProfile profile, DungeonTier tier)
    {
        return TryGetMapProgress(profile, out MapCompletionCounts counts) &&
            profile.IsTierUnlocked(tier, counts.Tier1, counts.Tier2);
    }

    // Only the future server-side encounter transition calls this.
    // The server must use one stable completion ID per successfully cleared floor.
    // Never call from a client RPC or once per player.
    internal static bool TryRecordMapCompletion(
        QuestDungeonProfile profile, DungeonTier tier,
        ExpeditionMode mode, Guid completionId)
    {
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name
            != "EncounterMap")
            return false;

        return RecordMapCompletion(profile, tier, mode, completionId);
    }

    private static bool RecordMapCompletion(
        QuestDungeonProfile profile, DungeonTier tier,
        ExpeditionMode mode, Guid completionId)
    {
        if (!IsQuestHostAvailable() ||
            profile == null || !profile.IsValidId || profile.RequiresStoryAccess ||
            completionId == Guid.Empty ||
            !DungeonExpeditionRoller.IsValidRun(tier, mode, 1) ||
            !ReadHUBDocument(out HUBSaveData data))
            return false;

        try
        {
            if (data.mapProgress == null)
                data.mapProgress = new List<MapProgressRecord>();

            string id = completionId.ToString("N");
            foreach (MapProgressRecord existing in data.mapProgress)
            {
                if (existing.lastCompletionId == id)
                    return existing.profileId == profile.profileId &&
                        existing.lastCompletionTier == tier &&
                        existing.lastCompletionMode == mode;
            }

            MapProgressRecord record = data.mapProgress.Find(
                row => row.profileId == profile.profileId);

            MapCompletionCounts counts =
                record == null ? default : record.Counts;

            if (!profile.SupportsExpedition(tier, mode) ||
                !profile.IsTierUnlocked(tier, counts.Tier1, counts.Tier2))
                return false;

            if (record == null)
            {
                record = new MapProgressRecord { profileId = profile.profileId };
                data.mapProgress.Add(record);
            }

            checked
            {
                switch (tier)
                {
                    case DungeonTier.T1: record.tier1Completions++; break;
                    case DungeonTier.T2: record.tier2Completions++; break;
                    case DungeonTier.T3: record.tier3Completions++; break;
                    default: return false;
                }
            }

            record.lastCompletionId = id;
            record.lastCompletionTier = tier;
            record.lastCompletionMode = mode;

            data.mapProgress.Sort((a, b) =>
                string.CompareOrdinal(a.profileId, b.profileId));

            string path = SavePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, JsonUtility.ToJson(data, true));
            if (File.Exists(path))
                File.Replace(tempPath, path, path + ".bak");
            else
                File.Move(tempPath, path);

            Debug.Log($"[HUBMapProgress] {profile.profileId} {tier}: " +
                record.Counts.GetCount(tier));
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("[HUBMapProgress] Cannot save: " + exception.Message);
            return false;
        }
    }

#if UNITY_EDITOR
    [ContextMenu("Debug/Grant HUB Map Entries")]
    private void DebugGrantMapEntries()
    {
        if (!Application.isPlaying || !IsQuestHostAvailable())
        {
            Debug.LogWarning("[HUBEntries] Start a host session first.", this);
            return;
        }
        Debug.Log("[HUBEntries] Debug grant: " +
            TryGrantMapEntries(debugMapEntryProfile, debugMapEntryAmount), this);
    }
    [ContextMenu("Debug/Record Test Map Completion")]
    private void DebugRecordMapCompletion()
    {
        if (!Application.isPlaying || !IsInitialized || !IsQuestHostAvailable())
        {
            Debug.LogWarning("[HUBMapProgress] Start a host session and wait for HUB initialization.", this);
            return;
        }

        bool success = RecordMapCompletion(
            debugMapProgressProfile, debugMapProgressTier,
            ExpeditionMode.Normal, Guid.NewGuid());

        Debug.Log("[HUBMapProgress] Debug completion: " + success, this);
        DebugPrintMapProgress();
    }

    [ContextMenu("Debug/Print Map Progress")]
    private void DebugPrintMapProgress()
    {
        if (!Application.isPlaying ||
            !TryGetMapProgress(debugMapProgressProfile, out MapCompletionCounts counts))
        {
            Debug.LogWarning("[HUBMapProgress] Cannot read selected map progress.", this);
            return;
        }

        bool tier2 = debugMapProgressProfile.IsTierUnlocked(
            DungeonTier.T2, counts.Tier1, counts.Tier2);
        bool tier3 = debugMapProgressProfile.IsTierUnlocked(
            DungeonTier.T3, counts.Tier1, counts.Tier2);
        bool depthUnlocked = tier3 && debugMapProgressProfile.SupportsExpedition(
            DungeonTier.T3, ExpeditionMode.Depth);

        Debug.Log($"[HUBMapProgress] {debugMapProgressProfile.DisplayName} | " +
            $"T1 clears: {counts.Tier1} | T2 clears: {counts.Tier2} | T3 clears: {counts.Tier3} | " +
            $"T2 unlocked: {tier2} | T3 unlocked: {tier3} | Depth unlocked: {depthUnlocked}", this);
    }
#endif

    // ==============================
    // CLEANUP
    // ==============================

    private void OnDisable()
    {
        StopTracking();
    }

    private void StopTracking()
    {
        foreach (CraftingStationState station in stations)
        {
            if (station != null)
            {
                station.OnStateChanged -= HandleStateChanged;
            }
        }

        stations.Clear();
        records.Clear();

        initialized = false;
        initializationFailed = false;
        lastSavedJson = null;
    }

    private void FailInitialization(string message)
    {
        initializationFailed = true;

        Debug.LogError(
            "[HUBSave] " + message,
            this
        );
    }

    // ==============================
    // DEBUG
    // ==============================

    [ContextMenu("Save HUB Now")]
    private void DebugSaveHUB()
    {
        Debug.Log(
            "[HUBSave] Manual save result: " +
            SaveHUB()
        );
    }

    [ContextMenu("Print Save Path")]
    private void PrintSavePath()
    {
        Debug.Log(SavePath);
    }

    private void Log(string message)
    {
        if (debugLogs)
        {
            Debug.Log("[HUBSave] " + message);
        }
    }
}
