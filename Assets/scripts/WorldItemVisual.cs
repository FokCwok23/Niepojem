using UnityEngine;

public class WorldItemVisual : MonoBehaviour
{
    [SerializeField] private float floatHeight = 0.15f;
    [SerializeField] private float floatSpeed = 2f;

    private Vector3 startPosition;

    private void Awake()
    {
        startPosition = transform.localPosition;
    }

    private void Update()
    {
        float offset = Mathf.Sin(Time.time * floatSpeed)
                       * floatHeight;

        transform.localPosition =
            startPosition + Vector3.up * offset;
    }
}