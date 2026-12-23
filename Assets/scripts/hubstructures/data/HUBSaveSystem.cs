using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public class HUBSaveSystem : MonoBehaviour
{
    [Header("Debug")]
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
                !QuestProgressData.IsStructurallyValid(data.questProgress))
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
            questProgress = existingData.questProgress ?? new QuestProgressData()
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
                !QuestProgressData.IsStructurallyValid(data.questProgress))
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
