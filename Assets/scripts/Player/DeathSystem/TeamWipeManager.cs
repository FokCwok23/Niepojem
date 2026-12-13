using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public class TeamWipeManager : NetworkBehaviour
{
    public static TeamWipeManager Instance
    {
        get;
        private set;
    }

    [Header("Team Wipe Settings")]

    [SerializeField, Min(0.1f)]
    private float checkInterval = 0.25f;

    public NetworkVariable<bool> IsTeamWiped = new(false);

    public NetworkVariable<int> AlivePlayers = new(0);
    public NetworkVariable<int> DownedPlayers = new(0);
    public NetworkVariable<int> DeadPlayers = new(0);
    public NetworkVariable<int> TotalPlayers = new(0);

    private float checkTimer;

    private void Awake()
    {
        Instance = this;
    }

    public override void OnNetworkSpawn()
    {
        checkTimer = 0f;

        if (!IsServer)
            return;

        IsTeamWiped.Value = false;

        AlivePlayers.Value = 0;
        DownedPlayers.Value = 0;
        DeadPlayers.Value = 0;
        TotalPlayers.Value = 0;
    }

    public override void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        base.OnDestroy();
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer)
            return;

        if (IsTeamWiped.Value)
            return;

        var manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            manager.ShutdownInProgress)
            return;

        checkTimer += Time.deltaTime;

        if (checkTimer >= checkInterval)
        {
            checkTimer = 0f;

            CheckTeamState();
        }
    }

    // ==============================
    // TEAM STATE VALIDATION
    // ==============================

    private void CheckTeamState()
    {
        List<PlayerStats> players = new();

        int alive = 0;
        int downed = 0;
        int dead = 0;

        foreach (var client in
                 NetworkManager.Singleton.ConnectedClientsList)
        {
            NetworkObject playerObject =
                client.PlayerObject;

            // Wait until every connected player
            // has been initialized.

            if (playerObject == null ||
                !playerObject.IsSpawned)
                return;

            PlayerStats stats =
                playerObject.GetComponent<PlayerStats>();

            if (stats == null ||
                !stats.IsSpawned ||
                !stats.IsInitialized.Value)
                return;

            players.Add(stats);

            if (stats.IsAlive)
            {
                alive++;
            }
            else if (stats.IsDowned)
            {
                downed++;
            }
            else if (stats.IsPermanentlyDead)
            {
                dead++;
            }
        }

        TotalPlayers.Value = players.Count;
        AlivePlayers.Value = alive;
        DownedPlayers.Value = downed;
        DeadPlayers.Value = dead;

        // No players in session.

        if (players.Count == 0)
            return;

        // At least one player can still revive
        // the remaining party members.

        if (alive > 0)
            return;

        // Everyone is downed or permanently dead.

        if (downed + dead == players.Count)
        {
            TriggerTeamWipe(players);
        }
    }

    // ==============================
    // TEAM WIPE
    // ==============================

    private void TriggerTeamWipe(
        List<PlayerStats> players)
    {
        if (!IsServer ||
            !IsSpawned ||
            IsTeamWiped.Value ||
            players == null ||
            players.Count == 0)
            return;

        // Final validation before committing death.

        foreach (PlayerStats player in players)
        {
            if (player == null ||
                !player.IsSpawned ||
                !player.IsInitialized.Value ||
                player.IsAlive)
                return;
        }

        IsTeamWiped.Value = true;

        Debug.LogWarning(
            "[TeamWipeManager] TEAM WIPE!"
        );

        int deadCount = 0;
        int downedCount = 0;
        int aliveCount = 0;

        foreach (PlayerStats player in players)
        {
            if (player.IsDowned)
            {
                player.PermanentDeath();
            }

            // InventoryDeathHandler automatically
            // removes the inventory after death.

            if (player.IsPermanentlyDead)
            {
                deadCount++;
            }
            else if (player.IsDowned)
            {
                downedCount++;
            }
            else if (player.IsAlive)
            {
                aliveCount++;
            }
        }

        AlivePlayers.Value = aliveCount;
        DownedPlayers.Value = downedCount;
        DeadPlayers.Value = deadCount;

        if (deadCount == players.Count)
        {
            Debug.LogWarning(
                "[TeamWipeManager] All characters are dead."
            );
        }
        else
        {
            Debug.LogError(
                "[TeamWipeManager] Death transition incomplete."
            );
        }
    }
}