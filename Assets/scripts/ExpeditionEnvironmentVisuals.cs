using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

// Local-only. Put in DungeonMap. Night vignette is a visual aid, not a fog-of-war
// or authoritative visibility check. Weather prefab follows the camera XY.
[DisallowMultipleComponent]
public sealed class ExpeditionEnvironmentVisuals : MonoBehaviour
{
    private GameObject weatherObject;
    private GameObject overlay;
    private Texture2D texture;
    private Camera worldCamera;
    private float weatherZ;
    private float nextCameraLookup;
    private IEnumerator Start()
    {
        if (gameObject.scene.name != ExpeditionScenes.Dungeon) yield break;
        ExpeditionSessionState state = default;
        float deadline = Time.realtimeSinceStartup + 90;
        while (Time.realtimeSinceStartup < deadline)
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening && !nm.IsClient) yield break;
            if (nm != null && nm.IsClient && ExpeditionGameplayCatalog.TryGetCurrent(out state)) break;
            yield return null;
        }
        if (!state.IsValid) yield break;
        var settings = ExpeditionGameplayCatalog.Resolve(state.profileId, state.tier);
        if (state.timeOfDay == ExpeditionTimeOfDay.Night)
            BuildOverlay(settings?.nightDarkness ?? 0.55f);
        var weather = ExpeditionGameplayCatalog.GetWeather(state);
        if (weather != null && weather.localWeatherPrefab != null)
        {
            var prefab = weather.localWeatherPrefab;
            if (prefab.GetComponentInChildren<NetworkObject>(true) != null ||
                prefab.GetComponentInChildren<Camera>(true) != null ||
                prefab.GetComponentInChildren<AudioListener>(true) != null)
            { Debug.LogError("[Weather] Local prefab must not contain network objects/cameras/listeners.", this); yield break; }
            weatherObject = Instantiate(prefab, transform);
            weatherZ = prefab.transform.position.z;
            weatherObject.SetActive(false);
        }
    }

    private void BuildOverlay(float darkness)
    {
        if (float.IsNaN(darkness) || float.IsInfinity(darkness)) darkness = 0.55f;
        overlay = new GameObject("Local Night Vignette", typeof(RectTransform), typeof(Canvas));
        overlay.transform.SetParent(transform, false);
        var canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -20;
        var go = new GameObject("Darkness", typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(overlay.transform, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        const int size = 128;
        texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float radius = new Vector2((x / (float)(size - 1) - 0.5f) * 2,
                (y / (float)(size - 1) - 0.5f) * 2).magnitude;
            float alpha = Mathf.SmoothStep(0, Mathf.Clamp(darkness, 0, 0.95f),
                Mathf.InverseLerp(0.25f, 0.9f, radius));
            pixels[y * size + x] = new Color32(0, 0, 6, (byte)Mathf.RoundToInt(alpha * 255));
        }
        texture.SetPixels32(pixels); texture.Apply(false);
        var image = go.GetComponent<RawImage>();
        image.texture = texture; image.raycastTarget = false;
    }

    private void LateUpdate()
    {
        if (weatherObject == null) return;
        if (Time.unscaledTime >= nextCameraLookup)
        {
            worldCamera = Camera.main;
            nextCameraLookup = Time.unscaledTime + 0.25f;
        }
        if (worldCamera == null) return;
        var p = worldCamera.transform.position;
        weatherObject.transform.position = new Vector3(p.x, p.y, weatherZ);
        if (!weatherObject.activeSelf) weatherObject.SetActive(true);
    }

    private void OnDestroy()
    {
        if (overlay != null) Destroy(overlay);
        if (texture != null) Destroy(texture);
    }
}
