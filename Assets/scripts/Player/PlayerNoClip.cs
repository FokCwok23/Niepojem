
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerNoClip : MonoBehaviour
{
    [Header("Debug")]
    [SerializeField] private bool noClip = false;

    [Header("Flight Settings")]
    [SerializeField] private float flySpeed = 8f;

    private Rigidbody2D rb;
    private Collider2D[] playerColliders;

    private bool[] originalTriggers;
    private float originalGravity;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        playerColliders = GetComponentsInChildren<Collider2D>();

        originalTriggers = new bool[playerColliders.Length];

        for (int i = 0; i < playerColliders.Length; i++)
        {
            originalTriggers[i] = playerColliders[i].isTrigger;
        }

        originalGravity = rb.gravityScale;

        ApplyNoClip();
    }

    private void Update()
    {
        if (!noClip || rb == null)
            return;

        Vector2 movement = Vector2.zero;

        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed) movement.y += 1;
            if (Keyboard.current.sKey.isPressed) movement.y -= 1;
            if (Keyboard.current.aKey.isPressed) movement.x -= 1;
            if (Keyboard.current.dKey.isPressed) movement.x += 1;

            if (Keyboard.current.spaceKey.isPressed) movement.y += 1;
            if (Keyboard.current.leftCtrlKey.isPressed) movement.y -= 1;
        }

        rb.linearVelocity = movement.normalized * flySpeed;
    }

    private void OnValidate()
    {
        if (Application.isPlaying && rb != null)
            ApplyNoClip();
    }

    private void ApplyNoClip()
    {
        if (playerColliders == null)
            return;

        for (int i = 0; i < playerColliders.Length; i++)
        {
            if (playerColliders[i] == null)
                continue;

            if (!originalTriggers[i])
            {
                playerColliders[i].isTrigger = noClip;
            }
        }

        rb.gravityScale = noClip ? 0f : originalGravity;

        if (!noClip)
            rb.linearVelocity = Vector2.zero;
    }
}
