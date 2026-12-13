using UnityEngine;

public class WorldItemVisual : MonoBehaviour
{
    [SerializeField] private Transform visualTarget;
    [SerializeField] private float floatHeight = 0.15f;
    [SerializeField] private float floatSpeed = 2f;
    [SerializeField] private float returnSpeed = 10f;

    private Vector3 startPosition;

    public bool IsMagnetActive { get; set; }

    private void Awake()
    {
        if (visualTarget == null ||
            visualTarget == transform ||
            !visualTarget.IsChildOf(transform))
        {
            Debug.LogError(
                "[WorldItemVisual] Podepnij obiekt potomny ze sprite’em w polu Visual Target.",
                this
            );

            enabled = false;
            return;
        }

        startPosition = visualTarget.localPosition;
    }

    private void Update()
    {
        if (IsMagnetActive)
        {
            visualTarget.localPosition = Vector3.MoveTowards(
                visualTarget.localPosition,
                startPosition,
                returnSpeed * Time.deltaTime
            );

            return;
        }

        float offset = Mathf.Sin(Time.time * floatSpeed) * floatHeight;
        visualTarget.localPosition = startPosition + Vector3.up * offset;
    }
}