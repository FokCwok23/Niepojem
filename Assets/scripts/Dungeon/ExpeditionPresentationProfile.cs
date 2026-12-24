using UnityEngine;
using UnityEngine.Audio;

[CreateAssetMenu(fileName = "ExpeditionPresentation", menuName = "Expedition/Presentation Profile")]
public class ExpeditionPresentationProfile : ScriptableObject
{
    [Header("Local visual background")]
    [Tooltip("Complete decorative background prefab, with existing parallax layers. Do not include NetworkObjects or cameras.")]
    public GameObject backgroundPrefab;
    [Tooltip("Offset from the local camera's XY position. Root Z is preserved from the prefab.")]
    public Vector3 backgroundOffset;
    public bool overrideCameraBackgroundColor;
    public Color cameraBackgroundColor = Color.black;

    [Header("Music")]
    public AudioClip music;
    [Range(0f, 1f)] public float musicVolume = 0.7f;
    public AudioMixerGroup musicMixerGroup;

    [Header("Environment ambience")]
    public AudioClip ambience;
    [Range(0f, 1f)] public float ambienceVolume = 0.35f;
    public AudioMixerGroup ambienceMixerGroup;

    [Header("Transition")]
    [Min(0f)] public float audioFadeSeconds = 1.5f;
}
