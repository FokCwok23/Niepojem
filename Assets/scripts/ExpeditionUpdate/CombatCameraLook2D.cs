using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;
using UnityEngine;
using UnityEngine.InputSystem;

// Local player component. Never replaces PlayerCamera, never sets Follow, never moves
// the real Camera directly. Changes only the active rig's offset + XY damping.
[DisallowMultipleComponent]
[DefaultExecutionOrder(-50)]
public sealed class CombatCameraLook2D : MonoBehaviour
{
    [Header("Bounded camera look towards cursor (world units)")]
    [SerializeField, Min(0f)] private float explorationMaxOffset = .75f;
    [SerializeField, Min(0f)] private float combatMaxOffset = 1.5f;
    [SerializeField, Range(0f,1f)] private float verticalFactor = .6f;
    [SerializeField, Range(0f,.5f)] private float screenDeadZone = .08f;
    [SerializeField, Min(.01f)] private float mouseSmoothTime = .2f;
    [Tooltip("Maximum look offset as a fraction of orthographic half-height.")]
    [SerializeField, Range(.02f,.5f)] private float maxViewportOffset = .22f;
    [Header("Player follow smoothing")]
    [SerializeField] private bool overrideFollowDamping = true;
    [SerializeField, Min(0f)] private float followDamping = .22f;

    private PlayerCombat2D combat;
    private Camera mainCamera;
    private CinemachineBrain brain;
    private CinemachineCamera rig;
    private CinemachinePositionComposer composer;
    private CinemachineFollow follow;
    private Transform boundTarget;
    private Vector3 baseOffset, baseDamping;
    private Quaternion assignedTargetRotation;
    private Vector2 currentOffset, velocity;
    private float nextCameraLookup;
    private bool warnedUnsupported;

    private void Awake() => combat = GetComponent<PlayerCombat2D>();

    private void Update()
    {
        if (combat == null || !combat.IsSpawned || !combat.IsOwner || !combat.IsClient)
        { RestoreCamera(); return; }

        if (mainCamera == null || Time.unscaledTime >= nextCameraLookup)
        {
            mainCamera = Camera.main;
            brain = mainCamera != null ? mainCamera.GetComponent<CinemachineBrain>() : null;
            nextCameraLookup = Time.unscaledTime + .25f;
        }
        var active = brain != null ? brain.ActiveVirtualCamera as CinemachineCamera : null;
        Transform target = active != null ? active.Follow : null;
        // Do not touch spectator or another player's virtual camera.
        if (active == null || target == null || (target != transform && !target.IsChildOf(transform)))
        { RestoreCamera(); return; }

        if (rig != active || boundTarget != target)
        {
            RestoreCamera();
            rig = active; boundTarget = target;
            assignedTargetRotation = target.rotation;
            composer = rig.GetComponent<CinemachinePositionComposer>();
            follow = composer == null ? rig.GetComponent<CinemachineFollow>() : null;
            if (composer != null)
            { baseOffset = composer.TargetOffset; baseDamping = composer.Damping; }
            else if (follow != null)
            { baseOffset = follow.FollowOffset; baseDamping = follow.TrackerSettings.PositionDamping; }
            else if (!warnedUnsupported)
            {
                warnedUnsupported = true;
                Debug.LogWarning("[CombatCamera] Active camera has no Position Composer or Cinemachine Follow. Original camera unchanged.",this);
            }
        }

        if (composer == null && follow == null) return;
        Vector2 desired = Vector2.zero;
        if (combat.LocalPresentationAllowed && !combat.IsLocalInputBlocked() &&
            Mouse.current != null && Application.isFocused && mainCamera != null)
        {
            Rect viewport = mainCamera.pixelRect;
            Vector2 mouse = Mouse.current.position.ReadValue();
            if (viewport.width > 0f && viewport.height > 0f && viewport.Contains(mouse))
            {
                Vector2 normalized = new Vector2((mouse.x-viewport.center.x)/(viewport.width*.5f),
                    (mouse.y-viewport.center.y)/(viewport.height*.5f));
                float amount = normalized.magnitude;
                Vector2 direction = amount > .0001f ? normalized / amount : Vector2.zero;
                float remapped = Mathf.InverseLerp(Mathf.Clamp(screenDeadZone,0,.5f),1f,amount);
                Vector2 input = direction * remapped;
                input.y *= Mathf.Clamp01(verticalFactor);
                float max = combat.IsCombatModeActive ? combatMaxOffset : explorationMaxOffset;
                max = Mathf.Max(0f,max);
                if (mainCamera.orthographic)
                    max = Mathf.Min(max,mainCamera.orthographicSize * Mathf.Clamp(maxViewportOffset,.02f,.5f));
                desired = Vector2.ClampMagnitude(input,1f) * max;
            }
        }
        currentOffset = Vector2.SmoothDamp(currentOffset,desired,ref velocity,
            Mathf.Max(.01f,mouseSmoothTime),Mathf.Infinity,Time.unscaledDeltaTime);
        Vector3 world = new Vector3(currentOffset.x,currentOffset.y,0f);
        Vector3 damping = overrideFollowDamping
            ? new Vector3(Mathf.Max(0,followDamping),Mathf.Max(0,followDamping),baseDamping.z)
            : baseDamping;

        if (composer != null)
        {
            // Position Composer TargetOffset is target-local. Convert from the world XY plane.
            composer.TargetOffset = baseOffset + Quaternion.Inverse(boundTarget.rotation) * world;
            composer.Damping = damping;
        }
        else if (follow != null)
        {
            var settings = follow.TrackerSettings;
            Vector3 offset = world;
            // Flat 2D rig: world-up binding removes roll. LazyFollow uses camera axes.
            switch(settings.BindingMode)
            {
                case BindingMode.LockToTarget:
                    offset = Quaternion.Inverse(boundTarget.rotation) * world; break;
                case BindingMode.LockToTargetOnAssign:
                    offset = Quaternion.Inverse(assignedTargetRotation) * world; break;
                case BindingMode.LazyFollow:
                    if(mainCamera!=null) offset = mainCamera.transform.InverseTransformDirection(world);
                    break;
                // WorldSpace, LockToTargetWithWorldUp, LockToTargetNoRoll:
                // expected XY-plane camera and player sprite flips (no yaw).
            }
            follow.FollowOffset = baseOffset + offset;
            settings.PositionDamping = damping;
            follow.TrackerSettings = settings;
        }
    }

    public void RestoreCamera()
    {
        if (composer != null)
        {
            composer.TargetOffset = baseOffset;
            composer.Damping = baseDamping;
        }
        if (follow != null)
        {
            follow.FollowOffset = baseOffset;
            var settings = follow.TrackerSettings;
            settings.PositionDamping = baseDamping;
            follow.TrackerSettings = settings;
        }
        rig = null; composer = null; follow = null; boundTarget = null;
        currentOffset = velocity = Vector2.zero;
    }
    private void OnDisable() => RestoreCamera();
    private void OnDestroy() => RestoreCamera();
}
