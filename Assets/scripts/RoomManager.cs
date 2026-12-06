using UnityEngine;

public class RoomManager : MonoBehaviour
{
    [SerializeField] GameObject roomPrefab;

    int roomWidth = 20;
    int roomHeight = 12;


    int gridSizeX = 10;
    int gridSizeY = 10;

    private List<GameObject> roomObjects = new List<GameObject>(;);

    private int[,] roomGrid;
    
    private int roomCount;

    private void Start()
    {
        roomGrid = new int[gridSizeX, gridSizeY];
    }

    private Vector2Int GetPositionFromGridIndex(Vector2Int gridIndex)
    {
        int GridX = gridIndex.x;
        int GridY = gridIndex.y;
        return new Vector2Int(roomWidth * (GridX - gridSizeX / 2), roomHeight * (GridY - gridSizeY / 2));
    }

    private void OnDrawGizmos()
}
