using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(Animator))]
public class PlayerAnimation : NetworkBehaviour
{
    static readonly int SpeedHash     = Animator.StringToHash("Speed");
    static readonly int VelocityYHash = Animator.StringToHash("VelocityY");
    static readonly int GroundedHash  = Animator.StringToHash("IsGrounded");

    Animator animator;
    SpriteRenderer sr;
    Rigidbody2D rb;
    PlayerMovement movement;

    readonly NetworkVariable<bool> facingLeft = new(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner);

    void Awake()
    {
        animator = GetComponent<Animator>();
        sr = GetComponent<SpriteRenderer>();
        rb = GetComponent<Rigidbody2D>();
        movement = GetComponent<PlayerMovement>();
    }

    void Update()
    {
        if (!IsSpawned) return;

        if (IsOwner)
        {
            Vector2 v = rb.linearVelocity;

            animator.SetFloat(SpeedHash, Mathf.Abs(v.x));
            animator.SetFloat(VelocityYHash, v.y);
            animator.SetBool(GroundedHash, movement.IsGrounded);

            if (Mathf.Abs(v.x) > 0.1f)
                facingLeft.Value = v.x < 0f;
        }

        sr.flipX = !facingLeft.Value;
    }
}