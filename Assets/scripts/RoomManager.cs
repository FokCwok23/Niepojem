using System.Collections.Generic;
using UnityEngine;
public class RoomManager : MonoBehaviour
{
    [SerializeField] GameObject roomPrefab;

    [SerializeField] GameObject horizontalCorridorPrefab;
    [SerializeField] GameObject verticalCorridorPrefab;    
    [SerializeField] int minRooms = 5;
    [SerializeField] int maxRooms = 15;
    int roomWidth = 25;
    int roomHeight = 15;

    int gridSizeX = 10;
    int gridSizeY = 10;

    private List<GameObject> roomObjects = new List<GameObject>();
    private Queue<Vector2Int> roomQueue = new Queue<Vector2Int>();

    private int[,] roomGrid;

    private int roomCount;

    private bool generationComplete = false;
    private void Start()
{
    Debug.Log("RoomManager uruchomiony!");

    roomGrid = new int[gridSizeX, gridSizeY];
    roomQueue = new Queue<Vector2Int>();

    Vector2Int initialRoomIndex = new Vector2Int(gridSizeX / 2, gridSizeY / 2);

    Debug.Log("Indeks początkowego pokoju: " + initialRoomIndex);

    StartRoomGenerationFromRoom(initialRoomIndex);
}

 
private bool TryGenerateFromExistingRooms()
{
    // Losujemy kolejność istniejących pokoi
    List<GameObject> shuffledRooms = new List<GameObject>(roomObjects);

    for (int i = 0; i < shuffledRooms.Count; i++)
    {
        int randomIndex = Random.Range(i, shuffledRooms.Count);

        GameObject temp = shuffledRooms[i];
        shuffledRooms[i] = shuffledRooms[randomIndex];
        shuffledRooms[randomIndex] = temp;
    }

    // Sprawdzamy dostępne miejsca wokół pokoi
    foreach (GameObject room in shuffledRooms)
    {
        Vector2Int roomIndex = room.GetComponent<Room>().RoomIndex;

        List<Vector2Int> directions = GetAvailableDirections(roomIndex);

        if (directions.Count > 0)
        {
            Vector2Int nextRoom = directions[Random.Range(0, directions.Count)];

            if (TryGenerateRoom(nextRoom, roomIndex))
            {
                return true;
            }
        }
    }

    return false;
}

private List<Vector2Int> GetAvailableDirections(Vector2Int roomIndex)
{
    List<Vector2Int> directions = new List<Vector2Int>();

    Vector2Int[] possibleDirections =
    {
        new Vector2Int(-1, 0),
        new Vector2Int(1, 0),
        new Vector2Int(0, -1),
        new Vector2Int(0, 1)
    };

    foreach (Vector2Int direction in possibleDirections)
    {
        Vector2Int nextRoom = roomIndex + direction;

        int x = nextRoom.x;
        int y = nextRoom.y;

        if (x >= 0 && x < gridSizeX &&
            y >= 0 && y < gridSizeY &&
            roomGrid[x, y] == 0)
        {
            directions.Add(nextRoom);
        }
    }

    return directions;
}



private void Update()
{
    if (generationComplete)
        return;

    // Sprawdzenie, czy osiągnięto maksimum
    if (roomCount >= maxRooms)
    {
        FinishGeneration();
        return;
    }

    // Jeśli kolejka jest pusta, kończymy generowanie
    if (roomQueue.Count == 0)
{
    if (roomCount < minRooms)
    {
        bool generated = TryGenerateFromExistingRooms();

        if (!generated)
        {
            FinishGeneration();
        }
    }
    else
    {
        FinishGeneration();
    }

    return;
}

    Vector2Int roomIndex = roomQueue.Dequeue();

    // Pobieramy dostępne kierunki
    List<Vector2Int> directions = GetAvailableDirections(roomIndex);

    // Losujemy kolejność kierunków
    for (int i = 0; i < directions.Count; i++)
    {
        int randomIndex = Random.Range(i, directions.Count);

        Vector2Int temp = directions[i];
        directions[i] = directions[randomIndex];
        directions[randomIndex] = temp;
    }

    // Generowanie pokoi
    foreach (Vector2Int direction in directions)
    {
        if (roomCount >= maxRooms)
            break;

        // Zawsze generujemy do osiągnięcia minimum
        if (roomCount < minRooms)
        {
            TryGenerateRoom(direction, roomIndex);
        }
        else
        {
            // Po osiągnięciu minimum losujemy kontynuację
            if (Random.value < 0.5f)
            {
                TryGenerateRoom(direction, roomIndex);
            }
        }
    }
}

private void FinishGeneration()
{
    Debug.Log($"Generation complete: {roomCount} rooms");

    if (roomCount < minRooms)
    {
        Debug.LogWarning("Nie udało się osiągnąć minimalnej liczby pokoi!");
    }

    generationComplete = true;
}



private void StartRoomGenerationFromRoom(Vector2Int roomIndex)
{
    Debug.Log("Generowanie pokoju!");

    roomQueue.Enqueue(roomIndex);

    int x = roomIndex.x;
    int y = roomIndex.y;

    roomGrid[x, y] = 1;
    roomCount++;

    var initialRoom = Instantiate(
        roomPrefab,
        GetPositionFromGridIndex(roomIndex),
        Quaternion.identity
    );

    initialRoom.name = $"Room-{roomCount}";

    initialRoom.GetComponent<Room>().RoomIndex = roomIndex;

    roomObjects.Add(initialRoom);

    Debug.Log("Pokój wygenerowany na pozycji: " + initialRoom.transform.position);
}



private bool TryGenerateRoom(Vector2Int roomIndex, Vector2Int previousRoomIndex)
{
    int x = roomIndex.x;
    int y = roomIndex.y;

    // Sprawdzenie granic siatki
    if (x < 0 || x >= gridSizeX || y < 0 || y >= gridSizeY)
    {
        return false;
    }

    // Sprawdzenie zajętego pola
    if (roomGrid[x, y] != 0)
    {
        return false;
    }

    // Zajęcie pola
    roomGrid[x, y] = 1;
    roomCount++;

    // Generowanie pokoju
    var newRoom = Instantiate(
        roomPrefab,
        GetPositionFromGridIndex(roomIndex),
        Quaternion.identity
    );

    newRoom.GetComponent<Room>().RoomIndex = roomIndex;
    newRoom.name = $"Room-{roomCount}";

    roomObjects.Add(newRoom);

    // Wyznaczenie pozycji korytarza
    Vector3 previousPosition = GetPositionFromGridIndex(previousRoomIndex);
    Vector3 newPosition = GetPositionFromGridIndex(roomIndex);

    Vector3 corridorPosition = (previousPosition + newPosition) / 2f;

    // Wybór odpowiedniego prefabrykatu
    GameObject corridorPrefab;

    if (roomIndex.x != previousRoomIndex.x)
    {
        corridorPrefab = horizontalCorridorPrefab;
    }
    else
    {
        corridorPrefab = verticalCorridorPrefab;
    }

    // Generowanie korytarza
    var corridor = Instantiate(
        corridorPrefab,
        corridorPosition,
        Quaternion.identity
    );

    corridor.name = $"Corridor-{roomCount - 1}";

    return true;
}



    
    private Vector3 GetPositionFromGridIndex(Vector2Int gridIndex)
    {
        int GridX = gridIndex.x;
        int GridY = gridIndex.y;

        return new Vector3(
            roomWidth * (GridX - gridSizeX / 2),
            roomHeight * (GridY - gridSizeY / 2),
            0
        );
    }

   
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
                new Vector3(position.x, position.y, 0),
                new Vector3(roomWidth, roomHeight, 0)
            );
        }
    }
}

}
