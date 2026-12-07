using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerNoClip : NetworkBehaviour
{
    [Header("Debug")]
    [SerializeField] private bool noClip = false;

    [Header("Flight Settings")]
    [SerializeField] private float flySpeed = 8f;

    private Rigidbody2D rb;
    private PlayerMovement playerMovement;

    private Collider2D[] playerColliders;
    private bool[] originalTriggers;

    private float originalGravity;
    private bool previousNoClip;
    private bool movementWasEnabled;

    private Vector2 movement;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        playerMovement = GetComponent<PlayerMovement>();

        playerColliders = GetComponentsInChildren<Collider2D>();
        originalTriggers = new bool[playerColliders.Length];

        for (int i = 0; i < playerColliders.Length; i++)
        {
            originalTriggers[i] = playerColliders[i].isTrigger;
        }
    }

    private void Update()
    {
        // Tylko lokalny gracz może korzystać z NoClip.
        if (!IsSpawned || !IsOwner)
            return;

        if (previousNoClip != noClip)
        {
            ApplyNoClip();
            previousNoClip = noClip;
        }

        if (!noClip)
            return;

        movement = Vector2.zero;

        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed)
                movement.y += 1;

            if (Keyboard.current.sKey.isPressed)
                movement.y -= 1;

            if (Keyboard.current.aKey.isPressed)
                movement.x -= 1;

            if (Keyboard.current.dKey.isPressed)
                movement.x += 1;

            if (Keyboard.current.spaceKey.isPressed)
                movement.y += 1;

            if (Keyboard.current.leftCtrlKey.isPressed)
                movement.y -= 1;
        }
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsOwner || !noClip)
            return;

        rb.gravityScale = 0f;
        rb.linearVelocity = movement.normalized * flySpeed;
    }

    private void ApplyNoClip()
    {
        if (noClip)
        {
            originalGravity = rb.gravityScale;

            if (playerMovement != null)
            {
                movementWasEnabled = playerMovement.enabled;
                playerMovement.enabled = false;
            }
        }

        for (int i = 0; i < playerColliders.Length; i++)
        {
            if (playerColliders[i] == null)
                continue;

            playerColliders[i].isTrigger =
                noClip || originalTriggers[i];
        }

        rb.gravityScale = noClip ? 0f : originalGravity;
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;

        if (!noClip && playerMovement != null)
        {
            playerMovement.enabled = movementWasEnabled;
        }

        Debug.Log(
            "Player " + OwnerClientId +
            " | NoClip: " + noClip
        );
    }
}