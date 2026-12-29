using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Add ONE instance to DungeonMap and ONE to EncounterMap.
// All presentation is local: no RPCs, no extra NetworkObjects, no HUB save changes.
[DefaultExecutionOrder(10000)]
[DisallowMultipleComponent]
public class ExpeditionPresentationController : MonoBehaviour
{
    [SerializeField] private ExpeditionPresentationCatalog catalog;
    [Tooltip("Rebuild the decorative background after unusually large instant camera movement (e.g. teleport).")]
    [Min(1f)] [SerializeField] private float recenterDistance = 70f;

    private static ExpeditionPresentationController active;
    private ExpeditionPresentationProfile chosen;
    private GameObject background;
    private Camera worldCamera;
    private Color oldCameraColor;
    private bool cameraColorChanged;
    private Vector2 lastCameraPosition;
    private bool ready;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => active = null;

    private IEnumerator Start()
    {
        if (gameObject.scene.name != "DungeonMap" && gameObject.scene.name != "EncounterMap")
        {
            Debug.LogWarning("[Presentation] Controller belongs in DungeonMap or EncounterMap.", this);
            yield break;
        }
        if (active != null && active != this && active.gameObject.scene == gameObject.scene)
        {
            Debug.LogError("[Presentation] Only one controller per scene is needed.", this);
            yield break;
        }
        active = this;

        if (catalog == null)
        {
            Debug.LogError("[Presentation] Assign the shared ExpeditionPresentationCatalog.", this);
            yield break;
        }

        // Wait until NGO is running and the exact host-selected map/encounter
        // has been received and generated on this local peer.
        float deadline = Time.realtimeSinceStartup + 90f;
        string profileId = null;
        DungeonTier tier = DungeonTier.T1;
        ExpeditionMode mode = ExpeditionMode.Normal;
        EncounterProfile encounter = null;
        while (true)
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening && !nm.IsClient)
                yield break; // Dedicated server needs no visuals/audio.

            if (nm != null && nm.IsListening && nm.IsClient && nm.IsConnectedClient &&
                TryGetContext(out profileId, out tier, out mode, out encounter))
                break;

