
using System.Collections.Generic;
using UnityEngine;

public class RoomManager : MonoBehaviour
{
    [Header("Starting Room")]
    [SerializeField] GameObject startingRoomPrefab;

    [Header("Room Variants")]
    [SerializeField] GameObject[] roomPrefabs = new GameObject[3];

    [Header("Special Rooms")]
    [SerializeField] GameObject teleportationRoomPrefab;

    [Header("Corridor Prefabs")]
    [SerializeField] GameObject horizontalCorridorPrefab;
    [SerializeField] GameObject verticalCorridorPrefab;

    [Header("Door Prefabs")]
    [SerializeField] GameObject TopDoor;
    [SerializeField] GameObject BottomDoor;
    [SerializeField] GameObject LeftDoor;
    [SerializeField] GameObject RightDoor;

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

    private void Start()
    {
        Debug.Log("RoomManager uruchomiony!");

        if (gridSizeX < 5 || gridSizeY < 5)
        {
            Debug.LogError("Siatka musi mieć minimum 5x5!");
            enabled = false;
            return;
        }

        if (startingRoomPrefab == null ||
            teleportationRoomPrefab == null ||
            roomPrefabs == null ||
            roomPrefabs.Length == 0)
        {
            Debug.LogError("Nie przypisano wszystkich prefabów pokoi!");
            enabled = false;
            return;
        }

        roomGrid = new int[gridSizeX, gridSizeY];

        targetRoomCount = Random.Range(minRooms, maxRooms + 1);

        Debug.Log("Docelowa liczba zwykłych pokoi: " + targetRoomCount);

        // Losowa pozycja pokoju startowego.
        startingRoomIndex = new Vector2Int(
            Random.Range(2, gridSizeX - 2),
            Random.Range(2, gridSizeY - 2)
        );

        GenerateStartingRoom();
    }

    private void Update()
    {
        if (generationComplete)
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

        return validPrefabs[Random.Range(0, validPrefabs.Count)];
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

        GameObject initialRoom = Instantiate(
            startingRoomPrefab,
            GetPositionFromGridIndex(startingRoomIndex),
            Quaternion.identity
        );

        initialRoom.name = "StartingRoom";

        initialRoom.GetComponent<Room>().RoomIndex = startingRoomIndex;

        roomGrid[startingRoomIndex.x, startingRoomIndex.y] = ROOM;

        roomObjects.Add(initialRoom);

        roomCount = 1;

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
            int randomIndex = Random.Range(i, shuffledRooms.Count);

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
                int randomIndex = Random.Range(i, directions.Count);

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
        Instantiate(
            corridorPrefab,
            GetPositionFromGridIndex(corridorIndex),
            Quaternion.identity
        ).name = "Corridor-" + roomCount;

        roomGrid[corridorIndex.x, corridorIndex.y] = CORRIDOR;

        // Tworzenie pokoju.
        GameObject newRoom = Instantiate(
            selectedRoomPrefab,
            GetPositionFromGridIndex(newRoomIndex),
            Quaternion.identity
        );

        newRoom.name = "Room-" + (roomCount + 1);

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
                    (distance == bestDistance && Random.value < 0.5f))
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

        Vector2Int finalDirection = bestCorridorIndex -
                                    (bestRoomIndex -
                                    (bestRoomIndex - bestCorridorIndex) * 2);

        GameObject corridorPrefab = bestCorridorIndex.x !=
                                    (bestRoomIndex.x)
            ? horizontalCorridorPrefab
            : verticalCorridorPrefab;

        // Kierunek korytarza wynika z różnicy indeksów.
        Vector2Int parentRoomIndex = bestRoomIndex +
                                     (bestCorridorIndex - bestRoomIndex) * 2;

        corridorPrefab = bestCorridorIndex.x != parentRoomIndex.x
            ? horizontalCorridorPrefab
            : verticalCorridorPrefab;

        if (corridorPrefab == null)
        {
            Debug.LogError("Brakuje prefabu korytarza dla TeleportationRoom!");
            return;
        }

