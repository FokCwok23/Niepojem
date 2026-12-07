using UnityEngine;

public class ObjectGenerator : MonoBehaviour
{
    [SerializeField] private GameObject[] objects;
    private GameObject newObject;

    void Start()
    {
        int n = Random.Range(0, objects.Length);
        newObject = Instantiate(objects[n], transform.position, transform.rotation, transform);
        newObject.name = objects[n].name;
    }
}
