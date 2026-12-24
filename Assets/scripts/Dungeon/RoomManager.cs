using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.SceneManagement;
using Unity.Collections;
using System.Text;

public class RoomManager : NetworkBehaviour
{
    private int RandomRange(int min, int max)
    {
        return dungeonRandom.Next(min, max);
    }

    private float RandomRange(float min, float max)
    {
        return min + (float)dungeonRandom.NextDouble()
            * (max - min);
    }

    private readonly NetworkVariable<int> dungeonSeed =
        new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    private System.Random dungeonRandom;
    private bool generationStarted = false;

    [System.Serializable]
    private class MapPiece
    {
        public int kind, variant, x, y;
        public string objectName;
    }

    [System.Serializable]
    private class MapLayout
    {
        public int width, height;

        public float cellWidth;
        public float cellHeight;

        public float corridorWidth;
        public float corridorHeight;

        public int startX;
        public int startY;
        // The client uses exactly the profile and room indexes selected by the host.
        public string profileId;
        public string geometryProfileId;
        public ExpeditionSessionState expeditionSession;
        public bool blackFillerEnabled;
        public int blackFillerBorder;

        public List<MapPiece> pieces = new List<MapPiece>();
    }

    private MapLayout layout;

    // Replicate large layouts in chunks. Commit the expected count only after all
    // chunks are added; clients also handle late joins and either delivery order.
    private NetworkList<FixedString4096Bytes> layoutChunks;
    private readonly NetworkVariable<int> layoutChunkCount = new NetworkVariable<int>();
    private const int LayoutChunkChars = 900;
    private const int MaxLayoutChunks = 128;

    public int DungeonSeed => dungeonSeed.Value;

    [Header("Starting Room")]
    [SerializeField] GameObject startingRoomPrefab;

    [Header("Room Variants")]
    [SerializeField] GameObject[] roomPrefabs = new GameObject[3];

    [Header("Special Rooms")]
    [SerializeField] GameObject teleportationRoomPrefab;

    [Header("Quest Rooms / Map Profiles")]
    [SerializeField] private QuestRoomRule[] defaultQuestRooms = System.Array.Empty<QuestRoomRule>();
    [SerializeField] private QuestDungeonProfile[] availableProfiles = System.Array.Empty<QuestDungeonProfile>();

    [Header("Tier-specific physical map profiles")]
    [SerializeField] private DungeonTierMapVariant[] tierMapVariants =
        System.Array.Empty<DungeonTierMapVariant>();

    private QuestDungeonProfile activeProfile;
    private QuestDungeonProfile geometryProfile;
    public QuestDungeonProfile ActiveGeometryProfile => geometryProfile;
    private QuestExpeditionSnapshot expedition;
    private readonly List<QuestRoomRule> activeQuestRooms = new List<QuestRoomRule>();
    private readonly Queue<int> pendingQuestRooms = new Queue<int>();
    private bool waitingForQuestRoster;
    private float questRosterDeadline;

    private GameObject[] ActiveRoomPrefabs =>
        geometryProfile != null && geometryProfile.roomVariants != null &&
        geometryProfile.roomVariants.Length > 0 ? geometryProfile.roomVariants :
        activeProfile != null && activeProfile.roomVariants != null &&
        activeProfile.roomVariants.Length > 0 ? activeProfile.roomVariants : roomPrefabs;

    [Header("Corridor Prefabs")]
    [SerializeField] GameObject horizontalCorridorPrefab;
    [SerializeField] GameObject verticalCorridorPrefab;

    [Header("Room Settings")]
    [SerializeField] int minRooms = 5;
    [SerializeField] int maxRooms = 15;

    [Header("Generation Settings")]
    [SerializeField] int maxRoomDistanceFromStart = 4;

    [SerializeField] int gridSizeX = 10;
    [SerializeField] int gridSizeY = 10;

    [Header("Extra Connections")]
    [SerializeField, Range(0f, 100f)]
    float extraConnectionChance = 35f;

    [Header("Room Dimensions")]
    [SerializeField, Min(0.01f)]
    private float roomWidth = 30f;

    [SerializeField, Min(0.01f)]
    private float roomHeight = 20f;

    [Header("Corridor Dimensions")]
    [Tooltip("Szerokosc poziomego korytarza.")]
    [SerializeField, Min(0.01f)]
    private float corridorWidth = 15f;

    [Tooltip("Wysokosc pionowego korytarza.")]
    [SerializeField, Min(0.01f)]
    private float corridorHeight = 10f;

    [Header("Black Room Filler")]
[SerializeField] private bool generateBlackRooms = true;

[SerializeField]
private BlackFillerGenerator blackFillerGenerator;

[SerializeField, Min(0)]
private int blackBorderSize = 4;
    private GameObject blackRoomRoot;

    private const int EMPTY = 0;
    private const int ROOM = 1;
    private const int CORRIDOR = 2;

    private int[,] roomGrid;

    private int targetRoomCount;
    private int roomCount;

    private Vector2Int startingRoomIndex;

    private List<GameObject> roomObjects =
        new List<GameObject>();

    private bool generationComplete = false;

    public static RoomManager Instance;

    public bool GenerationComplete => generationComplete;
    public QuestDungeonProfile ActiveDungeonProfile => activeProfile;
    public ExpeditionSessionState CurrentExpedition { get; private set; }

    // Use only the consecutive Depth streak for future scaling, never RunDepth.
    public int ScalingDepth => CurrentExpedition.ScalingDepth;

#if UNITY_EDITOR
    [ContextMenu("Debug/Preview encounter roll (no scene change)")]
    private void DebugPreviewEncounter()
    {
        if (!Application.isPlaying || !IsServer || !GenerationComplete)
        {
            Debug.LogWarning("[Encounter] Run an ordinary dungeon as host first.", this);
            return;
        }
        if (!ExpeditionEncounterPlan.TryRoll(activeProfile, CurrentExpedition,
            new System.Random(UnityEngine.Random.Range(1, int.MaxValue)),
            out var plan, out string reason, IsRegisteredTier))
        {
            Debug.LogWarning("[Encounter] " + reason, this);
            return;
        }
        Debug.Log("[Encounter preview] " + plan.encounterId + " | " +
            plan.DescribeDestinations() + " | " + plan.session, this);
    }
#endif

    public Transform PlayerSpawnPoint { get; private set; }

