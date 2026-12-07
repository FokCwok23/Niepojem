
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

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
        public int width, height, cellWidth, cellHeight;
        public List<MapPiece> pieces = new List<MapPiece>();
    }

    private MapLayout layout;
    private readonly NetworkVariable<Unity.Collections.FixedString4096Bytes> layoutJson =
        new NetworkVariable<Unity.Collections.FixedString4096Bytes>();
    public int DungeonSeed => dungeonSeed.Value;

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            dungeonSeed.Value = UnityEngine.Random.Range(1, int.MaxValue);
            layout = new MapLayout { width = gridSizeX, height = gridSizeY,
                cellWidth = roomWidth, cellHeight = roomHeight };
            InitializeGeneration();
        }
        else
        {
            layoutJson.OnValueChanged += OnLayoutChanged;
            if (layoutJson.Value.Length > 0)
                BuildClientMap(layoutJson.Value.ToString());
        }
    }

    private void OnLayoutChanged(Unity.Collections.FixedString4096Bytes oldValue,
        Unity.Collections.FixedString4096Bytes newValue)
    {
        if (newValue.Length > 0) BuildClientMap(newValue.ToString());
    }

    public override void OnNetworkDespawn()
    {
        layoutJson.OnValueChanged -= OnLayoutChanged;
    }

    private GameObject CreatePiece(GameObject prefab, Vector2Int index, string objectName)
    {
        int kind = prefab == startingRoomPrefab ? 0 : prefab == teleportationRoomPrefab ? 1 :
            prefab == horizontalCorridorPrefab ? 2 : prefab == verticalCorridorPrefab ? 3 : 4;
        layout.pieces.Add(new MapPiece { kind = kind, variant = kind == 4 ? System.Array.IndexOf(roomPrefabs, prefab) : 0,
            x = index.x, y = index.y, objectName = objectName });
        GameObject obj = Instantiate(prefab, GetPositionFromGridIndex(index), Quaternion.identity);
        obj.name = objectName;
        return obj;
    }

    private void BuildClientMap(string json)
    {
        if (generationStarted) return;
        generationStarted = true;
        MapLayout data = JsonUtility.FromJson<MapLayout>(json);
        gridSizeX = data.width; gridSizeY = data.height;
        roomWidth = data.cellWidth; roomHeight = data.cellHeight;
        roomGrid = new int[gridSizeX, gridSizeY];
        foreach (MapPiece piece in data.pieces)
        {
            GameObject prefab = piece.kind == 0 ? startingRoomPrefab : piece.kind == 1 ? teleportationRoomPrefab :
                piece.kind == 2 ? horizontalCorridorPrefab : piece.kind == 3 ? verticalCorridorPrefab : roomPrefabs[piece.variant];
            Vector2Int index = new Vector2Int(piece.x, piece.y);
            GameObject obj = Instantiate(prefab, GetPositionFromGridIndex(index), Quaternion.identity);
            obj.name = piece.objectName;
            bool corridor = piece.kind == 2 || piece.kind == 3;
            roomGrid[index.x, index.y] = corridor ? CORRIDOR : ROOM;
            if (!corridor)
            {
                obj.GetComponent<Room>().RoomIndex = index;
                roomObjects.Add(obj);
                roomCount++;
                if (piece.kind == 0) { startingRoomIndex = index; PlayerSpawnPoint = obj.transform.Find("PlayerSpawnPoint"); }
            }
        }
        GenerateDoors();
        generationComplete = true;
        Debug.Log("Mapa odebrana od hosta: " + data.pieces.Count + " elementow");
    }
    [Header("Starting Room")]
    [SerializeField] GameObject startingRoomPrefab;

    [Header("Room Variants")]
    [SerializeField] GameObject[] roomPrefabs = new GameObject[3];

    [Header("Special Rooms")]
    [SerializeField] GameObject teleportationRoomPrefab;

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

    private int roomWidth = 25;
    private int roomHeight = 15;

    private const int EMPTY = 0;
    private const int ROOM = 1;
    private const int CORRIDOR = 2;

    private int[,] roomGrid;

    private int targetRoomCount;
    private int roomCount;

    private Vector2Int startingRoomIndex;

    private List<GameObject> roomObjects = new List<GameObject>();

    private bool generationComplete = false;
    public static RoomManager Instance;

    public bool GenerationComplete => generationComplete;

    public Transform PlayerSpawnPoint { get; private set; }

    private void Awake()
    {
        Instance = this;
    }


    private void InitializeGeneration()
    {
        if (generationStarted)
        return;

        generationStarted = true;

        dungeonRandom = new System.Random(dungeonSeed.Value);

        Debug.Log("Dungeon Seed: " + dungeonSeed.Value);
        Debug.Log("RoomManager uruchomiony!");

        if (minRooms < 1 || maxRooms < minRooms || maxRooms == int.MaxValue)
        {
            Debug.LogError("Niepoprawny zakres liczby pokoi!");
            enabled = false;
            return;
        }

        if (gridSizeX < 5 || gridSizeY < 5)
        {
            Debug.LogError("Siatka musi mieć minimum 5x5!");
            enabled = false;
            return;
        }

        if (startingRoomPrefab == null ||
        teleportationRoomPrefab == null ||
        roomPrefabs == null ||
        roomPrefabs.Length == 0 ||
        horizontalCorridorPrefab == null ||
        verticalCorridorPrefab == null ||
        startingRoomPrefab.GetComponent<Room>() == null ||
        teleportationRoomPrefab.GetComponent<Room>() == null)
        {
            Debug.LogError("Nie przypisano wszystkich prefabów pokoi!");
            enabled = false;
            return;
        }

        roomGrid = new int[gridSizeX, gridSizeY];

        targetRoomCount = RandomRange(minRooms, maxRooms + 1);

        Debug.Log("Docelowa liczba zwykłych pokoi: " + targetRoomCount);

        startingRoomIndex = new Vector2Int(
        RandomRange(2, gridSizeX - 2),
        RandomRange(2, gridSizeY - 2)
        );

        GenerateStartingRoom();
        if (PlayerSpawnPoint == null)
        enabled = false;
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer || !generationStarted || generationComplete)
        return;

        if (roomCount >= targetRoomCount)
        {
            FinishGeneration();
            return;
        }

        // Każda próba wybiera losowy istniejący pokój
        // i próbuje rozbudować mapę.
        if (!TryGenerateFromExistingRooms())
        {
            Debug.LogWarning("Brak wolnego miejsca na kolejne pokoje.");
            FinishGeneration();
        }
    }

    private bool IsInsideGrid(Vector2Int index)
    {
        return index.x >= 0 &&
        index.x < gridSizeX &&
        index.y >= 0 &&
        index.y < gridSizeY;
    }

    private Vector3 GetPositionFromGridIndex(Vector2Int gridIndex)
    {
        return new Vector3(
        roomWidth * (gridIndex.x - gridSizeX / 2),
        roomHeight * (gridIndex.y - gridSizeY / 2),
        0
        );
    }

    private bool IsWithinGenerationArea(Vector2Int roomIndex)
    {
        int distanceX = Mathf.Abs(roomIndex.x - startingRoomIndex.x);
        int distanceY = Mathf.Abs(roomIndex.y - startingRoomIndex.y);

        return Mathf.Max(distanceX, distanceY) <= maxRoomDistanceFromStart;
    }

    private GameObject GetRandomRoomPrefab()
    {
        List<GameObject> validPrefabs = new List<GameObject>();

        foreach (GameObject prefab in roomPrefabs)
        {
            if (prefab != null && prefab.GetComponent<Room>() != null)
            validPrefabs.Add(prefab);
        }

        if (validPrefabs.Count == 0)
        {
            Debug.LogError("Brak poprawnych prefabów Room!");
            return null;
        }

        return validPrefabs[RandomRange(0, validPrefabs.Count)];
    }

    // ==========================================
    // STARTING ROOM
    // ==========================================

    private void GenerateStartingRoom()
    {
        if (startingRoomPrefab.GetComponent<Room>() == null)
        {
            Debug.LogError("Starting Room nie posiada komponentu Room!");
            return;
        }

        GameObject initialRoom = CreatePiece(startingRoomPrefab, startingRoomIndex, "StartingRoom");

        initialRoom.GetComponent<Room>().RoomIndex = startingRoomIndex;

        roomGrid[startingRoomIndex.x, startingRoomIndex.y] = ROOM;

        roomObjects.Add(initialRoom);

        roomCount = 1;

        Transform spawn = initialRoom.transform.Find("PlayerSpawnPoint");

        if (spawn == null)
        {
            Debug.LogError("Starting Room nie posiada PlayerSpawnPoint!");
        }
        else
        {
            PlayerSpawnPoint = spawn;
        }
        Debug.Log("Starting Room wygenerowany: " + startingRoomIndex);
    }

    // ==========================================
    // AVAILABLE DIRECTIONS
    // ==========================================

    private List<Vector2Int> GetAvailableDirections(Vector2Int roomIndex)
    {
        List<Vector2Int> directions = new List<Vector2Int>();

        Vector2Int[] possibleDirections =
        {
            Vector2Int.up,
            Vector2Int.right,
            Vector2Int.down,
            Vector2Int.left
        };

        foreach (Vector2Int direction in possibleDirections)
        {
            Vector2Int corridorIndex = roomIndex + direction;
            Vector2Int nextRoomIndex = roomIndex + direction * 2;

            if (!IsInsideGrid(corridorIndex) ||
            !IsInsideGrid(nextRoomIndex))
            continue;

            if (!IsWithinGenerationArea(nextRoomIndex))
            continue;

            if (roomGrid[corridorIndex.x, corridorIndex.y] == EMPTY &&
            roomGrid[nextRoomIndex.x, nextRoomIndex.y] == EMPTY)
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
        List<GameObject> shuffledRooms = new List<GameObject>(roomObjects);

        // Mieszanie kolejności pokoi.
        for (int i = 0; i < shuffledRooms.Count; i++)
        {
            int randomIndex = RandomRange(i, shuffledRooms.Count);

            GameObject temp = shuffledRooms[i];
            shuffledRooms[i] = shuffledRooms[randomIndex];
            shuffledRooms[randomIndex] = temp;
        }

        foreach (GameObject room in shuffledRooms)
        {
            Vector2Int roomIndex = room.GetComponent<Room>().RoomIndex;

            List<Vector2Int> directions = GetAvailableDirections(roomIndex);

            // Mieszanie kierunków.
            for (int i = 0; i < directions.Count; i++)
            {
                int randomIndex = RandomRange(i, directions.Count);

                Vector2Int temp = directions[i];
                directions[i] = directions[randomIndex];
                directions[randomIndex] = temp;
            }

            foreach (Vector2Int corridorIndex in directions)
            {
                if (roomCount >= targetRoomCount)
                return true;

                if (TryGenerateRoom(corridorIndex, roomIndex))
                return true;
            }
        }

        return false;
    }

    private bool TryGenerateRoom(
    Vector2Int corridorIndex,
    Vector2Int previousRoomIndex)
    {
        Vector2Int direction = corridorIndex - previousRoomIndex;

        // Zabezpieczenie przed diagonalnymi połączeniami.
        if (Mathf.Abs(direction.x) + Mathf.Abs(direction.y) != 1)
        return false;

        Vector2Int newRoomIndex = previousRoomIndex + direction * 2;

        if (!IsInsideGrid(corridorIndex) ||
        !IsInsideGrid(newRoomIndex))
        return false;

        if (roomGrid[corridorIndex.x, corridorIndex.y] != EMPTY ||
        roomGrid[newRoomIndex.x, newRoomIndex.y] != EMPTY)
        return false;

        GameObject corridorPrefab = direction.x != 0
        ? horizontalCorridorPrefab
        : verticalCorridorPrefab;

        GameObject selectedRoomPrefab = GetRandomRoomPrefab();

        if (corridorPrefab == null || selectedRoomPrefab == null)
        return false;

        // Tworzenie korytarza.
        CreatePiece(corridorPrefab, corridorIndex, "Corridor-" + roomCount);

        roomGrid[corridorIndex.x, corridorIndex.y] = CORRIDOR;

        // Tworzenie pokoju.
        GameObject newRoom = CreatePiece(selectedRoomPrefab, newRoomIndex, "Room-" + (roomCount + 1));

        newRoom.GetComponent<Room>().RoomIndex = newRoomIndex;

        roomGrid[newRoomIndex.x, newRoomIndex.y] = ROOM;

        roomObjects.Add(newRoom);

        roomCount++;

        return true;
    }

    // ==========================================
    // TELEPORTATION ROOM
    // ==========================================

    private void GenerateTeleportationRoom()
    {
        if (teleportationRoomPrefab.GetComponent<Room>() == null)
        {
            Debug.LogError("TeleportationRoom nie posiada komponentu Room!");
            return;
        }

        Vector2Int bestCorridorIndex = Vector2Int.zero;
        Vector2Int bestRoomIndex = Vector2Int.zero;

        int bestDistance = -1;
        bool foundPosition = false;

        // Sprawdzamy wszystkie możliwe miejsca przy istniejących pokojach.
        foreach (GameObject room in roomObjects)
        {
            Vector2Int roomIndex = room.GetComponent<Room>().RoomIndex;

            Vector2Int[] directions =
            {
                Vector2Int.up,
                Vector2Int.right,
                Vector2Int.down,
                Vector2Int.left
            };

            foreach (Vector2Int direction in directions)
            {
                Vector2Int corridorIndex = roomIndex + direction;
                Vector2Int candidateRoomIndex = roomIndex + direction * 2;

                if (!IsInsideGrid(corridorIndex) ||
                !IsInsideGrid(candidateRoomIndex))
                continue;

                if (roomGrid[corridorIndex.x, corridorIndex.y] != EMPTY ||
                roomGrid[candidateRoomIndex.x, candidateRoomIndex.y] != EMPTY)
                continue;

                // Odległość Manhattan od Starting Room.
                int distance =
                Mathf.Abs(candidateRoomIndex.x - startingRoomIndex.x) +
                Mathf.Abs(candidateRoomIndex.y - startingRoomIndex.y);

                if (distance > bestDistance ||
                (distance == bestDistance && dungeonRandom.NextDouble() < 0.5f))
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
            Debug.LogError("Nie znaleziono miejsca na TeleportationRoom!");
            return;
        }

        GameObject corridorPrefab = bestCorridorIndex.x != bestRoomIndex.x
        ? horizontalCorridorPrefab
        : verticalCorridorPrefab;

        if (corridorPrefab == null)
        {
            Debug.LogError("Brakuje prefabu korytarza dla TeleportationRoom!");
            return;
        }

        CreatePiece(corridorPrefab, bestCorridorIndex, "TeleportationCorridor");

        roomGrid[bestCorridorIndex.x, bestCorridorIndex.y] = CORRIDOR;

        GameObject teleportRoom = CreatePiece(teleportationRoomPrefab, bestRoomIndex, "TeleportationRoom");
        teleportRoom.GetComponent<Room>().RoomIndex = bestRoomIndex;

        roomGrid[bestRoomIndex.x, bestRoomIndex.y] = ROOM;

        roomObjects.Add(teleportRoom);
        roomCount++;

        Debug.Log(
        "TeleportationRoom wygenerowany. Odległość od startu: " +
        bestDistance
        );
    }

    // ==========================================
    // EXTRA CONNECTIONS
    // ==========================================

    private void GenerateExtraConnections()
    {
        int extraConnections = 0;

        for (int x = 0; x < gridSizeX; x++)
        {
            for (int y = 0; y < gridSizeY; y++)
            {
                if (roomGrid[x, y] != ROOM)
                continue;

                // Połączenie poziome.
                if (x + 2 < gridSizeX &&
                roomGrid[x + 2, y] == ROOM &&
                roomGrid[x + 1, y] == EMPTY)
                {
                    if (RandomRange(0f, 100f) < extraConnectionChance &&
                    horizontalCorridorPrefab != null)
                    {
                        Vector2Int corridorIndex = new Vector2Int(x + 1, y);

                        CreatePiece(horizontalCorridorPrefab, corridorIndex, "Extra-Horizontal-Corridor");

                        roomGrid[x + 1, y] = CORRIDOR;
                        extraConnections++;
                    }
                }

                // Połączenie pionowe.
                if (y + 2 < gridSizeY &&
                roomGrid[x, y + 2] == ROOM &&
                roomGrid[x, y + 1] == EMPTY)
                {
                    if (RandomRange(0f, 100f) < extraConnectionChance &&
                    verticalCorridorPrefab != null)
                    {
                        Vector2Int corridorIndex = new Vector2Int(x, y + 1);

                        CreatePiece(verticalCorridorPrefab, corridorIndex, "Extra-Vertical-Corridor");

                        roomGrid[x, y + 1] = CORRIDOR;
                        extraConnections++;
                    }
                }
            }
        }

        Debug.Log("Dodatkowe połączenia: " + extraConnections);
    }

    // ==========================================
    // DOORS
    // ==========================================




    void GenerateDoors()
    {
        foreach (GameObject roomObject in roomObjects)
        {
            Room room = roomObject.GetComponent<Room>();

            if (room == null)
            continue;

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
                Vector2Int corridorIndex = roomIndex + direction;

                if (IsInsideGrid(corridorIndex) &&
                roomGrid[corridorIndex.x, corridorIndex.y] == CORRIDOR)
                {
                    Debug.Log("ZNALEZIONO KORYTARZ przy pokoju: " + roomIndex);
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
        return;

        int normalRoomCount = roomCount;
        GenerateTeleportationRoom();

        GenerateExtraConnections();

        GenerateDoors();

        Debug.Log(
        "Generation complete. Zwykłe pokoje: " +
        normalRoomCount +
        (roomCount > normalRoomCount ? " + TeleportationRoom" : " (brak TeleportationRoom)")
        );

        string json = JsonUtility.ToJson(layout);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > 4093)
        {
            Debug.LogError("Mapa przekracza limit danych sieciowych 4093 bajtow.");
            enabled = false;
            return;
        }
        layoutJson.Value = new Unity.Collections.FixedString4096Bytes(json);
        generationComplete = true;
    }

    // ==========================================
    // GIZMOS
    // ==========================================

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;

        for (int x = 0; x < gridSizeX; x++)
        {
            for (int y = 0; y < gridSizeY; y++)
            {
                Vector3 position = GetPositionFromGridIndex(
                new Vector2Int(x, y)
                );

                Gizmos.DrawWireCube(
                position,
                new Vector3(roomWidth, roomHeight, 0)
                );
            }
        }
    }
}
