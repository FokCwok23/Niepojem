using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public class DungeonPortal : NetworkBehaviour
{
    [SerializeField] private string dungeonScene = "MapaTEST";
    [SerializeField] private float confirmationTimeout = 15f;
    [SerializeField] private float activationRange = 3f;

    public static bool EntryInProgress { get; private set; }
    private readonly HashSet<ulong> participants = new();
    private readonly HashSet<ulong> confirmed = new();
    private bool waiting;
    private bool isTeleporting;
    private float deadline;

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!IsSpawned) return;
        NetworkObject player = collision.GetComponentInParent<NetworkObject>();
        if (player == null || !player.IsPlayerObject || !player.IsLocalPlayer)
            return;
        EnterDungeonRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void EnterDungeonRpc(RpcParams rpcParams = default)
    {
        if (isTeleporting || EntryInProgress) return;
        var manager = NetworkManager.Singleton;
        if (!manager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId,
            out var sender) || sender.PlayerObject == null) return;
        if (Vector2.Distance(sender.PlayerObject.transform.position,
            transform.position) > activationRange) return;

        participants.Clear();
        confirmed.Clear();
        foreach (var client in manager.ConnectedClientsList)
        {
            if (client.PlayerObject == null) return;
            var stats = client.PlayerObject.GetComponent<PlayerStats>();
            if (stats == null || !stats.IsInitialized.Value || !stats.IsAlive)
                return;
            participants.Add(client.ClientId);
        }
        if (participants.Count == 0) return;

        isTeleporting = true;
        EntryInProgress = true;
        waiting = true;
        deadline = Time.realtimeSinceStartup + confirmationTimeout;
        PrepareDungeonRpc();
    }

    [Rpc(SendTo.ClientsAndHost)]
    private void PrepareDungeonRpc()
    {
        var player = NetworkManager.Singleton.LocalClient?.PlayerObject;
        var character = player != null ? player.GetComponent<PlayerCharacter>() : null;
        bool success = character != null && character.LockLocalCharacterForDungeon();
        ConfirmDungeonRpc(success);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ConfirmDungeonRpc(bool success, RpcParams rpcParams = default)
    {
        if (!waiting || !participants.Contains(rpcParams.Receive.SenderClientId)) return;
        if (!success)
        {
            AbortEntry("Character save failed.");
            return;
        }
        confirmed.Add(rpcParams.Receive.SenderClientId);
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer || !waiting) return;
        var manager = NetworkManager.Singleton;
        if (manager.ConnectedClientsList.Count != participants.Count)
        {
            AbortEntry("Party changed during preparation.");
            return;
        }
        foreach (ulong id in participants)
        {
            if (!manager.ConnectedClients.ContainsKey(id))
            {
                AbortEntry("Participant disconnected.");
                return;
            }
        }
        if (confirmed.Count == participants.Count)
        {
            waiting = false;
            var status = manager.SceneManager.LoadScene(dungeonScene, LoadSceneMode.Single);
            if (status != SceneEventProgressStatus.Started)
                AbortEntry("Scene load failed: " + status);
            else
                Debug.Log("[DungeonPortal] All participants confirmed dungeon lock.");
        }
        else if (Time.realtimeSinceStartup >= deadline)
            AbortEntry("Confirmation timeout.");
    }

    private void AbortEntry(string reason)
    {
        waiting = false;
        // Fail closed: never silently remove a persisted lock.
        Debug.LogError("[DungeonPortal] Entry aborted: " + reason +
            " | Existing dungeon locks remain. End session.");
        NetworkManager.Singleton.Shutdown();
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer) EntryInProgress = false;
        base.OnNetworkDespawn();
    }
}