    private GameObject ActiveStartingRoom => geometryProfile != null && geometryProfile.startingRoomPrefab != null
        ? geometryProfile.startingRoomPrefab : activeProfile != null && activeProfile.startingRoomPrefab != null
        ? activeProfile.startingRoomPrefab : startingRoomPrefab;
    private GameObject ActiveTeleportationRoom => geometryProfile != null && geometryProfile.teleportationRoomPrefab != null
        ? geometryProfile.teleportationRoomPrefab : activeProfile != null && activeProfile.teleportationRoomPrefab != null
        ? activeProfile.teleportationRoomPrefab : teleportationRoomPrefab;
    private GameObject ActiveHorizontalCorridor => geometryProfile != null && geometryProfile.horizontalCorridorPrefab != null
        ? geometryProfile.horizontalCorridorPrefab : activeProfile != null && activeProfile.horizontalCorridorPrefab != null
        ? activeProfile.horizontalCorridorPrefab : horizontalCorridorPrefab;
    private GameObject ActiveVerticalCorridor => geometryProfile != null && geometryProfile.verticalCorridorPrefab != null
        ? geometryProfile.verticalCorridorPrefab : activeProfile != null && activeProfile.verticalCorridorPrefab != null
        ? activeProfile.verticalCorridorPrefab : verticalCorridorPrefab;

    private int runtimeMinRooms, runtimeMaxRooms, runtimeMaxDistance, runtimeGridX, runtimeGridY, runtimeBlackBorder;
    private float runtimeExtraChance, runtimeRoomWidth, runtimeRoomHeight, runtimeCorridorWidth, runtimeCorridorHeight;
    private bool runtimeBlackFiller;

    private void ApplyGenerationSettings()
    {
        QuestDungeonProfile settings = geometryProfile != null && geometryProfile.overrideGenerationSettings
            ? geometryProfile : activeProfile;
        bool use = settings != null && settings.overrideGenerationSettings;
        runtimeMinRooms = use ? settings.minRooms : minRooms;
        runtimeMaxRooms = use ? settings.maxRooms : maxRooms;
        runtimeMaxDistance = use ? settings.maxRoomDistanceFromStart : maxRoomDistanceFromStart;
        runtimeGridX = use ? settings.gridSizeX : gridSizeX;
        runtimeGridY = use ? settings.gridSizeY : gridSizeY;
        runtimeExtraChance = use ? settings.extraConnectionChance : extraConnectionChance;
        runtimeRoomWidth = use ? settings.roomWidth : roomWidth;
        runtimeRoomHeight = use ? settings.roomHeight : roomHeight;
        runtimeCorridorWidth = use ? settings.corridorWidth : corridorWidth;
        runtimeCorridorHeight = use ? settings.corridorHeight : corridorHeight;
        runtimeBlackFiller = use ? settings.generateBlackRooms : generateBlackRooms;
        runtimeBlackBorder = use ? settings.blackBorderSize : blackBorderSize;
    }

    private void Awake()
    {
        Instance = this;
        layoutChunks = new NetworkList<FixedString4096Bytes>();
        ApplyGenerationSettings();
    }

    // ==========================================
    // NETWORK
    // ==========================================

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            dungeonSeed.Value =
                UnityEngine.Random.Range(1, int.MaxValue);

            layoutChunkCount.Value = 0;
            layoutChunks.Clear();
            layout = new MapLayout();

            QuestManager manager = QuestManager.Instance;
            if (manager != null && manager.TryTakePreparedExpedition(gameObject.scene.name,
                out QuestExpeditionSnapshot prepared, out string profileId))
            {
                expedition = prepared;
                if (!TryConfigureProfile(profileId) ||
                    (activeProfile != null && activeProfile.RequiresStoryAccess &&
                        !expedition.AllowsStoryMap(activeProfile.entryRequirements, out _)))
                {
                    Debug.LogError("[QuestMap] Profile missing, duplicated or unauthorized. Generating default map without quest content.", this);
                    expedition = null;
                    TryConfigureProfile("");
                }
                InitializeGeneration();
            }
            else
            {
                TryConfigureProfile("");

                // Direct scene tests may initialize players slightly after RoomManager.
                if (manager != null && !manager.TryCaptureExpedition(out expedition, out _))
                {
                    waitingForQuestRoster = true;
                    questRosterDeadline = Time.realtimeSinceStartup + 8f;
                }
                else
                    InitializeGeneration();
            }
        }
        else
        {
            layoutChunks.OnListChanged += OnLayoutChunkChanged;
            layoutChunkCount.OnValueChanged += OnLayoutCountChanged;
            TryBuildReceivedLayout();
        }
    }

    private void OnLayoutChunkChanged(NetworkListEvent<FixedString4096Bytes> change)
    {
        TryBuildReceivedLayout();
    }

    private void OnLayoutCountChanged(int previous, int current)
    {
        TryBuildReceivedLayout();
    }

    private void TryBuildReceivedLayout()
    {
        int count = layoutChunkCount.Value;
        if (generationStarted || count <= 0 || count > MaxLayoutChunks || layoutChunks.Count != count)
            return;

        StringBuilder json = new StringBuilder(count * LayoutChunkChars);
        for (int i = 0; i < count; i++)
            json.Append(layoutChunks[i].ToString());
        BuildClientMap(json.ToString());
    }

