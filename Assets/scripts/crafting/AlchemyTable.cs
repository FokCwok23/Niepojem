using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using Unity.Collections;

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(CraftingStationState))]
public class AlchemyTable : NetworkBehaviour
{
    [Header("References")]
    [SerializeField] private AlchemyDatabase database;

    [Header("Settings")]
    [SerializeField, Min(0.5f)]
    private float interactionRange = 3f;

    private readonly Dictionary<ulong, double>
        lastRequestTimes = new();

    public AlchemyDatabase Database => database;

    public float InteractionRange => interactionRange;

    public CraftingStationState StationState =>
        GetComponent<CraftingStationState>();

    public CraftingStationLevel CurrentLevel =>
        StationState != null
            ? StationState.Level
            : CraftingStationLevel.Level0;

    public bool CanUse =>
        CraftingStationAccess.CanUse(
            this,
            CraftingStationType.AlchemyTable
        );

    public event Action<AlchemyResult, string, int>
        OnBrewingCompleted;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (IsServer && NetworkManager != null)
            NetworkManager.OnClientDisconnectCallback +=
                HandleDisconnect;
    }

    private void HandleDisconnect(ulong clientId)
    {
        lastRequestTimes.Remove(clientId);
    }

    public bool IsInRange(Transform player)
    {
        return CanUse &&
            player != null &&
            player.gameObject.scene == gameObject.scene &&
            Vector2.Distance(
                player.position,
                transform.position
            ) <= interactionRange;
    }

    public bool RequestBrew(
        string recipeId,
        int quantity,
        bool highestQualityFirst)
    {
        if (!IsSpawned ||
            !IsClient ||
            !CanUse ||
            !ItemDatabase.IsValidItemId(recipeId) ||
            quantity < 1 ||
            quantity > AlchemyProductionPlanner.MaxBatch)
            return false;

        NetworkObject player =
            NetworkManager.Singleton?.LocalClient?.PlayerObject;

        if (player == null ||
            !player.IsOwner ||
            !IsInRange(player.transform))
            return false;

        BrewRpc(
            new FixedString128Bytes(recipeId),
            quantity,
            highestQualityFirst
        );

        return true;
    }

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Everyone)]
    private void BrewRpc(
        FixedString128Bytes recipeId,
        int quantity,
        bool highestQualityFirst,
        RpcParams rpcParams = default)
    {
        if (!IsServer || !IsSpawned)
            return;

        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            manager.ShutdownInProgress)
            return;

        ulong senderId = rpcParams.Receive.SenderClientId;

        if (!manager.ConnectedClients.TryGetValue(
            senderId,
            out NetworkClient client))
            return;

        double now = Time.realtimeSinceStartupAsDouble;

        if (lastRequestTimes.TryGetValue(
                senderId,
                out double previous) &&
            now - previous < 0.15d)
            return;

        lastRequestTimes[senderId] = now;

        NetworkObject player = client.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            player.OwnerClientId != senderId)
        {
            SendResult(senderId, AlchemyResult.InvalidPlayer);
            return;
        }

        if (!IsInRange(player.transform) ||
            !CraftingStationAccess.TryGetLevel(
                this,
                CraftingStationType.AlchemyTable,
                out CraftingStationLevel stationLevel))
        {
            SendResult(senderId, AlchemyResult.InvalidStation);
            return;
        }

        PlayerStats stats = player.GetComponent<PlayerStats>();

        PlayerInventory inventory =
            player.GetComponent<PlayerInventory>();

        if (stats == null ||
            inventory == null ||
            !stats.IsSpawned ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive ||
            stats.CurrentHealth.Value <= 0)
        {
            SendResult(senderId, AlchemyResult.InvalidPlayer);
            return;
        }

        if (!inventory.CanModifyInventory)
        {
            SendResult(senderId, AlchemyResult.InventoryLocked);
            return;
        }

        if (database == null || !database.IsDatabaseValid())
        {
            SendResult(senderId, AlchemyResult.InvalidDatabase);
            return;
        }

        if (quantity < 1 ||
            quantity > AlchemyProductionPlanner.MaxBatch)
        {
            SendResult(senderId, AlchemyResult.InvalidQuantity);
            return;
        }

        AlchemyRecipeData recipe =
            database.GetRecipe(recipeId.ToString());

        if (recipe == null)
        {
            SendResult(senderId, AlchemyResult.InvalidRecipe);
            return;
        }

        AlchemyResult result =
            inventory.TryBrewPotions(
                recipe,
                database,
                quantity,
                highestQualityFirst,
                out int producedAmount,
                stationLevel
            );

        SendResult(
            senderId,
            result,
            result == AlchemyResult.Success
                ? recipe.resultItem.itemId
                : "",
            producedAmount
        );
    }

    private void SendResult(
        ulong clientId,
        AlchemyResult result,
        string itemId = "",
        int amount = 0)
    {
        BrewingCompletedRpc(
            (int)result,
            new FixedString128Bytes(itemId),
            amount,
            RpcTarget.Single(
                clientId,
                RpcTargetUse.Temp
            )
        );
    }

    [Rpc(
        SendTo.SpecifiedInParams,
        InvokePermission = RpcInvokePermission.Server)]
    private void BrewingCompletedRpc(
        int result,
        FixedString128Bytes itemId,
        int amount,
        RpcParams rpcParams = default)
    {
        OnBrewingCompleted?.Invoke(
            (AlchemyResult)result,
            itemId.ToString(),
            amount
        );
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer && NetworkManager != null)
            NetworkManager.OnClientDisconnectCallback -=
                HandleDisconnect;

        lastRequestTimes.Clear();

        base.OnNetworkDespawn();
    }
}