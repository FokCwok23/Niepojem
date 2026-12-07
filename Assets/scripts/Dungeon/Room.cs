
using UnityEngine;

public class Room : MonoBehaviour
{
    public Vector2Int RoomIndex;

    [Header("Horizontal Walls")]
    [SerializeField] GameObject topMiddle;
    [SerializeField] GameObject bottomMiddle;

    [Header("Vertical Walls")]
    [SerializeField] GameObject leftMiddle;
    [SerializeField] GameObject rightMiddle;

    public void OpenWall(Vector2Int direction)
    {
        GameObject wallPart = null;

        if (direction == Vector2Int.up)
            wallPart = topMiddle;
        else if (direction == Vector2Int.down)
            wallPart = bottomMiddle;
        else if (direction == Vector2Int.left)
            wallPart = leftMiddle;
        else if (direction == Vector2Int.right)
            wallPart = rightMiddle;

        if (wallPart != null)
        {
            wallPart.SetActive(false);
            Debug.Log("Otwarto ścianę: " + direction);
        }
        else
        {
            Debug.LogError("Nie przypisano fragmentu ściany: " + direction);
        }
    }
}
