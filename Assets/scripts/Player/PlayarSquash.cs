using UnityEngine;

public class PlayerSquash : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Child z grafiką. Nie skaluj głównego obiektu z colliderem i Rigidbody!")]
    [SerializeField] private Transform visual;
    [SerializeField] private PlayerMovement movement;

    [Header("Jump (rozciągnięcie)")]
    [SerializeField] private Vector2 jumpStretch = new Vector2(-0.2f, 0.3f);   // x = węziej, y = wyżej

    [Header("Landing (spłaszczenie)")]
    [SerializeField] private Vector2 landSquash = new Vector2(0.3f, -0.3f);    // x = szerzej, y = niżej
    [SerializeField] private float minLandSpeed = 6f;      // poniżej tej prędkości brak efektu
    [SerializeField] private float maxLandSpeed = 20f;     // przy tej prędkości pełna siła

    [Header("Spring")]
    [SerializeField] private float stiffness = 300f;
    [SerializeField] private float damping = 20f;          // mniej = więcej "bujania"

    [Header("Pivot")]
    [Tooltip("Lokalne Y stóp względem pivota grafiki (np. -0.5). Utrzymuje stopy na ziemi przy skalowaniu. 0 = skala od środka.")]
    [SerializeField] private float feetLocalY = -0.5f;

    private Vector3 baseScale;
    private Vector3 appliedPosOffset;
    private bool initialized;
    private Vector2 offset;
    private Vector2 velocity;

    private void Awake()
    {
        if (movement == null)
            movement = GetComponentInParent<PlayerMovement>();

        // Jeśli pole puste, spróbuj znaleźć child z SpriteRenderer (pomijając root)
        if (visual == null)
        {
            foreach (var sr in GetComponentsInChildren<SpriteRenderer>())
            {
                if (sr.transform != transform)
                {
                    visual = sr.transform;
                    break;
                }
            }
        }

        // Nie wolno skalować/przesuwać obiektu z fizyką
        if (visual == null || visual.GetComponent<Rigidbody2D>() != null)
        {
            Debug.LogError(
                "PlayerSquash: grafika jest na obiekcie z Rigidbody2D. " +
                "Użyj menu komponentu: 'Create Visual Child From SpriteRenderer'.", this);
            enabled = false;
            return;
        }

        baseScale = new Vector3(
            Mathf.Abs(visual.localScale.x),
            visual.localScale.y,
            visual.localScale.z);

        initialized = true;
    }

    private void OnEnable()
    {
        if (movement == null)
            return;

        movement.OnJumped += HandleJump;
        movement.OnLanded += HandleLand;
    }

    private void OnDisable()
    {
        if (movement != null)
        {
            movement.OnJumped -= HandleJump;
            movement.OnLanded -= HandleLand;
        }

        if (!initialized)
            return;

        offset = Vector2.zero;
        velocity = Vector2.zero;
        Apply();
    }

    private void HandleJump()
    {
        offset = jumpStretch;
        velocity = Vector2.zero;
    }

    private void HandleLand(float impactSpeed)
    {
        float t = Mathf.InverseLerp(minLandSpeed, maxLandSpeed, impactSpeed);

        if (t <= 0f)
            return;

        offset = landSquash * Mathf.Lerp(0.4f, 1f, t);
        velocity = Vector2.zero;
    }

    private void Update()
    {
        // Sprężyna wracająca do (0,0)
        float dt = Time.deltaTime;

        Vector2 accel = -stiffness * offset - damping * velocity;
        velocity += accel * dt;
        offset += velocity * dt;

        Apply();
    }

    private void Apply()
    {
        float sx = 1f + offset.x;
        float sy = 1f + offset.y;

        // Zachowaj znak X, jeśli postać jest odwracana przez scale
        float signX = visual.localScale.x < 0f ? -1f : 1f;

        visual.localScale = new Vector3(
            baseScale.x * sx * signX,
            baseScale.y * sy,
            baseScale.z);

        // Stopy zostają w miejscu. Zmieniamy tylko o różnicę, nie nadpisujemy pozycji.
        Vector3 newOffset = new Vector3(0f, feetLocalY * (1f - sy), 0f);
        visual.localPosition += newOffset - appliedPosOffset;
        appliedPosOffset = newOffset;
    }

#if UNITY_EDITOR
    [ContextMenu("Create Visual Child From SpriteRenderer")]
    private void CreateVisualChild()
    {
        var sr = GetComponent<SpriteRenderer>();

        if (sr == null)
        {
            Debug.LogError("PlayerSquash: na tym obiekcie nie ma SpriteRenderer do przeniesienia.", this);
            return;
        }

        var go = new GameObject("Visual");
        UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Create Visual child");
        go.transform.SetParent(transform, false);
        go.layer = gameObject.layer;

        // Kopiuje SpriteRenderer razem z ustawieniami (sprite, kolor, sorting)
        UnityEditorInternal.ComponentUtility.CopyComponent(sr);
        UnityEditorInternal.ComponentUtility.PasteComponentAsNew(go);

        UnityEditor.Undo.DestroyObjectImmediate(sr);

        UnityEditor.Undo.RecordObject(this, "Assign Visual");
        visual = go.transform;
        UnityEditor.EditorUtility.SetDirty(this);

        Debug.Log("PlayerSquash: utworzono child 'Visual' i przeniesiono na niego SpriteRenderer.", go);
    }
#endif
}