        Instantiate(
            corridorPrefab,
            GetPositionFromGridIndex(bestCorridorIndex),
            Quaternion.identity
        ).name = "TeleportationCorridor";

        roomGrid[bestCorridorIndex.x, bestCorridorIndex.y] = CORRIDOR;

        GameObject teleportRoom = Instantiate(
            teleportationRoomPrefab,
            GetPositionFromGridIndex(bestRoomIndex),
            Quaternion.identity
        );

        teleportRoom.name = "TeleportationRoom";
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
                    if (Random.Range(0f, 100f) < extraConnectionChance &&
                        horizontalCorridorPrefab != null)
                    {
                        Vector2Int corridorIndex = new Vector2Int(x + 1, y);

                        Instantiate(
                            horizontalCorridorPrefab,
                            GetPositionFromGridIndex(corridorIndex),
                            Quaternion.identity
                        ).name = "Extra-Horizontal-Corridor";

                        roomGrid[x + 1, y] = CORRIDOR;
                        extraConnections++;
                    }
                }

                // Połączenie pionowe.
                if (y + 2 < gridSizeY &&
                    roomGrid[x, y + 2] == ROOM &&
                    roomGrid[x, y + 1] == EMPTY)
                {
                    if (Random.Range(0f, 100f) < extraConnectionChance &&
                        verticalCorridorPrefab != null)
                    {
                        Vector2Int corridorIndex = new Vector2Int(x, y + 1);

                        Instantiate(
                            verticalCorridorPrefab,
                            GetPositionFromGridIndex(corridorIndex),
                            Quaternion.identity
                        ).name = "Extra-Vertical-Corridor";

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

    private void GenerateDoors()
    {
        int doorsCreated = 0;

        foreach (GameObject room in roomObjects)
        {
            Vector2Int roomIndex = room.GetComponent<Room>().RoomIndex;
            Vector3 roomPosition = room.transform.position;

            // GÓRA
            if (IsInsideGrid(roomIndex + Vector2Int.up) &&
                roomGrid[roomIndex.x, roomIndex.y + 1] == CORRIDOR &&
                TopDoor != null)
            {
                Instantiate(
                    TopDoor,
                    roomPosition + Vector3.up * (roomHeight / 2f),
                    Quaternion.identity
                );

                doorsCreated++;
            }

            // DÓŁ
            if (IsInsideGrid(roomIndex + Vector2Int.down) &&
                roomGrid[roomIndex.x, roomIndex.y - 1] == CORRIDOR &&
                BottomDoor != null)
            {
                Instantiate(
                    BottomDoor,
                    roomPosition + Vector3.down * (roomHeight / 2f),
                    Quaternion.identity
                );

                doorsCreated++;
            }

            // LEWO
            if (IsInsideGrid(roomIndex + Vector2Int.left) &&
                roomGrid[roomIndex.x - 1, roomIndex.y] == CORRIDOR &&
                LeftDoor != null)
            {
                Instantiate(
                    LeftDoor,
                    roomPosition + Vector3.left * (roomWidth / 2f),
                    Quaternion.identity
                );

                doorsCreated++;
            }

            // PRAWO
            if (IsInsideGrid(roomIndex + Vector2Int.right) &&
                roomGrid[roomIndex.x + 1, roomIndex.y] == CORRIDOR &&
                RightDoor != null)
            {
                Instantiate(
                    RightDoor,
                    roomPosition + Vector3.right * (roomWidth / 2f),
                    Quaternion.identity
                );

                doorsCreated++;
            }
        }

        Debug.Log("Utworzono drzwi: " + doorsCreated);
    }

    // ==========================================
    // FINISH GENERATION
    // ==========================================

    private void FinishGeneration()
    {
        if (generationComplete)
            return;

        GenerateTeleportationRoom();

        GenerateExtraConnections();

        GenerateDoors();

        Debug.Log(
            "Generation complete. Zwykłe pokoje: " +
            (roomCount - 1) +
            " + TeleportationRoom"
        );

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
