using System.Collections;
using Unity.Cinemachine;
using Unity.Netcode;
using UnityEngine;
 
/// <summary>
/// Put on the player prefab. The server calls OnDamaged(amount) when the player takes damage:
///  - every client sees the player flicker,
///  - only the owning client gets the screen shake (applied to the CinemachineCamera child
///    through Cinemachine's built-in CinemachineCameraOffset extension, no extra scripts needed).
/// </summary>
public class PlayerDamageFeedback : NetworkBehaviour
{
    [Header("Flicker")]
    [Tooltip("Leave empty to use all SpriteRenderers in children.")]
    [SerializeField] private SpriteRenderer[] renderers;
    [SerializeField] private float flickerDuration = 0.6f;
    [SerializeField] private float flickerInterval = 0.08f;
    [SerializeField] private Color hurtTint = new Color(1f, 0.35f, 0.35f, 0.4f);
 
    [Header("Screen shake (owner only)")]
    [SerializeField] private float shakeDuration = 0.25f;
    [SerializeField] private float minShake = 0.15f;
    [SerializeField] private float maxShake = 0.5f;
    [Tooltip("Damage at which the shake reaches maxShake.")]
    [SerializeField] private float damageForMaxShake = 50f;
 
    private Color[] baseColors;
    private Coroutine flickerRoutine;
 
    private CinemachineCameraOffset camOffset;
    private Vector3 camBaseOffset;
    private Coroutine shakeRoutine;
 
    private void Awake()
    {
        if (renderers == null || renderers.Length == 0)
            renderers = GetComponentsInChildren<SpriteRenderer>();
    }
 
    /// <summary>Call on the SERVER after damage was applied.</summary>
    public void OnDamaged(float amount)
    {
        if (!IsServer || !IsSpawned || amount <= 0f) return;
 
        PlayFlickerClientRpc();
 
        float t = Mathf.Clamp01(amount / Mathf.Max(0.01f, damageForMaxShake));
        float magnitude = Mathf.Lerp(minShake, maxShake, t);
 
        var target = new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } }
        };
        ShakeClientRpc(magnitude, target);
    }
 
    // ---------- FLICKER ----------
    [ClientRpc]
    private void PlayFlickerClientRpc()
    {
        if (flickerRoutine != null)
        {
            StopCoroutine(flickerRoutine);
            RestoreColors();
        }
        flickerRoutine = StartCoroutine(Flicker());
    }
 
    private IEnumerator Flicker()
    {
        baseColors = new Color[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
            if (renderers[i] != null) baseColors[i] = renderers[i].color;
 
        bool hurt = true;
        float end = Time.time + flickerDuration;
        while (Time.time < end)
        {
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null)
                    renderers[i].color = hurt ? hurtTint : baseColors[i];
 
            hurt = !hurt;
            yield return new WaitForSeconds(flickerInterval);
        }
 
        RestoreColors();
        flickerRoutine = null;
    }
 
    private void RestoreColors()
    {
        if (baseColors == null) return;
        for (int i = 0; i < renderers.Length && i < baseColors.Length; i++)
            if (renderers[i] != null) renderers[i].color = baseColors[i];
    }
 
    // ---------- SCREEN SHAKE ----------
    [ClientRpc]
    private void ShakeClientRpc(float magnitude, ClientRpcParams rpcParams = default)
    {
        if (!GetCameraOffset()) return;
 
        if (shakeRoutine != null) StopCoroutine(shakeRoutine);
        shakeRoutine = StartCoroutine(Shake(magnitude));
    }
 
    /// <summary>
    /// Finds the CinemachineCamera and gives it a CinemachineCameraOffset. Looks among this player's
    /// children first, then in the scene (each client has just one camera). Done lazily at hit time,
    /// because the camera may be created after the player spawns.
    /// </summary>
    private bool GetCameraOffset()
    {
        if (camOffset != null) return true;
 
        var vcam = GetComponentInChildren<CinemachineCamera>(true);
        if (vcam == null) vcam = FindFirstObjectByType<CinemachineCamera>();
        if (vcam == null) return false;
 
        if (!vcam.TryGetComponent(out camOffset))
            camOffset = vcam.gameObject.AddComponent<CinemachineCameraOffset>();
 
        camBaseOffset = camOffset.Offset;
        return true;
    }
 
    private IEnumerator Shake(float magnitude)
    {
        float t = 0f;
        while (t < shakeDuration)
        {
            t += Time.deltaTime;
            float strength = magnitude * (1f - Mathf.Clamp01(t / shakeDuration)); // fades out
            Vector2 rnd = Random.insideUnitCircle * strength;
            camOffset.Offset = camBaseOffset + new Vector3(rnd.x, rnd.y, 0f);
            yield return null;
        }
 
        camOffset.Offset = camBaseOffset;
        shakeRoutine = null;
    }
 
    public override void OnNetworkDespawn()
    {
        if (flickerRoutine != null) StopCoroutine(flickerRoutine);
        RestoreColors();
 
        if (shakeRoutine != null) StopCoroutine(shakeRoutine);
        if (camOffset != null) camOffset.Offset = camBaseOffset;
    }
}
 