using UnityEngine;

public class InfiniteParallaxLayer : MonoBehaviour
{
    [Tooltip("Jeśli puste, użyje Camera.main")]
    public Transform cameraTransform;

    [Tooltip("0 = jedzie z kamerą (niebo), 1 = stoi w miejscu w świecie gry")]
    [Range(0f, 1.5f)]
    public float parallaxX = 0.3f;

    [Tooltip("0 = brak paralaksy w pionie (stabilna wysokość)")]
    [Range(0f, 1.5f)]
    public float parallaxY = 0f;

    [Tooltip("Margines przed przerzuceniem kafelka na drugą stronę")]
    public float recyclePadding = 1.0f;

    [Header("Konfiguracja pola widzenia (Camera Size)")]
    [Tooltip("Rozmiar kamery (orthographicSize lub FollowDistance), dla którego bazowe ustawienia są poprawne")]
    public float referenceCameraSize = 5f;

    [Tooltip("Docelowy rozmiar kamery (np. 7.75), dla którego skalujemy/dopasowujemy tło")]
    public float zoomedOutCameraSize = 7.75f;

    [Tooltip("Przesunięcie w pionie (Y) przy rozmiarze kamery = Reference Camera Size")]
    public float offsetAtReferenceSize = 0f;

    [Tooltip("Przesunięcie w pionie (Y) przy rozmiarze kamery = Zoomed Out Camera Size (np. 7.75)")]
    public float offsetAtZoomedOutSize = 0f;

    [Tooltip("Automatycznie skaluj kafelki w górę, gdy kamera się oddala (powyżej Reference Camera Size)")]
    public bool scaleWithCameraSize = true;

    [Tooltip("Dodatkowy zapas skali przy oddaleniu (np. 0.05 = +5% zapasu)")]
    public float extraZoomScalePadding = 0.05f;

    [Tooltip("Jeśli używasz Cinemachine lub innego kontrolera, można tu podpiąć kamerę bezpośrednio")]
    public Camera targetCamera;

    private Transform[] tiles;
    private Vector3[] baseTileScales;
    private float baseGroupY;
    private float tileWidth;
    private Vector3 lastCameraPos;
    private float lastAppliedSize = -1f;
    private bool initialized;

    [Header("Teleport / ponowna aktywacja")]
    [Tooltip("Duzy skok kamery powoduje natychmiastowe wyrownanie tla zamiast zwyklego przesuwania.")]
    [SerializeField, Min(10f)] private float teleportResetDistance = 150f;
    private bool resetPending = true;
    private float configuredYOffset;
    private Camera boundCamera;

    private void OnEnable()
    {
        // CityPortal uses SetActive when the local player changes location.
        // Start is called only once; OnEnable must request a fresh camera alignment.
        resetPending = true;
    }

    private bool BindCamera()
    {
        Camera main = Camera.main;
        if (targetCamera == null || !targetCamera.isActiveAndEnabled)
        {
            if (main == null || !main.isActiveAndEnabled) return false;
            targetCamera = main;
            cameraTransform = main.transform;
        }

        // Preserve explicitly assigned active camera/target, but don't follow
        // the disabled City camera after the additive-scene migration.
        var assignedCamera = cameraTransform != null ? cameraTransform.GetComponent<Camera>() : null;
        if (cameraTransform == null || !cameraTransform.gameObject.activeInHierarchy ||
            (assignedCamera != null && !assignedCamera.isActiveAndEnabled))
            cameraTransform = targetCamera.transform;

        if (boundCamera != targetCamera)
        {
            boundCamera = targetCamera;
            lastAppliedSize = -1f;
            resetPending = true;
        }

        return cameraTransform != null;
    }

    void Start()
    {
        baseGroupY = transform.position.y;
        SetupTiles();
        initialized = true;
        if (!BindCamera()) return;
        ApplyCameraViewConfig(force: true);
        AlignToCamera();
    }

    void SetupTiles()
    {
        int count = transform.childCount;
        if (count == 0)
        {
            Debug.LogWarning($"[InfiniteParallaxLayer] Obiekt '{name}' nie ma dzieci-kafelków!");
            return;
        }

        tiles = new Transform[count];
        baseTileScales = new Vector3[count];

        for (int i = 0; i < count; i++)
        {
            tiles[i] = transform.GetChild(i);
            baseTileScales[i] = tiles[i].localScale;
        }

        RecalculateTileLayout();
    }

