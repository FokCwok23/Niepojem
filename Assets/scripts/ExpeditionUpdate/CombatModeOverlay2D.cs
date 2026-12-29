using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class CombatModeOverlay2D : MonoBehaviour
{
    [Header("Cinematic letterbox")]
    [SerializeField, Range(0f,.16f)] private float barHeight = .065f;
    [SerializeField, Min(.01f)] private float transitionSeconds = .18f;
    [SerializeField] private Color barColor = Color.black;
    [SerializeField] private int sortingOrder = 90;
    [Header("Original crosshair")]
    [SerializeField] private Color reticleColor = new Color(.93f,.96f,1f,.95f);
    [SerializeField, Min(1f)] private float armLength = 8f;
    [SerializeField, Min(0f)] private float centerGap = 5f;
    [SerializeField, Min(1f)] private float thickness = 2f;
    [SerializeField] private bool showCenterDot = true;
    [SerializeField] private bool hideSystemCursor = true;

    private PlayerCombat2D combat;
    private GameObject canvasObject;
    private RectTransform root, topBar, bottomBar, reticle;
    private float fraction;
    private float fractionVelocity;
    private bool ownsCursor;
    private bool previousCursorVisible;

    private void Awake() => combat = GetComponent<PlayerCombat2D>();

    private void Update()
    {
        if (combat == null || !combat.IsSpawned || !combat.IsOwner || !combat.IsClient)
        { ResetPresentation(); return; }

        bool mode = combat.IsCombatModeActive && combat.LocalPresentationAllowed && Application.isFocused;
        if (!mode && canvasObject == null) { RestoreCursor(); return; }
        if (canvasObject == null) Build();
        if (!canvasObject.activeSelf) canvasObject.SetActive(true);

        fraction = Mathf.SmoothDamp(fraction, mode ? Mathf.Clamp(barHeight, 0f, .16f) : 0f,
            ref fractionVelocity, Mathf.Max(.01f, transitionSeconds), Mathf.Infinity, Time.unscaledDeltaTime);
        ApplyBars(fraction);

        // Aiming cursor is local; modal menus and pointer-over-UI use the normal cursor.
        bool validMouse = mode && Mouse.current != null && !combat.IsLocalInputBlocked();
        Vector2 mouse = validMouse ? Mouse.current.position.ReadValue() : Vector2.zero;
        if (validMouse)
            validMouse = mouse.x >= 0f && mouse.x < Screen.width && mouse.y >= 0f && mouse.y < Screen.height;
        if (validMouse && RectTransformUtility.ScreenPointToLocalPointInRectangle(root, mouse, null, out Vector2 position))
        {
            reticle.anchoredPosition = position;
            reticle.gameObject.SetActive(true);
            if (hideSystemCursor) HideCursor();
            else RestoreCursor();
        }
        else
        {
            reticle.gameObject.SetActive(false);
            RestoreCursor();
        }
        if (!mode && fraction < .0005f)
        {
            fraction = fractionVelocity = 0f;
            canvasObject.SetActive(false);
        }
    }

    private void Build()
    {
        // Local-only UI, no NetworkObject and no GraphicRaycaster, so no interference with input.
        canvasObject = new GameObject("Local Combat Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        root = canvasObject.GetComponent<RectTransform>();
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920,1080);
        scaler.matchWidthOrHeight = .5f;

        topBar = ImageRect(root, "Top Cinematic Bar", barColor);
        bottomBar = ImageRect(root, "Bottom Cinematic Bar", barColor);
        ApplyBars(0f);

        var crosshair = new GameObject("Crosshair", typeof(RectTransform));
        crosshair.transform.SetParent(root, false);
        reticle = crosshair.GetComponent<RectTransform>();
        reticle.anchorMin = reticle.anchorMax = new Vector2(.5f,.5f);
        reticle.pivot = new Vector2(.5f,.5f);
        reticle.sizeDelta = Vector2.zero;
        float length = Mathf.Max(1f, armLength);
        float thick = Mathf.Max(1f, thickness);
        float offset = Mathf.Max(0f,centerGap) + length * .5f;
        Arm("Left", new Vector2(-offset,0), new Vector2(length,thick));
        Arm("Right", new Vector2(offset,0), new Vector2(length,thick));
        Arm("Top", new Vector2(0,offset), new Vector2(thick,length));
        Arm("Bottom", new Vector2(0,-offset), new Vector2(thick,length));
        if (showCenterDot) Arm("Center", Vector2.zero, Vector2.one * thick);
        reticle.gameObject.SetActive(false);
    }

    private static RectTransform ImageRect(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent,false);
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return go.GetComponent<RectTransform>();
    }

    private void Arm(string name, Vector2 pos, Vector2 size)
    {
        var rect = ImageRect(reticle, name, reticleColor);
        rect.anchorMin = rect.anchorMax = new Vector2(.5f,.5f);
        rect.pivot = new Vector2(.5f,.5f);
        rect.anchoredPosition = pos; rect.sizeDelta = size;
    }

    private void ApplyBars(float height)
    {
        if (topBar == null || bottomBar == null) return;
        topBar.anchorMin = new Vector2(0f,1f-height); topBar.anchorMax = Vector2.one;
        topBar.offsetMin = topBar.offsetMax = Vector2.zero;
        bottomBar.anchorMin = Vector2.zero; bottomBar.anchorMax = new Vector2(1f,height);
        bottomBar.offsetMin = bottomBar.offsetMax = Vector2.zero;
    }

    private void HideCursor()
    {
        if (!ownsCursor) { previousCursorVisible = Cursor.visible; ownsCursor = true; }
        Cursor.visible = false;
        // Cursor.lockState is intentionally left untouched.
    }
    private void RestoreCursor()
    {
        if (!ownsCursor) return;
        Cursor.visible = previousCursorVisible;
        ownsCursor = false;
    }

    public void ResetPresentation()
    {
        RestoreCursor();
        fraction = fractionVelocity = 0f;
        if (canvasObject != null && canvasObject.activeSelf) canvasObject.SetActive(false);
    }
    private void OnApplicationFocus(bool focused) { if (!focused) ResetPresentation(); }
    private void OnDisable() => ResetPresentation();
    private void OnDestroy() { ResetPresentation(); if (canvasObject != null) Destroy(canvasObject); }
}
