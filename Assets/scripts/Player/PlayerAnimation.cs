using Unity.Netcode;
using UnityEngine;

public class PlayerAnimation : NetworkBehaviour
{
    static readonly int SpeedHash     = Animator.StringToHash("Speed");
    static readonly int VelocityYHash = Animator.StringToHash("VelocityY");
    static readonly int GroundedHash  = Animator.StringToHash("IsGrounded");

    [Header("References (puste = szukaj w childach)")]
    [SerializeField] private Animator animator;
    [SerializeField] private SpriteRenderer sr;

    [Header("Facing")]
    [Tooltip("Zaznacz, jeśli postać patrzy w złą stronę względem ruchu.")]
    [SerializeField] private bool flipInverted = true;

    Rigidbody2D rb;
    PlayerMovement movement;

    readonly NetworkVariable<bool> facingLeft = new(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner);

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        movement = GetComponent<PlayerMovement>();

        if (animator == null)
            animator = FindInChildrenOnly<Animator>();

        if (sr == null)
            sr = FindInChildrenOnly<SpriteRenderer>();

        if (animator == null || sr == null)
        {
            Debug.LogError("PlayerAnimation: brak Animator lub SpriteRenderer na childzie (Visual). Przypisz je w Inspectorze.", this);
            return;
        }

        if (animator.runtimeAnimatorController == null)
            Debug.LogError("PlayerAnimation: Animator na '" + animator.name + "' nie ma Controllera.", animator);
    }

    T FindInChildrenOnly<T>() where T : Component
    {
        foreach (var c in GetComponentsInChildren<T>(true))
        {
            if (c.transform != transform)
                return c;
        }
        return null;
    }

    void Update()
    {
        if (!IsSpawned || animator == null || sr == null) return;

        if (IsOwner)
        {
            Vector2 v = rb.linearVelocity;

            animator.SetFloat(SpeedHash, Mathf.Abs(v.x));
            animator.SetFloat(VelocityYHash, v.y);
            animator.SetBool(GroundedHash, movement.IsGrounded);

            if (Mathf.Abs(v.x) > 0.1f)
                facingLeft.Value = v.x < 0f;
        }

        // Domyślnie (flipInverted = true) to samo zachowanie co w oryginale: flipX = !facingLeft
        sr.flipX = flipInverted ? !facingLeft.Value : facingLeft.Value;
    }
}