    void RecalculateTileLayout()
    {
        if (tiles == null || tiles.Length == 0) return;

        SpriteRenderer sr = tiles[0].GetComponent<SpriteRenderer>();
        if (sr != null)
            tileWidth = sr.bounds.size.x;
        else
            tileWidth = 18f;

        // tileWidth is measured in world units. Local child spacing must
        // account for a scaled parent, otherwise tiles overlap or leave gaps.
        float scaleX = Mathf.Max(.0001f, Mathf.Abs(transform.lossyScale.x));
        float localWidth = tileWidth / scaleX;
        float startX = -((tiles.Length - 1) * localWidth) * 0.5f;
        for (int i = 0; i < tiles.Length; i++)
        {
            Vector3 localPos = tiles[i].localPosition;
            localPos.x = startX + i * localWidth;
            localPos.y = 0f;
            tiles[i].localPosition = localPos;
        }
    }

    float GetCurrentCameraSize()
    {
        if (targetCamera != null && targetCamera.orthographic)
            return targetCamera.orthographicSize;

        // Awaryjnie, jeśli kamera nie jest ortograficzna lub nie podpięta
        return referenceCameraSize;
    }

    void ApplyCameraViewConfig(bool force = false)
    {
        if (tiles == null || tiles.Length == 0) return;

        float currentSize = GetCurrentCameraSize();
        if (!force && Mathf.Approximately(currentSize, lastAppliedSize))
            return;

        lastAppliedSize = currentSize;

        float denom = Mathf.Max(0.0001f, zoomedOutCameraSize - referenceCameraSize);
        // 0 dla referenceCameraSize (np. 5), 1 dla zoomedOutCameraSize (np. 7.75)
        float t = Mathf.Clamp01((currentSize - referenceCameraSize) / denom);

        // 1. Skalowanie kafelków względem rozmiaru kamery
        float scaleMultiplier = 1f;
        if (scaleWithCameraSize && currentSize > referenceCameraSize && referenceCameraSize > 0.0001f)
        {
            float ratio = currentSize / referenceCameraSize;
            scaleMultiplier = ratio * (1f + extraZoomScalePadding * t);
        }

        for (int i = 0; i < tiles.Length; i++)
        {
            tiles[i].localScale = baseTileScales[i] * scaleMultiplier;
        }

        // Po zmianie skali przeliczamy szerokość kafelka i rozstawienie w X
        RecalculateTileLayout();

        // 2. Płynne dopasowanie wysokości (Y) między rozmiarem 5 a 7.75
        float targetOffsetY = Mathf.Lerp(offsetAtReferenceSize, offsetAtZoomedOutSize, t);
        Vector3 pos = transform.position;
        // A zoom change should adjust only its own offset, not erase vertical
        // parallax accumulated while walking.
        pos.y += targetOffsetY - configuredYOffset;
        configuredYOffset = targetOffsetY;
        transform.position = pos;
        // Recreated positions may have landed far from the camera.
        RecycleTiles();
    }

    private void AlignToCamera()
    {
        if (cameraTransform == null || tiles == null || tiles.Length == 0) return;
        // This is a true teleport/activation, not a regular movement frame.
        // Rebase X directly at the camera and restore the scene-authored Y.
        Vector3 position = transform.position;
        position.x = cameraTransform.position.x;
        position.y = baseGroupY + configuredYOffset;
        transform.position = position;
        RecalculateTileLayout();
        RecycleTiles();
        lastCameraPos = cameraTransform.position;
        resetPending = false;
    }

    void LateUpdate()
    {
        if (!initialized || tiles == null || tiles.Length == 0 || !BindCamera())
            return;

        ApplyCameraViewConfig(force: false);

        Vector3 cameraDelta = cameraTransform.position - lastCameraPos;
        float threshold = Mathf.Max(10f, teleportResetDistance);
        if (resetPending ||
            new Vector2(cameraDelta.x, cameraDelta.y).sqrMagnitude > threshold * threshold)
        {
            AlignToCamera();
            return;
        }

        transform.position += new Vector3(
            cameraDelta.x * (1f - parallaxX),
            cameraDelta.y * (1f - parallaxY),
            0f
        );

        RecycleTiles();
        lastCameraPos = cameraTransform.position;
    }

    void RecycleTiles()
    {
        if (tileWidth <= .001f || tiles == null || tiles.Length == 0 || cameraTransform == null) return;

        float camX = cameraTransform.position.x;
        float cycle = tiles.Length * tileWidth;
        float halfSpan = cycle * .5f;

        // Wrap directly by any number of cycles, never just one tile per frame.
        // This also handles camera damping over very large world-coordinate offsets.
        for (int i = 0; i < tiles.Length; i++)
        {
            Transform tile = tiles[i];
            if (tile == null) continue;
            Vector3 p = tile.position;
            float distance = p.x - camX;
            if (distance < -halfSpan - recyclePadding || distance > halfSpan + recyclePadding)
            {
                float wrapped = Mathf.Repeat(distance + halfSpan, cycle) - halfSpan;
                p.x = camX + wrapped;
                tile.position = p;
            }
        }
    }
}