public override void OnNetworkDespawn()
{
    layoutChunks.OnListChanged -= OnLayoutChunkChanged;
    layoutChunkCount.OnValueChanged -= OnLayoutCountChanged;
    waitingForQuestRoster = false;
    expedition = null;
    CurrentExpedition = default;
    pendingQuestRooms.Clear();
    activeQuestRooms.Clear();
    if (Instance == this) Instance = null;

    if (blackFillerGenerator != null)
    {
        blackFillerGenerator.Clear();
    }
}

    // ==========================================
    // CREATE MAP PIECE
    // ==========================================

    private GameObject CreatePiece(
        GameObject prefab,
        Vector2Int index,
        string objectName,
        int kind,
        int questRoomVariant = -1)
    {

        layout.pieces.Add(new MapPiece
        {
            kind = kind,

            variant = kind == 5 ? questRoomVariant : kind == 4
                ? System.Array.IndexOf(ActiveRoomPrefabs, prefab)
                : 0,

            x = index.x,
            y = index.y,

            objectName = objectName
        });

        GameObject obj = Instantiate(
            prefab,
            GetPositionFromGridIndex(index),
            Quaternion.identity
        );

        obj.name = objectName;

        return obj;
    }

    // ==========================================
    // CLIENT MAP
    // ==========================================

    private void BuildClientMap(string json)
    {
        if (generationStarted)
            return;

        generationStarted = true;

        MapLayout data =
            JsonUtility.FromJson<MapLayout>(json);

        if (data == null || data.pieces == null || data.width < 5 || data.height < 5 ||
            data.width > 64 || data.height > 64 || data.blackFillerBorder < 0 || data.blackFillerBorder > 32 ||
            !ValidDimension(data.cellWidth) || !ValidDimension(data.cellHeight) ||
            !ValidDimension(data.corridorWidth) || !ValidDimension(data.corridorHeight) ||
            !TryConfigureProfile(data.profileId))
        {
            Debug.LogError("[QuestMap] Received an invalid map or unknown profile. Verify identical RoomManager profile configuration.", this);
            return;
        }

        if (data.expeditionSession.IsValid &&
            (data.expeditionSession.profileId != (data.profileId ?? "") ||
                (activeProfile != null && !activeProfile.SupportsExpedition(
                    data.expeditionSession.tier, data.expeditionSession.mode))))
        {
            Debug.LogError("[Expedition] Invalid received expedition state.", this);
            return;
        }
        CurrentExpedition = data.expeditionSession.IsValid ? data.expeditionSession : default;
        if (CurrentExpedition.IsValid)
            Debug.Log("[Expedition] Client: " + CurrentExpedition);

        if (!TryConfigureTierGeometry(CurrentExpedition.IsValid ? CurrentExpedition.tier : DungeonTier.T1) ||
            (geometryProfile != null ? geometryProfile.profileId : "") != (data.geometryProfileId ?? ""))
        {
            Debug.LogError("[Tier Map] Host and client geometry profiles do not match.", this);
            return;
        }

        // Validate every prefab before instantiating any map pieces.
        foreach (MapPiece piece in data.pieces)
        {
            GameObject prefab = ResolvePiecePrefab(piece);
            if (piece == null || prefab == null || piece.x < 0 || piece.x >= data.width ||
                piece.y < 0 || piece.y >= data.height ||
                ((piece.kind != 2 && piece.kind != 3) && prefab.GetComponent<Room>() == null))
            {
                Debug.LogError("[QuestMap] Map piece references an invalid prefab or position.", this);
                return;
            }
        }

        runtimeGridX = data.width;
        runtimeGridY = data.height;

        runtimeRoomWidth = data.cellWidth;
        runtimeRoomHeight = data.cellHeight;

        runtimeCorridorWidth = data.corridorWidth;
        runtimeCorridorHeight = data.corridorHeight;
        runtimeBlackFiller = data.blackFillerEnabled;
        runtimeBlackBorder = data.blackFillerBorder;

        startingRoomIndex = new Vector2Int(
            data.startX,
            data.startY
        );

        roomGrid = new int[runtimeGridX, runtimeGridY];

        foreach (MapPiece piece in data.pieces)
        {
            GameObject prefab = ResolvePiecePrefab(piece);

            Vector2Int index =
                new Vector2Int(piece.x, piece.y);

            GameObject obj = Instantiate(
                prefab,
                GetPositionFromGridIndex(index),
                Quaternion.identity
            );

            obj.name = piece.objectName;

            bool corridor =
                piece.kind == 2 || piece.kind == 3;

            roomGrid[index.x, index.y] =
                corridor ? CORRIDOR : ROOM;

            if (!corridor)
            {
                obj.GetComponent<Room>().RoomIndex = index;

                roomObjects.Add(obj);

                roomCount++;

                if (piece.kind == 0)
                {
                    startingRoomIndex = index;

                    PlayerSpawnPoint =
                        obj.transform.Find("PlayerSpawnPoint");
                }
            }
        }

        GenerateDoors();
        GenerateBlackRooms();

        generationComplete = true;

        Debug.Log(
            "Mapa odebrana od hosta: " +
            data.pieces.Count +
            " elementow"
        );
    }

    // ==========================================
    // INITIALIZE GENERATION
    // ==========================================

    private static bool ValidDimension(float value) =>
        !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0.01f && value <= 10000f;

    private void InitializeGeneration()
    {
        if (generationStarted)
            return;

        generationStarted = true;

        if (ExpeditionSession.TryConsumeDungeon(gameObject.scene.name,
            activeProfile != null ? activeProfile.profileId : "", out ExpeditionSessionState session))
        {
            CurrentExpedition = session;
            layout.expeditionSession = session;
            Debug.Log("[Expedition] Host: " + session);
        }
        else
        {
            CurrentExpedition = default;
            layout.expeditionSession = default;
            Debug.LogWarning("[Expedition] No prepared run (e.g. direct scene test).");
        }

        if (!TryConfigureTierGeometry(CurrentExpedition.IsValid ? CurrentExpedition.tier : DungeonTier.T1))
        {
            Debug.LogError("[Tier Map] Invalid geometry configuration.", this);
            return;
        }
        layout.geometryProfileId = geometryProfile != null ? geometryProfile.profileId : "";
        Debug.Log("[Tier Map] Geometry: " + layout.geometryProfileId);

        dungeonRandom =
            new System.Random(dungeonSeed.Value);

        Debug.Log("Dungeon Seed: " + dungeonSeed.Value);
        Debug.Log("RoomManager uruchomiony!");

        if (runtimeMinRooms < 1 ||
            runtimeMaxRooms < runtimeMinRooms ||
            runtimeMaxRooms > 100 || runtimeMaxDistance < 0 || runtimeMaxDistance > 64 ||
            runtimeBlackBorder < 0 || runtimeBlackBorder > 32 ||
            float.IsNaN(runtimeExtraChance) || runtimeExtraChance < 0f || runtimeExtraChance > 100f)
        {
            Debug.LogError(
                "Niepoprawny zakres liczby pokoi!"
            );

            enabled = false;
            return;
        }

        if (runtimeGridX < 5 || runtimeGridY < 5 || runtimeGridX > 64 || runtimeGridY > 64)
        {
            Debug.LogError(
                "Siatka musi miec minimum 5x5!"
            );

            enabled = false;
            return;
        }

        if (!ValidDimension(runtimeRoomWidth) ||
            !ValidDimension(runtimeRoomHeight) ||
            !ValidDimension(runtimeCorridorWidth) ||
            !ValidDimension(runtimeCorridorHeight))
        {
            Debug.LogError(
                "Wymiary pokoi i korytarzy musza byc wieksze od 0!"
            );

            enabled = false;
            return;
        }

        if (ActiveStartingRoom == null ||
            ActiveTeleportationRoom == null ||
            ActiveRoomPrefabs == null ||
            ActiveRoomPrefabs.Length == 0 ||
            ActiveHorizontalCorridor == null ||
            ActiveVerticalCorridor == null ||
            ActiveStartingRoom.GetComponent<Room>() == null ||
            ActiveTeleportationRoom.GetComponent<Room>() == null)
        {
            Debug.LogError(
                "Nie przypisano wszystkich prefabow pokoi!"
            );

            enabled = false;
            return;
        }

        layout.width = runtimeGridX;
        layout.height = runtimeGridY;
        layout.cellWidth = runtimeRoomWidth;
        layout.cellHeight = runtimeRoomHeight;
        layout.corridorWidth = runtimeCorridorWidth;
        layout.corridorHeight = runtimeCorridorHeight;
        layout.blackFillerEnabled = runtimeBlackFiller;
        layout.blackFillerBorder = runtimeBlackBorder;

        roomGrid = new int[runtimeGridX, runtimeGridY];

        targetRoomCount =
            RandomRange(runtimeMinRooms, runtimeMaxRooms + 1);

        // Reserve slots for eligible unique quest rooms, without exceeding Max Rooms.
        QueueQuestRooms();
        targetRoomCount = Mathf.Max(targetRoomCount, Mathf.Min(runtimeMaxRooms, 1 + pendingQuestRooms.Count));

        Debug.Log(
            "Docelowa liczba zwyklych pokoi: " +
            targetRoomCount
        );

        ChooseStartingPosition();

        layout.startX = startingRoomIndex.x;
        layout.startY = startingRoomIndex.y;

        GenerateStartingRoom();

        if (PlayerSpawnPoint == null)
        {
            enabled = false;
        }
    }

    // Pick a start with enough reachable room slots, reserving one grid
    // room position for extraction even when the map is nearly full.
    private void ChooseStartingPosition()
    {
        List<Vector2Int> candidates = new List<Vector2Int>();
        int bestCapacity = -1;
        for (int x = 2; x < runtimeGridX - 2; x++)
        for (int y = 2; y < runtimeGridY - 2; y++)
        {
            int parityX = x % 2, parityY = y % 2;
            int totalX = (runtimeGridX + 1 - parityX) / 2;
            int totalY = (runtimeGridY + 1 - parityY) / 2;
            int reachableX = 1 + Mathf.Min(x, runtimeMaxDistance) / 2 +
                Mathf.Min(runtimeGridX - 1 - x, runtimeMaxDistance) / 2;
            int reachableY = 1 + Mathf.Min(y, runtimeMaxDistance) / 2 +
                Mathf.Min(runtimeGridY - 1 - y, runtimeMaxDistance) / 2;
            int capacity = Mathf.Min(reachableX * reachableY, totalX * totalY - 1);
            if (capacity >= targetRoomCount)
            {
                if (bestCapacity < targetRoomCount) candidates.Clear();
                candidates.Add(new Vector2Int(x, y));
                bestCapacity = Mathf.Max(bestCapacity, capacity);
            }
            else if (bestCapacity < targetRoomCount && capacity >= bestCapacity)
            {
                if (capacity > bestCapacity) candidates.Clear();
                candidates.Add(new Vector2Int(x, y));
                bestCapacity = capacity;
            }
        }

        startingRoomIndex = candidates[RandomRange(0, candidates.Count)];
        if (bestCapacity < targetRoomCount)
        {
            Debug.LogWarning("[RoomManager] Grid/distance too small for requested room count. " +
                "Reducing " + targetRoomCount + " to " + bestCapacity + ".", this);
            targetRoomCount = bestCapacity;
        }
    }

    // ==========================================
    // UPDATE
    // ==========================================

    private void Update()
    {
        if (waitingForQuestRoster && IsServer && IsSpawned)
        {
            QuestManager manager = QuestManager.Instance;
            if (manager != null && manager.TryCaptureExpedition(out expedition, out _))
            {
                waitingForQuestRoster = false;
                InitializeGeneration();
            }
            else if (Time.realtimeSinceStartup >= questRosterDeadline)
            {
                waitingForQuestRoster = false;
                expedition = null;
                Debug.LogWarning("[QuestMap] Roster not ready. Generating a regular map with quest content disabled.", this);
                InitializeGeneration();
            }
            return;
        }

        if (!IsSpawned ||
            !IsServer ||
            !generationStarted ||
            generationComplete)
        {
            return;
        }

        if (roomCount >= targetRoomCount)
        {
            FinishGeneration();
            return;
        }

        if (!TryGenerateFromExistingRooms())
        {
            Debug.LogWarning(
                "Brak wolnego miejsca na kolejne pokoje."
            );

            FinishGeneration();
        }
    }

    // ==========================================
    // GRID
    // ==========================================

    private bool IsInsideGrid(Vector2Int index)
    {
        return index.x >= 0 &&
               index.x < runtimeGridX &&
               index.y >= 0 &&
               index.y < runtimeGridY;
    }

    // NOWE POZYCJONOWANIE POKOI I KORYTARZY

    private Vector3 GetPositionFromGridIndex(
        Vector2Int gridIndex)
    {
        float stepX =
            (runtimeRoomWidth + runtimeCorridorWidth) / 2f;

        float stepY =
            (runtimeRoomHeight + runtimeCorridorHeight) / 2f;

        return new Vector3(
            stepX * (gridIndex.x - runtimeGridX / 2),
            stepY * (gridIndex.y - runtimeGridY / 2),
            0f
        );
    }

    private bool IsWithinGenerationArea(
        Vector2Int roomIndex)
    {
        int distanceX = Mathf.Abs(
            roomIndex.x - startingRoomIndex.x
        );

        int distanceY = Mathf.Abs(
            roomIndex.y - startingRoomIndex.y
        );

        return Mathf.Max(distanceX, distanceY)
            <= runtimeMaxDistance;
    }

    private GameObject GetRandomRoomPrefab()
    {
        List<GameObject> validPrefabs =
            new List<GameObject>();

        foreach (GameObject prefab in ActiveRoomPrefabs)
        {
            if (prefab != null && !IsReservedQuestRoom(prefab) &&
                prefab.GetComponent<Room>() != null)
            {
                validPrefabs.Add(prefab);
            }
        }

        if (validPrefabs.Count == 0)
        {
            Debug.LogError(
                "Brak poprawnych prefabow Room!"
            );

            return null;
        }

        return validPrefabs[
            RandomRange(0, validPrefabs.Count)
        ];
    }

    // ==========================================
    // STARTING ROOM
    // ==========================================

    private void GenerateStartingRoom()
    {
        if (ActiveStartingRoom.GetComponent<Room>() == null)
        {
            Debug.LogError(
                "Starting Room nie posiada komponentu Room!"
            );

            return;
        }

        GameObject initialRoom = CreatePiece(
            ActiveStartingRoom,
            startingRoomIndex,
            "StartingRoom", 0
        );

        initialRoom.GetComponent<Room>().RoomIndex =
            startingRoomIndex;

        roomGrid[
            startingRoomIndex.x,
            startingRoomIndex.y
        ] = ROOM;

        roomObjects.Add(initialRoom);

        roomCount = 1;

        Transform spawn =
            initialRoom.transform.Find("PlayerSpawnPoint");

        if (spawn == null)
        {
            Debug.LogError(
                "Starting Room nie posiada PlayerSpawnPoint!"
            );
        }
        else
        {
            PlayerSpawnPoint = spawn;
        }

        Debug.Log(
            "Starting Room wygenerowany: " +
            startingRoomIndex
        );
    }

    // ==========================================
    // AVAILABLE DIRECTIONS
    // ==========================================

    private List<Vector2Int> GetAvailableDirections(
        Vector2Int roomIndex)
    {
        List<Vector2Int> directions =
            new List<Vector2Int>();

        Vector2Int[] possibleDirections =
        {
            Vector2Int.up,
            Vector2Int.right,
            Vector2Int.down,
            Vector2Int.left
        };

        foreach (Vector2Int direction in possibleDirections)
        {
            Vector2Int corridorIndex =
                roomIndex + direction;

            Vector2Int nextRoomIndex =
                roomIndex + direction * 2;

            if (!IsInsideGrid(corridorIndex) ||
                !IsInsideGrid(nextRoomIndex))
            {
                continue;
            }

            if (!IsWithinGenerationArea(nextRoomIndex))
            {
                continue;
            }

            if (roomGrid[
                    corridorIndex.x,
                    corridorIndex.y
                ] == EMPTY &&
                roomGrid[
                    nextRoomIndex.x,
                    nextRoomIndex.y
                ] == EMPTY)
            {
                directions.Add(corridorIndex);
            }
        }

        return directions;
    }

    // ==========================================
    // GENERATE NORMAL ROOMS
    // ==========================================

    private bool TryGenerateFromExistingRooms()
    {
        List<GameObject> shuffledRooms =
            new List<GameObject>(roomObjects);

        for (int i = 0; i < shuffledRooms.Count; i++)
        {
            int randomIndex =
                RandomRange(i, shuffledRooms.Count);

            GameObject temp = shuffledRooms[i];

            shuffledRooms[i] =
                shuffledRooms[randomIndex];

            shuffledRooms[randomIndex] = temp;
        }

        foreach (GameObject room in shuffledRooms)
        {
            Vector2Int roomIndex =
                room.GetComponent<Room>().RoomIndex;

            List<Vector2Int> directions =
                GetAvailableDirections(roomIndex);

            for (int i = 0; i < directions.Count; i++)
            {
                int randomIndex =
                    RandomRange(i, directions.Count);

                Vector2Int temp = directions[i];

                directions[i] =
                    directions[randomIndex];

                directions[randomIndex] = temp;
            }

            foreach (Vector2Int corridorIndex in directions)
            {
                if (roomCount >= targetRoomCount)
                {
                    return true;
                }

                if (TryGenerateRoom(
                    corridorIndex,
                    roomIndex))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool TryGenerateRoom(
        Vector2Int corridorIndex,
        Vector2Int previousRoomIndex)
    {
        Vector2Int direction =
            corridorIndex - previousRoomIndex;

        if (Mathf.Abs(direction.x) +
            Mathf.Abs(direction.y) != 1)
        {
            return false;
        }

        Vector2Int newRoomIndex =
            previousRoomIndex + direction * 2;

        if (!IsInsideGrid(corridorIndex) ||
            !IsInsideGrid(newRoomIndex))
        {
            return false;
        }

        if (roomGrid[
                corridorIndex.x,
                corridorIndex.y
            ] != EMPTY ||
            roomGrid[
                newRoomIndex.x,
                newRoomIndex.y
            ] != EMPTY)
        {
            return false;
        }

        GameObject corridorPrefab =
            direction.x != 0
                ? ActiveHorizontalCorridor
                : ActiveVerticalCorridor;

        int questRoomVariant = pendingQuestRooms.Count > 0 ? pendingQuestRooms.Peek() : -1;
        GameObject selectedRoomPrefab = questRoomVariant >= 0
            ? activeQuestRooms[questRoomVariant].roomPrefab
            : GetRandomRoomPrefab();

        if (corridorPrefab == null ||
            selectedRoomPrefab == null)
        {
            return false;
        }

        CreatePiece(
            corridorPrefab,
            corridorIndex,
            "Corridor-" + roomCount, direction.x != 0 ? 2 : 3
        );

        roomGrid[
            corridorIndex.x,
            corridorIndex.y
        ] = CORRIDOR;

        GameObject newRoom = CreatePiece(
            selectedRoomPrefab,
            newRoomIndex,
            "Room-" + (roomCount + 1),
            questRoomVariant >= 0 ? 5 : 4,
            questRoomVariant);

        if (questRoomVariant >= 0)
        {
            pendingQuestRooms.Dequeue();
            Debug.Log("[QuestMap] Created quest room: " + activeQuestRooms[questRoomVariant].contentId);
        }

        newRoom.GetComponent<Room>().RoomIndex =
            newRoomIndex;

        roomGrid[
            newRoomIndex.x,
            newRoomIndex.y
        ] = ROOM;

        roomObjects.Add(newRoom);

        roomCount++;

        return true;
    }

    // ==========================================
    // TELEPORTATION ROOM
    // ==========================================

    private void GenerateTeleportationRoom()
    {
        if (ActiveTeleportationRoom.GetComponent<Room>() == null)
        {
            Debug.LogError(
                "TeleportationRoom nie posiada komponentu Room!"
            );

            return;
        }

        Vector2Int bestCorridorIndex = Vector2Int.zero;
        Vector2Int bestRoomIndex = Vector2Int.zero;

        int bestDistance = -1;
        bool foundPosition = false;

        foreach (GameObject room in roomObjects)
        {
            Vector2Int roomIndex =
                room.GetComponent<Room>().RoomIndex;

            Vector2Int[] directions =
            {
                Vector2Int.up,
                Vector2Int.right,
                Vector2Int.down,
                Vector2Int.left
            };

            foreach (Vector2Int direction in directions)
            {
                Vector2Int corridorIndex =
                    roomIndex + direction;

                Vector2Int candidateRoomIndex =
                    roomIndex + direction * 2;

                if (!IsInsideGrid(corridorIndex) ||
                    !IsInsideGrid(candidateRoomIndex))
                {
                    continue;
                }

                if (roomGrid[
                        corridorIndex.x,
                        corridorIndex.y
                    ] != EMPTY ||
                    roomGrid[
                        candidateRoomIndex.x,
                        candidateRoomIndex.y
                    ] != EMPTY)
                {
                    continue;
                }

                int distance =
                    Mathf.Abs(
                        candidateRoomIndex.x -
                        startingRoomIndex.x
                    ) +
                    Mathf.Abs(
                        candidateRoomIndex.y -
                        startingRoomIndex.y
                    );

                if (distance > bestDistance ||
                    (distance == bestDistance &&
                     dungeonRandom.NextDouble() < 0.5f))
                {
                    bestDistance = distance;

                    bestCorridorIndex = corridorIndex;

                    bestRoomIndex = candidateRoomIndex;

                    foundPosition = true;
                }
            }
        }

        if (!foundPosition)
        {
            Debug.LogError(
                "Nie znaleziono miejsca na TeleportationRoom!"
            );

            return;
        }

        GameObject corridorPrefab =
            bestCorridorIndex.x != bestRoomIndex.x
                ? ActiveHorizontalCorridor
                : ActiveVerticalCorridor;

        if (corridorPrefab == null)
        {
            Debug.LogError(
                "Brakuje prefabu korytarza dla TeleportationRoom!"
            );

            return;
        }

        CreatePiece(
            corridorPrefab,
            bestCorridorIndex,
            "TeleportationCorridor", bestCorridorIndex.x != bestRoomIndex.x ? 2 : 3
        );

        roomGrid[
            bestCorridorIndex.x,
            bestCorridorIndex.y
        ] = CORRIDOR;

        GameObject teleportRoom = CreatePiece(
            ActiveTeleportationRoom,
            bestRoomIndex,
            "TeleportationRoom", 1
        );

        teleportRoom.GetComponent<Room>().RoomIndex =
            bestRoomIndex;

        roomGrid[
            bestRoomIndex.x,
            bestRoomIndex.y
        ] = ROOM;

        roomObjects.Add(teleportRoom);

        roomCount++;

        Debug.Log(
            "TeleportationRoom wygenerowany. " +
            "Odleglosc od startu: " +
            bestDistance
        );
    }

    // ==========================================
    // EXTRA CONNECTIONS
    // ==========================================

    private void GenerateExtraConnections()
    {
        int extraConnections = 0;

        for (int x = 0; x < runtimeGridX; x++)
        {
            for (int y = 0; y < runtimeGridY; y++)
            {
                if (roomGrid[x, y] != ROOM)
                {
                    continue;
                }

                // Horizontal corridor

                if (x + 2 < runtimeGridX &&
                    roomGrid[x + 2, y] == ROOM &&
                    roomGrid[x + 1, y] == EMPTY)
                {
                    if (RandomRange(0f, 100f)
                            < runtimeExtraChance &&
                        ActiveHorizontalCorridor != null)
                    {
                        Vector2Int corridorIndex =
                            new Vector2Int(x + 1, y);

                        CreatePiece(
                            ActiveHorizontalCorridor,
                            corridorIndex,
                            "Extra-Horizontal-Corridor", 2
                        );

                        roomGrid[x + 1, y] = CORRIDOR;

                        extraConnections++;
                    }
                }

                // Vertical corridor

                if (y + 2 < runtimeGridY &&
                    roomGrid[x, y + 2] == ROOM &&
                    roomGrid[x, y + 1] == EMPTY)
                {
                    if (RandomRange(0f, 100f)
                            < runtimeExtraChance &&
                        ActiveVerticalCorridor != null)
                    {
                        Vector2Int corridorIndex =
                            new Vector2Int(x, y + 1);

                        CreatePiece(
                            ActiveVerticalCorridor,
                            corridorIndex,
                            "Extra-Vertical-Corridor", 3
                        );

                        roomGrid[x, y + 1] = CORRIDOR;

                        extraConnections++;
                    }
                }
            }
        }

        Debug.Log(
            "Dodatkowe polaczenia: " +
            extraConnections
        );
    }

    // ==========================================
    // DOORS
    // ==========================================

    private void GenerateDoors()
    {
        foreach (GameObject roomObject in roomObjects)
        {
            Room room = roomObject.GetComponent<Room>();

            if (room == null)
            {
                continue;
            }

            Vector2Int roomIndex = room.RoomIndex;

            Vector2Int[] directions =
            {
                Vector2Int.up,
                Vector2Int.down,
                Vector2Int.left,
                Vector2Int.right
            };

            foreach (Vector2Int direction in directions)
            {
                Vector2Int corridorIndex =
                    roomIndex + direction;

                if (IsInsideGrid(corridorIndex) &&
                    roomGrid[
                        corridorIndex.x,
                        corridorIndex.y
                    ] == CORRIDOR)
                {
                    Debug.Log(
                        "ZNALEZIONO KORYTARZ przy pokoju: " +
                        roomIndex
                    );

                    room.OpenWall(direction);
                }
            }
        }
    }

    // ==========================================
    // FINISH GENERATION
    // ==========================================

    private void FinishGeneration()
    {
        if (generationComplete)
        {
            return;
        }

        int normalRoomCount = roomCount;
        if (pendingQuestRooms.Count > 0)
            Debug.LogWarning("[QuestMap] No capacity for " + pendingQuestRooms.Count +
                " eligible quest room(s). Increase Max Rooms or available grid space.", this);

        GenerateTeleportationRoom();

        GenerateExtraConnections();

        GenerateDoors();
        GenerateBlackRooms();

        Debug.Log(
            "Generation complete. Zwykle pokoje: " +
            normalRoomCount +
            (roomCount > normalRoomCount
                ? " + TeleportationRoom"
                : " (brak TeleportationRoom)")
        );

        string json = JsonUtility.ToJson(layout);
        List<FixedString4096Bytes> chunks = new List<FixedString4096Bytes>();
        int offset = 0;
        while (offset < json.Length)
        {
            int length = Mathf.Min(LayoutChunkChars, json.Length - offset);
            if (offset + length < json.Length && char.IsHighSurrogate(json[offset + length - 1]))
                length--;
            chunks.Add(new FixedString4096Bytes(json.Substring(offset, length)));
            offset += length;
        }
        if (chunks.Count == 0 || chunks.Count > MaxLayoutChunks)
        {
            Debug.LogError("[RoomManager] Map exceeds supported layout size.", this);
            enabled = false;
            return;
        }

        layoutChunkCount.Value = 0;
        layoutChunks.Clear();
        foreach (FixedString4096Bytes chunk in chunks)
            layoutChunks.Add(chunk);
        layoutChunkCount.Value = chunks.Count;

        generationComplete = true;
        SpawnQuestContent();
    }

    // ==========================================
    // QUEST MAP PROFILES AND SPECIAL CONTENT
    // ==========================================

    private bool TryConfigureProfile(string profileId)
    {
        activeProfile = null;
        geometryProfile = null;
        if (!string.IsNullOrEmpty(profileId))
        {
            int matches = 0;
            foreach (QuestDungeonProfile candidate in availableProfiles ?? System.Array.Empty<QuestDungeonProfile>())
            {
                if (candidate == null || candidate.profileId != profileId || !candidate.IsValidId) continue;
                matches++;
                activeProfile = candidate;
            }
            if (matches != 1 || !activeProfile.TryValidateGenerationOverrides(out _))
            {
                activeProfile = null;
                return false;
            }
        }

        geometryProfile = activeProfile;
        ApplyTierContent();

        if (IsServer && layout != null)
            layout.profileId = activeProfile != null ? activeProfile.profileId : "";
        return true;
    }

    // Preflight for next-map rolls. Only logical, registered maps can be destinations.
    internal bool IsRegisteredTier(QuestDungeonProfile profile, DungeonTier tier)
    {
        if (profile == null || !profile.IsValidId || !profile.TryValidateGenerationOverrides(out _))
            return false;
        int count = 0;
        foreach (var item in availableProfiles ?? System.Array.Empty<QuestDungeonProfile>())
            if (item != null && item.profileId == profile.profileId)
            {
                if (item != profile) return false;
                count++;
            }
        if (count != 1) return false;
        bool found = false;
        foreach (var entry in tierMapVariants ?? System.Array.Empty<DungeonTierMapVariant>())
        {
            if (entry == null || entry.baseProfile != profile || entry.tier != tier) continue;
            if (found || entry.mapVariant == null || !entry.mapVariant.IsValidId ||
                !entry.mapVariant.TryValidateGenerationOverrides(out _)) return false;
            if (entry.mapVariant != profile)
            {
                if (entry.mapVariant.profileId == profile.profileId) return false;
                foreach (var logical in availableProfiles ?? System.Array.Empty<QuestDungeonProfile>())
                    if (logical == entry.mapVariant || (logical != null &&
                        logical.profileId == entry.mapVariant.profileId)) return false;
            }
            found = true;
        }
        return true;
    }

    private bool TryConfigureTierGeometry(DungeonTier tier)
    {
        geometryProfile = activeProfile;
        if (activeProfile != null && !activeProfile.RequiresStoryAccess)
        {
            if (!IsRegisteredTier(activeProfile, tier)) return false;
            bool found = false;
            foreach (var entry in tierMapVariants ?? System.Array.Empty<DungeonTierMapVariant>())
            {
                if (entry == null || entry.baseProfile != activeProfile || entry.tier != tier) continue;
                if (found || entry.mapVariant == null || !entry.mapVariant.IsValidId ||
                    !entry.mapVariant.TryValidateGenerationOverrides(out _))
                    return false;
                // Variant assets must never be selectable as independent ticket maps.
                if (entry.mapVariant != activeProfile)
                    foreach (var selectable in availableProfiles ?? System.Array.Empty<QuestDungeonProfile>())
                        if (selectable == entry.mapVariant) return false;
                if (entry.mapVariant != activeProfile && entry.mapVariant.profileId == activeProfile.profileId)
                    return false;
                geometryProfile = entry.mapVariant;
                found = true;
            }
            if (!found && tier != DungeonTier.T1 && IsServer)
                Debug.LogWarning("[Tier Map] No separate " + tier + " asset for " +
                    activeProfile.profileId + "; using base profile.", this);
        }
        ApplyTierContent();
        return true;
    }

    private void ApplyTierContent()
    {
        ApplyGenerationSettings();
        activeQuestRooms.Clear();
        QuestDungeonProfile content = geometryProfile != null ? geometryProfile : activeProfile;
        if (content == null || content.includeDefaultQuestRooms)
            activeQuestRooms.AddRange(defaultQuestRooms ?? System.Array.Empty<QuestRoomRule>());
        if (content != null)
            activeQuestRooms.AddRange(content.questRooms ?? System.Array.Empty<QuestRoomRule>());
    }

    private GameObject ResolvePiecePrefab(MapPiece piece)
    {
        if (piece == null) return null;
        switch (piece.kind)
        {
            case 0: return ActiveStartingRoom;
            case 1: return ActiveTeleportationRoom;
            case 2: return ActiveHorizontalCorridor;
            case 3: return ActiveVerticalCorridor;
            case 4:
                GameObject[] ordinary = ActiveRoomPrefabs;
                return ordinary != null && piece.variant >= 0 && piece.variant < ordinary.Length
                    ? ordinary[piece.variant] : null;
            case 5:
                return piece.variant >= 0 && piece.variant < activeQuestRooms.Count
                    ? activeQuestRooms[piece.variant]?.roomPrefab : null;
            default: return null;
        }
    }

    private bool IsReservedQuestRoom(GameObject prefab)
    {
        if (ContainsQuestRoom(defaultQuestRooms, prefab)) return true;
        foreach (QuestDungeonProfile profile in availableProfiles ?? System.Array.Empty<QuestDungeonProfile>())
            if (profile != null && ContainsQuestRoom(profile.questRooms, prefab)) return true;
        return false;
    }

    private static bool ContainsQuestRoom(QuestRoomRule[] rules, GameObject prefab)
    {
        if (rules == null) return false;
        foreach (QuestRoomRule rule in rules)
            if (rule != null && rule.roomPrefab == prefab) return true;
        return false;
    }

    private void QueueQuestRooms()
    {
        pendingQuestRooms.Clear();
        if (expedition == null) return;

        HashSet<string> considered = new HashSet<string>(System.StringComparer.Ordinal);
        List<int> chosen = new List<int>();
        for (int i = 0; i < activeQuestRooms.Count; i++)
        {
            QuestRoomRule rule = activeQuestRooms[i];
            if (rule == null || !ItemDatabase.IsValidItemId(rule.contentId) ||
                rule.roomPrefab == null || rule.roomPrefab.GetComponent<Room>() == null ||
                rule.roomPrefab.scene.IsValid() || !rule.roomPrefab.activeSelf ||
                float.IsNaN(rule.spawnChance) || rule.spawnChance < 0f || rule.spawnChance > 100f ||
                rule.roomPrefab.GetComponentInChildren<NetworkObject>(true) != null ||
                rule.roomPrefab == ActiveStartingRoom || rule.roomPrefab == ActiveTeleportationRoom ||
                rule.requirements == null || !rule.requirements.HasConditions)
            {
                Debug.LogWarning("[QuestMap] Invalid special room rule at index " + i, this);
                continue;
            }

            if (!expedition.Allows(rule.requirements, out _)) continue;
            // Alternative rules sharing the same ID cannot roll a second time.
            if (!considered.Add(rule.contentId)) continue;
            if (dungeonRandom.NextDouble() * 100.0 < rule.spawnChance)
                chosen.Add(i);
        }

        // Randomize priority if there are more eligible special rooms than slots.
        for (int i = chosen.Count - 1; i > 0; i--)
        {
            int other = RandomRange(0, i + 1);
            int temp = chosen[i];
            chosen[i] = chosen[other];
            chosen[other] = temp;
        }
        foreach (int i in chosen)
            pendingQuestRooms.Enqueue(i);
    }

    private void SpawnQuestContent()
    {
        if (!IsServer || expedition == null) return;

        Dictionary<string, List<QuestSpawnPoint>> groups =
            new Dictionary<string, List<QuestSpawnPoint>>(System.StringComparer.Ordinal);
        foreach (QuestSpawnPoint point in FindObjectsByType<QuestSpawnPoint>(FindObjectsSortMode.None))
        {
            if (point.gameObject.scene != gameObject.scene || !point.IsConfigured ||
                !expedition.Allows(point.requirements, out _))
                continue;

            if (!groups.TryGetValue(point.contentId, out List<QuestSpawnPoint> group))
            {
                group = new List<QuestSpawnPoint>();
                groups.Add(point.contentId, group);
            }
            group.Add(point);
        }

        HashSet<string> npcIds = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (QuestNpc npc in FindObjectsByType<QuestNpc>(FindObjectsSortMode.None))
            if (npc.gameObject.scene == gameObject.scene && !string.IsNullOrEmpty(npc.npcId))
                npcIds.Add(npc.npcId);

        List<string> ids = new List<string>(groups.Keys);
        ids.Sort(System.StringComparer.Ordinal);
        foreach (string id in ids)
        {
            List<QuestSpawnPoint> group = groups[id];
            QuestSpawnPoint point = group[RandomRange(0, group.Count)];
            if (dungeonRandom.NextDouble() * 100.0 >= point.spawnChance) continue;

            // NPC IDs must be unique in the scene even if two content IDs differ.
            HashSet<string> newNpcIds = new HashSet<string>(System.StringComparer.Ordinal);
            bool duplicate = false;
            foreach (QuestNpc npc in point.prefab.GetComponentsInChildren<QuestNpc>(true))
                if (string.IsNullOrWhiteSpace(npc.npcId) || npcIds.Contains(npc.npcId) ||
                    !newNpcIds.Add(npc.npcId))
                {
                    duplicate = true;
                    break;
                }
            if (duplicate)
            {
                Debug.LogWarning("[QuestMap] Skipping duplicate or invalid NPC ID for " + id, point);
                continue;
            }

            NetworkObject spawned = null;
            try
            {
                Transform at = point.SpawnTransform;
                spawned = Instantiate(point.prefab, at.position, at.rotation);
                SceneManager.MoveGameObjectToScene(spawned.gameObject, gameObject.scene);
                spawned.Spawn(true);
                if (!spawned.IsSpawned)
                {
                    Destroy(spawned.gameObject);
                    Debug.LogWarning("[QuestMap] Could not spawn " + id + ". Check GameNetworkPrefabs.", point);
                    continue;
                }

                npcIds.UnionWith(newNpcIds);
                Debug.Log("[QuestMap] Spawned unique content: " + id, spawned);
            }
            catch (System.Exception exception)
            {
                if (spawned != null && !spawned.IsSpawned)
                    Destroy(spawned.gameObject);
                Debug.LogError("[QuestMap] Spawn failed for " + id + ": " + exception.Message, point);
            }
        }
    }

    // ==========================================
    // GIZMOS
    // ==========================================

    private void GenerateBlackRooms()
{
    if (blackFillerGenerator == null)
    {
        Debug.LogWarning(
            "[RoomManager] Missing BlackFillerGenerator!"
        );

        return;
    }

    blackFillerGenerator.Clear();

    if (!runtimeBlackFiller || roomGrid == null)
        return;

    blackFillerGenerator.Generate(
        roomGrid,
        runtimeGridX,
        runtimeGridY,
        startingRoomIndex,
        runtimeRoomWidth,
        runtimeRoomHeight,
        runtimeCorridorWidth,
        runtimeCorridorHeight,
        runtimeBlackBorder
    );
}

    private void OnDrawGizmos()
    {
        bool runtime = Application.isPlaying && generationStarted;
        int runtimeGridX = runtime ? this.runtimeGridX : gridSizeX;
        int runtimeGridY = runtime ? this.runtimeGridY : gridSizeY;
        float runtimeRoomWidth = runtime ? this.runtimeRoomWidth : roomWidth;
        float runtimeRoomHeight = runtime ? this.runtimeRoomHeight : roomHeight;
        float runtimeCorridorWidth = runtime ? this.runtimeCorridorWidth : corridorWidth;
        float runtimeCorridorHeight = runtime ? this.runtimeCorridorHeight : corridorHeight;
        Vector2Int referenceIndex = generationStarted
            ? startingRoomIndex
            : new Vector2Int(
                runtimeGridX / 2,
                runtimeGridY / 2
            );

        for (int x = 0; x < runtimeGridX; x++)
        {
            for (int y = 0; y < runtimeGridY; y++)
            {
                Vector2Int index =
                    new Vector2Int(x, y);

                Vector3 position =
                    new Vector3((runtimeRoomWidth + runtimeCorridorWidth) / 2f *
                        (x - runtimeGridX / 2), (runtimeRoomHeight + runtimeCorridorHeight) / 2f *
                        (y - runtimeGridY / 2), 0f);

                bool roomColumn =
                    Mathf.Abs(x - referenceIndex.x) % 2 == 0;

                bool roomRow =
                    Mathf.Abs(y - referenceIndex.y) % 2 == 0;

                float width = roomColumn
                    ? runtimeRoomWidth
                    : runtimeCorridorWidth;

                float height = roomRow
                    ? runtimeRoomHeight
                    : runtimeCorridorHeight;

                if (roomColumn && roomRow)
                {
                    // Room
                    Gizmos.color = Color.cyan;
                }
                else if (!roomColumn && roomRow)
                {
                    // Horizontal corridor
                    Gizmos.color = Color.yellow;
                }
                else if (roomColumn && !roomRow)
                {
                    // Vertical corridor
                    Gizmos.color = Color.green;
                }
                else
                {
                    // Empty intersection
                    Gizmos.color = Color.gray;
                }

                Gizmos.DrawWireCube(
                    position,
                    new Vector3(width, height, 0f)
                );
            }
        }
    }
}