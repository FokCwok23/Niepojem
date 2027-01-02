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

    void Start()
    {
        if (targetCamera == null)
            targetCamera = Camera.main;

        if (cameraTransform == null && targetCamera != null)
            cameraTransform = targetCamera.transform;

        baseGroupY = transform.position.y;

        SetupTiles();
        ApplyCameraViewConfig(force: true);

        if (cameraTransform != null)
            lastCameraPos = cameraTransform.position;

        initialized = true;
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

        float startX = -((tiles.Length - 1) * tileWidth) * 0.5f;
        for (int i = 0; i < tiles.Length; i++)
        {
            Vector3 localPos = tiles[i].localPosition;
            localPos.x = startX + i * tileWidth;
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
        pos.y = baseGroupY + targetOffsetY;
        transform.position = pos;
    }

    void LateUpdate()
    {
        if (!initialized || cameraTransform == null || tiles == null || tiles.Length == 0)
            return;

        ApplyCameraViewConfig(force: false);

        Vector3 delta = cameraTransform.position - lastCameraPos;
        if (delta.sqrMagnitude > 40000f)
        {
            transform.position = new Vector3(cameraTransform.position.x, transform.position.y, transform.position.z);
            RecalculateTileLayout();
            lastCameraPos = cameraTransform.position;
            return;
        }

        transform.position += new Vector3(
            delta.x * (1f - parallaxX),
            delta.y * (1f - parallaxY),
            0f
        );

        RecycleTiles();

        lastCameraPos = cameraTransform.position;
    }

    void RecycleTiles()
    {
        if (tileWidth <= 0.001f) return;

        float camX = cameraTransform.position.x;
        float halfSpan = (tiles.Length * tileWidth) * 0.5f;

        for (int i = 0; i < tiles.Length; i++)
        {
            Transform t = tiles[i];
            float distFromCam = t.position.x - camX;

            if (distFromCam < -halfSpan - recyclePadding)
            {
                t.position += new Vector3(tileWidth * tiles.Length, 0f, 0f);
            }
            else if (distFromCam > halfSpan + recyclePadding)
            {
                t.position -= new Vector3(tileWidth * tiles.Length, 0f, 0f);
            }
        }
    }
}