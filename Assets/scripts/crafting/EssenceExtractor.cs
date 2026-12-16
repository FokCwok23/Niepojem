using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using Unity.Collections;

[RequireComponent(typeof(NetworkObject))]
public class EssenceExtractor : NetworkBehaviour
{
    [Header("References")]
    [SerializeField]
    private EssenceDatabase database;

    [Header("Settings")]
    [SerializeField, Min(0.5f)]
    private float interactionRange = 3f;

    [SerializeField, Range(1, 100)]
    private int maxBatchSize = 100;

    private readonly Dictionary<ulong, double>
        lastRequestTimes = new();

    public EssenceDatabase Database => database;

    public float InteractionRange =>
        interactionRange;

    public bool IsInRange(Transform player)
    {
        if (player == null ||
            player.gameObject.scene != gameObject.scene)
            return false;

        return Vector2.Distance(
            player.position,
            transform.position
        ) <= interactionRange;
    }

    public bool RequestConversion(
        string essenceId,
        ItemQuality quality,
        int quantity)
    {
        if (!IsSpawned ||
            !IsClient ||
            !ItemDatabase.IsValidItemId(essenceId) ||
            !ItemInstance.IsValidQuality(quality) ||
            quantity < 1 ||
            quantity > maxBatchSize)
            return false;

        ConvertEssenceRpc(
            new FixedString128Bytes(essenceId),
            (int)quality,
            quantity
        );

        return true;
    }

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Everyone)]
    private void ConvertEssenceRpc(
        FixedString128Bytes essenceId,
        int qualityValue,
        int quantity,
        RpcParams rpcParams = default)
    {
        if (!IsServer ||
            !IsSpawned ||
            database == null)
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

        NetworkObject player = client.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            player.OwnerClientId != senderId)
            return;

        if (!IsInRange(player.transform))
            return;

        if (quantity < 1 ||
            quantity > maxBatchSize)
            return;

        ItemQuality quality =
            (ItemQuality)qualityValue;

        if (!ItemInstance.IsValidQuality(quality))
            return;

        double now =
            Time.realtimeSinceStartupAsDouble;

        if (lastRequestTimes.TryGetValue(
                senderId,
                out double previousTime) &&
            now - previousTime < 0.15d)
            return;

        lastRequestTimes[senderId] = now;

        if (!database.IsDatabaseValid())
            return;

        EssenceData essence =
            database.GetEssence(
                essenceId.ToString()
            );

        if (essence == null)
            return;

        PlayerInventory inventory =
            player.GetComponent<PlayerInventory>();

        if (inventory == null ||
            !inventory.CanModifyInventory)
            return;

        inventory.TryConvertEssence(
            essence,
            quality,
            quantity
        );
    }

    public int GetAvailableMaterials(
        PlayerInventory inventory,
        EssenceData essence,
        ItemQuality quality)
    {
        if (inventory == null ||
            !inventory.IsSpawned ||
            !inventory.IsOwner ||
            !inventory.IsInventoryLoaded.Value ||
            essence == null ||
            !essence.IsValidEssence() ||
            !ItemInstance.IsValidQuality(quality))
            return 0;

        long total = 0;

        string materialId =
            essence.SourceMaterial.itemId;

        for (int i = 0;
             i < inventory.GetSyncedCapacity();
             i++)
        {
            InventorySlotNetworkData slot =
                inventory.GetSyncedSlot(i);

            if (slot.IsEmpty)
                continue;

            if (slot.ItemId.ToString() != materialId ||
                slot.Quality != (int)quality)
                continue;

            total += slot.Amount;

            if (total >= int.MaxValue)
                return int.MaxValue;
        }

        return (int)total;
    }

    public int GetMaxCraftable(
        PlayerInventory inventory,
        EssenceData essence,
        ItemQuality quality)
    {
        if (essence == null)
            return 0;

        int available = GetAvailableMaterials(
            inventory,
            essence,
            quality
        );

        return Mathf.Min(
            maxBatchSize,
            available / essence.RequiredMaterialAmount
        );
    }

    public override void OnNetworkDespawn()
    {
        lastRequestTimes.Clear();
        base.OnNetworkDespawn();
    }
}