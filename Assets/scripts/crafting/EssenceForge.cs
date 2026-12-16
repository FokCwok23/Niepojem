using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using Unity.Collections;

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(CraftingStationState))]
public class EssenceForge : NetworkBehaviour
{
    [Header("References")]
    [SerializeField]
    private CraftingDatabase database;

    [SerializeField]
    private RecipeBook recipeBook;

    [Header("Settings")]
    [SerializeField, Min(0.5f)]
    private float interactionRange = 3f;

    private readonly Dictionary<ulong, double>
        lastRequestTimes = new();

    public CraftingDatabase Database => database;

    public RecipeBook RecipeBook => recipeBook;

    public CraftingStationState StationState =>
        GetComponent<CraftingStationState>();

    public CraftingStationLevel CurrentLevel =>
        StationState != null
            ? StationState.Level
            : CraftingStationLevel.Level0;

    public bool CanUse =>
        CraftingStationAccess.CanUse(
            this,
            CraftingStationType.Forge
        );

    public event Action<CraftingResult, string, ItemRarity>
        OnCraftingCompleted;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (IsServer && NetworkManager != null)
        {
            NetworkManager.OnClientDisconnectCallback +=
                HandleDisconnect;
        }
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

    public bool RequestCraft(
        int firstIndex,
        int secondIndex,
        int thirdIndex,
        InventorySlotNetworkData first,
        InventorySlotNetworkData second,
        InventorySlotNetworkData third)
    {
        if (!IsSpawned ||
            !IsClient ||
            !CanUse)
            return false;

        NetworkObject player =
            NetworkManager.Singleton?
                .LocalClient?.PlayerObject;

        if (player == null ||
            !player.IsOwner ||
            !IsInRange(player.transform))
            return false;

        CraftRpc(
            firstIndex,
            secondIndex,
            thirdIndex,
            first,
            second,
            third
        );

        return true;
    }

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Everyone)]
    private void CraftRpc(
        int firstIndex,
        int secondIndex,
        int thirdIndex,
        InventorySlotNetworkData first,
        InventorySlotNetworkData second,
        InventorySlotNetworkData third,
        RpcParams rpcParams = default)
    {
        if (!IsServer || !IsSpawned)
            return;

        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            manager.ShutdownInProgress)
            return;

        ulong senderId =
            rpcParams.Receive.SenderClientId;

        if (!manager.ConnectedClients.TryGetValue(
            senderId,
            out NetworkClient client))
            return;

        double now =
            Time.realtimeSinceStartupAsDouble;

        if (lastRequestTimes.TryGetValue(
                senderId,
                out double previous) &&
            now - previous < 0.15d)
            return;

        lastRequestTimes[senderId] = now;

        NetworkObject player =
            client.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            player.OwnerClientId != senderId)
        {
            SendResult(
                senderId,
                CraftingResult.InvalidPlayer
            );

            return;
        }

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive ||
            stats.CurrentHealth.Value <= 0)
        {
            SendResult(
                senderId,
                CraftingResult.InvalidPlayer
            );

            return;
        }

        if (!IsInRange(player.transform) ||
            !CraftingStationAccess.TryGetLevel(
                this,
                CraftingStationType.Forge,
                out CraftingStationLevel stationLevel))
        {
            SendResult(
                senderId,
                CraftingResult.InvalidStation
            );

            return;
        }

        if (database == null ||
            recipeBook == null ||
            !recipeBook.IsSpawned ||
            !recipeBook.IsInitialized.Value ||
            recipeBook.Database != database)
        {
            SendResult(
                senderId,
                CraftingResult.InvalidDatabase
            );

            return;
        }

        PlayerInventory inventory =
            player.GetComponent<PlayerInventory>();

        CraftingResult status =
            CraftingInventoryTransaction.TryCraft(
                inventory,
                database,
                firstIndex,
                secondIndex,
                thirdIndex,
                first,
                second,
                third,
                out CraftingRecipeData recipe,
                out ItemInstance result,
                stationLevel
            );

        if (status != CraftingResult.Success)
        {
            SendResult(senderId, status);
            return;
        }

        recipeBook.Discover(recipe);

        SendResult(
            senderId,
            CraftingResult.Success,
            result.itemId,
            result.rarity
        );
    }

    private void SendResult(
        ulong clientId,
        CraftingResult result,
        string itemId = "",
        ItemRarity rarity = ItemRarity.Common)
    {
        CraftingCompletedRpc(
            (int)result,
            new FixedString128Bytes(itemId),
            (int)rarity,
            RpcTarget.Single(
                clientId,
                RpcTargetUse.Temp
            )
        );
    }

    [Rpc(
        SendTo.SpecifiedInParams,
        InvokePermission = RpcInvokePermission.Server)]
    private void CraftingCompletedRpc(
        int result,
        FixedString128Bytes itemId,
        int rarity,
        RpcParams rpcParams = default)
    {
        OnCraftingCompleted?.Invoke(
            (CraftingResult)result,
            itemId.ToString(),
            (ItemRarity)rarity
        );
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer && NetworkManager != null)
        {
            NetworkManager.OnClientDisconnectCallback -=
                HandleDisconnect;
        }

        lastRequestTimes.Clear();

        base.OnNetworkDespawn();
    }
}