using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(PlayerStats))]
public class PlayerRevivePrompt : NetworkBehaviour
{
    [Header("Revive Prompt")]

    [SerializeField]
    private GameObject revivePrompt;

    private PlayerStats playerStats;

    private void Awake()
    {
        playerStats = GetComponent<PlayerStats>();

        revivePrompt.SetActive(false);
    }

    private void Update()
    {
        if (!IsSpawned ||
            IsOwner ||
            !playerStats.IsInitialized.Value ||
            !playerStats.IsDowned ||
            PauseMenu.IsPaused)
        {
            HidePrompt();
            return;
        }

        if (NetworkManager.Singleton == null ||
            !NetworkManager.Singleton.IsListening)
        {
            HidePrompt();
            return;
        }

        NetworkObject localPlayer =
            NetworkManager.Singleton
                .LocalClient?.PlayerObject;

        if (localPlayer == null)
        {
            HidePrompt();
            return;
        }

        PlayerStats localStats =
            localPlayer.GetComponent<PlayerStats>();

        PlayerRevive localRevive =
            localPlayer.GetComponent<PlayerRevive>();

        if (localStats == null ||
            localRevive == null ||
            !localStats.IsInitialized.Value ||
            !localStats.IsAlive)
        {
            HidePrompt();
            return;
        }

        bool showPrompt =
            localRevive.FindNearestDownedPlayer()
            == playerStats;

        revivePrompt.SetActive(showPrompt);
    }

    private void HidePrompt()
    {
        revivePrompt.SetActive(false);
    }
}