using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

// Local-only, persistent audio. Never attach a NetworkObject.
// A shared music clip keeps playing through dungeon <-> encounter transitions.
public sealed class ExpeditionPresentationAudio : MonoBehaviour
{
    private static ExpeditionPresentationAudio instance;
    private FadePair music;
    private FadePair ambience;
    private float exitFadeSeconds = 1.5f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    internal static void Apply(ExpeditionPresentationProfile profile)
    {
        if (instance == null)
        {
            var obj = new GameObject("ExpeditionPresentationAudio");
            DontDestroyOnLoad(obj);
            instance = obj.AddComponent<ExpeditionPresentationAudio>();
        }
        float fade = profile != null ? Mathf.Max(0f, profile.audioFadeSeconds) : instance.exitFadeSeconds;
        instance.exitFadeSeconds = fade;
        instance.music.Set(profile != null ? profile.music : null,
            profile != null ? profile.musicVolume : 0f,
            profile != null ? profile.musicMixerGroup : null, fade);
        instance.ambience.Set(profile != null ? profile.ambience : null,
            profile != null ? profile.ambienceVolume : 0f,
            profile != null ? profile.ambienceMixerGroup : null, fade);
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        music = new FadePair(transform, "Music");
        ambience = new FadePair(transform, "Ambience");
        SceneManager.activeSceneChanged += OnSceneChanged;
    }

    private void Update()
    {
        music?.Tick(Time.unscaledDeltaTime);
        ambience?.Tick(Time.unscaledDeltaTime);
        // Keep the same clip during scene transitions, but stop when leaving the
        // network session even if Menu has not yet finished loading.
        var nm = Unity.Netcode.NetworkManager.Singleton;
        if (nm == null || !nm.IsListening || nm.ShutdownInProgress)
            FadeOut();
    }

    private void OnSceneChanged(Scene previous, Scene next)
    {
        if (next.name != "DungeonMap" && next.name != "EncounterMap")
            FadeOut();
    }

    private void FadeOut()
    {
        music?.Set(null, 0f, null, exitFadeSeconds);
        ambience?.Set(null, 0f, null, exitFadeSeconds);
    }

    private void OnDestroy()
    {
        SceneManager.activeSceneChanged -= OnSceneChanged;
        if (instance == this) instance = null;
    }

    private sealed class FadePair
    {
        private readonly AudioSource[] sources = new AudioSource[2];
        private readonly float[] from = new float[2];
        private readonly float[] to = new float[2];
        private AudioClip selected;
        private AudioMixerGroup selectedMixer;
        private float selectedVolume;
        private float elapsed, duration;
        private bool fading;

        internal FadePair(Transform parent, string label)
        {
            for (int i = 0; i < 2; i++)
            {
                var obj = new GameObject(label + (i + 1));
                obj.transform.SetParent(parent, false);
                var source = obj.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = true;
                source.spatialBlend = 0f;
                source.volume = 0f;
                sources[i] = source;
            }
        }

        internal void Set(AudioClip clip, float volume, AudioMixerGroup mixer, float seconds)
        {
            volume = Mathf.Clamp01(volume);
            if (clip == null) volume = 0f;
            // Reapplying the same profile or repeatedly requesting silence
            // must not restart a track or reset an ongoing fade.
            if (selected == clip && selectedMixer == mixer && Mathf.Approximately(selectedVolume, volume))
                return;

            selected = clip;
            selectedMixer = mixer;
            selectedVolume = volume;
            int index = -1;
            if (clip != null)
            {
                // Reuse a still-playing clip when switching back during a fade.
                for (int i = 0; i < 2; i++)
                    if (sources[i].clip == clip && sources[i].isPlaying) { index = i; break; }
                if (index < 0)
                {
                    index = sources[0].volume <= sources[1].volume ? 0 : 1;
                    var source = sources[index];
                    source.Stop();
                    source.clip = clip;
                    source.outputAudioMixerGroup = mixer;
                    source.volume = 0f;
                    source.Play();
                }
                else sources[index].outputAudioMixerGroup = mixer;
            }

            for (int i = 0; i < 2; i++)
            {
                from[i] = sources[i].volume;
                to[i] = i == index ? volume : 0f;
            }
            duration = Mathf.Max(0f, seconds);
            elapsed = 0f;
            fading = true;
            if (duration == 0f) Tick(0f);
        }

        internal void Tick(float dt)
        {
            if (!fading) return;
            elapsed += Mathf.Max(0f, dt);
            float t = duration <= 0f ? 1f : Mathf.Clamp01(elapsed / duration);
            for (int i = 0; i < 2; i++)
                sources[i].volume = Mathf.Lerp(from[i], to[i], t);

            if (t < 1f) return;
            fading = false;
            for (int i = 0; i < 2; i++)
            {
                // Keep the active clip running even when intentionally muted.
                if (to[i] > 0f || (selected != null && sources[i].clip == selected)) continue;
                sources[i].Stop();
                sources[i].clip = null;
            }
        }
    }
}
