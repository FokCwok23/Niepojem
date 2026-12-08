using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public class TeamWipeManager : NetworkBehaviour
{
    public static TeamWipeManager Instance { get; private set; }

    [Header("Team Wipe Settings")]

    [SerializeField, Min(0.1f)]
    private float checkInterval = 0.25f;

    public NetworkVariable<bool> IsTeamWiped = new(false);

    public NetworkVariable<int> AlivePlayers = new(0);
    public NetworkVariable<int> DownedPlayers = new(0);
    public NetworkVariable<int> TotalPlayers = new(0);

    private float checkTimer;

    private void Awake()
    {
        Instance = this;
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

        checkTimer += Time.deltaTime;

        if (checkTimer >= checkInterval)
        {
            checkTimer = 0f;

            CheckTeamState();
        }
    }

    private void CheckTeamState()
    {
        List<PlayerStats> players = new();

        int alive = 0;
        int downed = 0;

        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            NetworkObject playerObject = client.PlayerObject;

            // Wait until every connected player is initialized

            if (playerObject == null ||
                !playerObject.IsSpawned)
                return;

            PlayerStats stats =
                playerObject.GetComponent<PlayerStats>();

            if (stats == null ||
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
        }

        TotalPlayers.Value = players.Count;
        AlivePlayers.Value = alive;
        DownedPlayers.Value = downed;

        // No players in session

        if (players.Count == 0)
            return;

        // At least one player is alive

        if (alive > 0)
            return;

        // All players are downed

        if (downed == players.Count)
        {
            TriggerTeamWipe(players);
        }
    }

    private void TriggerTeamWipe(
        List<PlayerStats> players)
    {
        if (!IsServer || IsTeamWiped.Value)
            return;

        IsTeamWiped.Value = true;

        Debug.LogWarning(
            "[TeamWipeManager] TEAM WIPE!"
        );

        foreach (PlayerStats player in players)
        {
            player.PermanentDeath();
        }

        AlivePlayers.Value = 0;
        DownedPlayers.Value = 0;

        Debug.LogWarning(
            "[TeamWipeManager] All characters are dead."
        );
    }
}