            if (Time.realtimeSinceStartup >= deadline)
            {
                Debug.LogWarning("[Presentation] No generated expedition context. Start through the HUB.", this);
                yield break;
            }
            yield return null;
        }

        chosen = catalog.Resolve(profileId, tier, mode, encounter);
        if (ExpeditionGameplayCatalog.TryGetCurrent(out var state))
        {
            var settings = ExpeditionGameplayCatalog.Resolve(state.profileId, state.tier);
            if (state.timeOfDay == ExpeditionTimeOfDay.Night && settings != null)
            {
                var night = encounter != null ? settings.nightEncounterPresentation : settings.nightDungeonPresentation;
                if (night != null) chosen = night;
            }
            if (encounter == null)
            {
                var weather = ExpeditionGameplayCatalog.GetWeather(state);
                if (weather != null && weather.presentationOverride != null)
                    chosen = weather.presentationOverride;
            }
        }
        ExpeditionPresentationAudio.Apply(chosen);
        if (chosen == null)
        {
            Debug.LogWarning("[Presentation] No matching profile or default for " + profileId +
                " " + tier + " " + mode + ".", this);
            yield break;
        }

        // Let local spawn and Cinemachine's first frame finish before
        // anchoring the background. The visual setup does not block travel.
        yield return null;
        yield return null;
        if (active != this) yield break;
        ready = true;
        Camera camera = Camera.main;
        if (camera != null && camera.isActiveAndEnabled)
            BindCamera(camera);
        else
            Debug.LogWarning("[Presentation] Waiting for an active camera tagged MainCamera.", this);

        Debug.Log("[Presentation] " + profileId + " " + tier + " " + mode +
            (encounter != null ? " / " + encounter.encounterId : "") +
            " -> " + chosen.name, this);
    }

    private bool TryGetContext(out string profileId, out DungeonTier tier,
        out ExpeditionMode mode, out EncounterProfile encounter)
    {
        profileId = "";
        tier = DungeonTier.T1;
        mode = ExpeditionMode.Normal;
        encounter = null;
        ExpeditionSessionState state;
        if (gameObject.scene.name == "DungeonMap")
        {
            var rooms = RoomManager.Instance;
            if (rooms == null || rooms.gameObject.scene != gameObject.scene ||
                !rooms.GenerationComplete) return false;
            state = rooms.CurrentExpedition;
            if (rooms.ActiveDungeonProfile != null)
                profileId = rooms.ActiveDungeonProfile.profileId;
        }
        else
        {
            var generator = EncounterMapGenerator.Instance;
            if (generator == null || generator.gameObject.scene != gameObject.scene ||
                !generator.GenerationComplete) return false;
            state = generator.CurrentExpedition;
            encounter = generator.CurrentEncounter;
        }
        if (state.IsValid)
        {
            profileId = state.profileId;
            tier = state.tier;
            mode = state.mode;
        }
        return true;
    }

    private void LateUpdate()
    {
        if (active != this || !ready || chosen == null) return;
        // A camera may be created after the generation callback, or switched
        // later by existing camera systems. The old parallax components bind
        // Camera.main in Start, so recreate only when the real camera changes.
        Camera camera = Camera.main;
        if (camera == null || !camera.isActiveAndEnabled) return;
        if (camera != worldCamera)
        {
            BindCamera(camera);
            return;
        }

        Vector2 position = camera.transform.position;
        // Existing infinite layer recycles tiles once per frame. A huge
        // teleport may move it outside the visible range for several frames.
        float threshold = Mathf.Max(recenterDistance,
            camera.orthographic ? camera.orthographicSize * 6f : 30f);
        if (background != null && Vector2.Distance(position, lastCameraPosition) > threshold)
            RebuildBackground();
        lastCameraPosition = position;
    }

    private void BindCamera(Camera camera)
    {
        RestoreCameraColor();
        worldCamera = camera;
        oldCameraColor = camera.backgroundColor;
        if (chosen.overrideCameraBackgroundColor)
        {
            camera.backgroundColor = chosen.cameraBackgroundColor;
            cameraColorChanged = true;
        }
        lastCameraPosition = camera.transform.position;
        RebuildBackground();
    }

    private void RebuildBackground()
    {
        RemoveBackground();
        if (chosen == null || chosen.backgroundPrefab == null || worldCamera == null) return;

        GameObject prefab = chosen.backgroundPrefab;
        if (prefab.GetComponentInChildren<NetworkObject>(true) != null ||
            prefab.GetComponentInChildren<Camera>(true) != null ||
            prefab.GetComponentInChildren<AudioListener>(true) != null ||
            prefab.GetComponentInChildren<AudioSource>(true) != null)
        {
            Debug.LogError("[Presentation] Background prefab must be local visual geometry only.", prefab);
            return;
        }

        Vector3 position = worldCamera.transform.position;
        // Keep authored local layer offsets and prefab root Z; never attach
        // the backdrop to the player's NetworkTransform or the camera itself.
        position.z = prefab.transform.position.z;
        position += chosen.backgroundOffset;
        background = Instantiate(prefab, position, prefab.transform.rotation);
        background.name = "Background_" + prefab.name;
        SceneManager.MoveGameObjectToScene(background, gameObject.scene);
        if (!background.activeSelf) background.SetActive(true);
    }

    private void RemoveBackground()
    {
        if (background == null) return;
        background.SetActive(false);
        Destroy(background);
        background = null;
    }

    private void RestoreCameraColor()
    {
        if (cameraColorChanged && worldCamera != null)
            worldCamera.backgroundColor = oldCameraColor;
        cameraColorChanged = false;
    }

    private void OnDestroy()
    {
        RemoveBackground();
        RestoreCameraColor();
        if (active == this) active = null;
        // Audio stays alive for the next expedition scene; the audio director
        // itself fades out when the active scene becomes HUB/Menu.
    }
}
