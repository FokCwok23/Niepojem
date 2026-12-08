using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(PlayerStats))]
public class PlayerLifeVisual : NetworkBehaviour
{
    [Header("Visual References")]

    [SerializeField]
    private SpriteRenderer playerRenderer;

    [Header("Life State Colors")]

    [SerializeField]
    private Color downedColor = Color.red;

    [SerializeField]
    private Color deadColor = Color.gray;

    private Color originalColor;

    private PlayerStats playerStats;

    private void Awake()
    {
        playerStats = GetComponent<PlayerStats>();

        if (playerRenderer == null)
        {
            playerRenderer =
                GetComponentInChildren<SpriteRenderer>();
        }

        if (playerRenderer != null)
        {
            originalColor = playerRenderer.color;
        }
    }

    public override void OnNetworkSpawn()
    {
        playerStats.LifeState.OnValueChanged +=
            OnLifeStateChanged;

        UpdateVisual(playerStats.LifeState.Value);
    }

    public override void OnNetworkDespawn()
    {
        playerStats.LifeState.OnValueChanged -=
            OnLifeStateChanged;

        if (playerRenderer != null)
        {
            playerRenderer.color = originalColor;
        }
    }

    private void OnLifeStateChanged(
        PlayerLifeState previousState,
        PlayerLifeState newState)
    {
        UpdateVisual(newState);
    }

    private void UpdateVisual(PlayerLifeState state)
    {
        if (playerRenderer == null)
            return;

        switch (state)
        {
            case PlayerLifeState.Alive:

                playerRenderer.color = originalColor;

                break;

            case PlayerLifeState.Downed:

                playerRenderer.color = downedColor;

                break;

            case PlayerLifeState.Dead:

                playerRenderer.color = deadColor;

                break;
        }
    }
}