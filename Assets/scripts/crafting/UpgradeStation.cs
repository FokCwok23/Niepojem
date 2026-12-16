using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(CraftingStationState))]
public class UpgradeStation : NetworkBehaviour
{
    [Header("Database")]
    [SerializeField] private UpgradeDatabase database;

    [Header("Station Settings")]
    [SerializeField, Min(0.5f)]
    private float interactionRange = 3f;

    [SerializeField, Min(0.1f)]
    private float requestCooldown = 0.5f;

    public UpgradeDatabase Database => database;

    public float InteractionRange => interactionRange;

    public CraftingStationState StationState =>
        GetComponent<CraftingStationState>();

    public UpgradeStationLevel CurrentLevel =>
        StationState != null
            ? (UpgradeStationLevel)(int)StationState.Level
            : UpgradeStationLevel.Level0;

    public bool CanUse =>
        CraftingStationAccess.CanUse(
            this,
            CraftingStationType.UpgradeStation
        );

    public int MaxUpgradeLevel =>
        CraftingStationBonuses.GetMaxUpgradeLevel(
            (CraftingStationLevel)(int)CurrentLevel
        );

    public event Action<UpgradeAttemptResult>
        OnUpgradeCompleted;

    public event Action<UpgradeStationLevel>
        OnStationLevelChanged;

    private readonly Dictionary<ulong, double>
        lastRequestTimes = new();

    private readonly HashSet<ulong>
        activeRequests = new();

    private readonly Dictionary<ulong, ulong>
        lastRequestIds = new();

    private ulong nextRequestId;

    private UpgradeStationLevel previousLevel;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        previousLevel = CurrentLevel;

        if (StationState != null)
        {
            StationState.OnStateChanged +=
                HandleStationStateChanged;
        }

        if (IsServer && NetworkManager != null)
        {
            NetworkManager.OnClientDisconnectCallback +=
                OnClientDisconnected;
        }
    }

    public override void OnNetworkDespawn()
    {
        if (StationState != null)
        {
            StationState.OnStateChanged -=
                HandleStationStateChanged;
        }

        if (IsServer && NetworkManager != null)
        {
            NetworkManager.OnClientDisconnectCallback -=
                OnClientDisconnected;
        }

        lastRequestTimes.Clear();
        lastRequestIds.Clear();
        activeRequests.Clear();

        nextRequestId = 0;

        base.OnNetworkDespawn();
    }

    private void OnClientDisconnected(ulong clientId)
    {
        lastRequestTimes.Remove(clientId);
        lastRequestIds.Remove(clientId);
        activeRequests.Remove(clientId);
    }

    private void HandleStationStateChanged()
    {
        UpgradeStationLevel current = CurrentLevel;

        if (current == previousLevel)
            return;

        previousLevel = current;

        OnStationLevelChanged?.Invoke(current);
    }

    // ==============================
    // STATION ACCESS
    // ==============================

    public bool IsInRange(Transform player)
    {
        if (!IsSpawned ||
            !CanUse ||
            player == null)
            return false;

        if (player.gameObject.scene !=
            gameObject.scene)
            return false;

        return Vector2.Distance(
            player.position,
            transform.position
        ) <= interactionRange;
    }

    public bool CanUpgradeItem(int currentUpgradeLevel)
    {
        if (!CanUse)
            return false;

        if (currentUpgradeLevel < 0 ||
            currentUpgradeLevel >= ItemInstance.MaxUpgradeLevel)
            return false;

        return currentUpgradeLevel < MaxUpgradeLevel;
    }

    // ==============================
    // CLIENT REQUESTS
    // ==============================

    public bool RequestInventoryUpgrade(
        int inventoryIndex)
    {
        if (!TryGetLocalPlayer(
            out NetworkObject player))
            return false;

        PlayerInventory inventory =
            player.GetComponent<PlayerInventory>();

        if (inventory == null ||
            !inventory.IsInventoryLoaded.Value)
            return false;

        if (inventoryIndex < 0 ||
            inventoryIndex >= inventory.GetSyncedCapacity())
            return false;

        InventorySlotNetworkData expected =
            inventory.GetSyncedSlot(inventoryIndex);

        if (expected.IsEmpty)
            return false;

        return SendUpgradeRequest(
            false,
            inventoryIndex,
            expected
        );
    }

    public bool RequestEquippedUpgrade(
        EquipmentSlot slot)
    {
        if (!TryGetLocalPlayer(
            out NetworkObject player))
            return false;

        PlayerEquipment equipment =
            player.GetComponent<PlayerEquipment>();

        if (equipment == null ||
            !equipment.IsEquipmentInitialized.Value ||
            !PlayerEquipment.IsValidSlot(slot))
            return false;

        InventorySlotNetworkData expected =
            equipment.GetSyncedSlot(slot);

        if (expected.IsEmpty)
            return false;

        return SendUpgradeRequest(
            true,
            (int)slot,
            expected
        );
    }

    private bool SendUpgradeRequest(
        bool equipped,
        int slotIndex,
        InventorySlotNetworkData expected)
    {
        if (!IsSpawned ||
            !IsClient ||
            !CanUse)
            return false;

        if (expected.IsEmpty ||
            expected.Amount != 1)
            return false;

        if (!CanUpgradeItem(expected.UpgradeLevel))
            return false;

        nextRequestId++;

        UpgradeRpc(
            equipped,
            slotIndex,
            expected,
            nextRequestId
        );

        return true;
    }

    private bool TryGetLocalPlayer(
        out NetworkObject player)
    {
        player = null;

        NetworkManager manager =
            NetworkManager.Singleton;

        if (!IsSpawned ||
            !CanUse ||
            manager == null ||
            !manager.IsClient ||
            manager.LocalClient == null)
            return false;

        player = manager.LocalClient.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            !player.IsOwner ||
            !IsInRange(player.transform))
            return false;

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        return stats != null &&
               stats.IsSpawned &&
               stats.IsInitialized.Value &&
               stats.IsAlive &&
               stats.CurrentHealth.Value > 0;
    }

    // ==============================
    // SERVER REQUEST
    // ==============================

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Everyone)]
    private void UpgradeRpc(
        bool equipped,
        int slotIndex,
        InventorySlotNetworkData expected,
        ulong requestId,
        RpcParams rpcParams = default)
    {
        if (!IsServer || !IsSpawned)
            return;

        ulong clientId =
            rpcParams.Receive.SenderClientId;

        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            manager.ShutdownInProgress)
            return;

        if (!manager.ConnectedClients.TryGetValue(
            clientId,
            out NetworkClient client))
            return;

        NetworkObject player = client.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            player.OwnerClientId != clientId)
        {
            SendResult(
                clientId,
                new UpgradeAttemptResult(
                    UpgradeResult.InvalidPlayer
                )
            );

            return;
        }

        if (requestId == 0)
            return;

        if (lastRequestIds.TryGetValue(
            clientId,
            out ulong previousRequestId) &&
            requestId <= previousRequestId)
            return;

        lastRequestIds[clientId] = requestId;

        double now =
            Time.realtimeSinceStartupAsDouble;

        if (lastRequestTimes.TryGetValue(
            clientId,
            out double lastRequest) &&
            now - lastRequest < requestCooldown)
        {
            SendResult(
                clientId,
                new UpgradeAttemptResult(
                    UpgradeResult.InventoryLocked
                )
            );

            return;
        }

        lastRequestTimes[clientId] = now;

        if (!activeRequests.Add(clientId))
            return;

        try
        {
            UpgradeAttemptResult result =
                ProcessUpgrade(
                    player,
                    equipped,
                    slotIndex,
                    expected
                );

            SendResult(clientId, result);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);

            SendResult(
                clientId,
                new UpgradeAttemptResult(
                    UpgradeResult.InternalError
                )
            );
        }
        finally
        {
            activeRequests.Remove(clientId);
        }
    }

    private UpgradeAttemptResult ProcessUpgrade(
        NetworkObject player,
        bool equipped,
        int slotIndex,
        InventorySlotNetworkData expected)
    {
        if (!IsInRange(player.transform) ||
            !CraftingStationAccess.TryGetLevel(
                this,
                CraftingStationType.UpgradeStation,
                out CraftingStationLevel stationLevel))
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidStation
            );
        }

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        PlayerInventory inventory =
            player.GetComponent<PlayerInventory>();

        if (stats == null ||
            inventory == null ||
            !stats.IsSpawned ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive ||
            stats.CurrentHealth.Value <= 0)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidPlayer
            );
        }

        if (!inventory.CanModifyInventory)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InventoryLocked
            );
        }

        if (database == null ||
            !database.IsDatabaseValid())
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidDatabase
            );
        }

        if (expected.IsEmpty ||
            expected.Amount != 1 ||
            !ItemInstance.IsValidInstanceId(
                expected.InstanceId.ToString()))
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidItem
            );
        }

        if (expected.UpgradeLevel < 0)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.InvalidItem
            );
        }

        if (expected.UpgradeLevel >=
            ItemInstance.MaxUpgradeLevel)
        {
            return new UpgradeAttemptResult(
                UpgradeResult.MaxUpgradeReached
            );
        }

        int maximum =
            CraftingStationBonuses.GetMaxUpgradeLevel(
                stationLevel
            );

        if (expected.UpgradeLevel >= maximum)
        {
            Debug.LogWarning(
                $"[Upgrade] Station Level {(int)stationLevel} " +
                $"allows upgrades only up to +{maximum}."
            );

            return new UpgradeAttemptResult(
                UpgradeResult.InvalidStation
            );
        }

        UpgradeAttemptResult attempt =
            inventory.TryUpgradeEquipment(
                database,
                (UpgradeStationLevel)(int)stationLevel,
                equipped,
                slotIndex,
                expected
            );

        if (attempt.materialsConsumed)
        {
            Debug.Log(
                $"[Upgrade] Station Lv. {(int)stationLevel}, " +
                $"Maximum: +{maximum}, " +
                $"Item: +{attempt.previousLevel} " +
                $"-> +{attempt.currentLevel}"
            );
        }

        return attempt;
    }

    // ==============================
    // SERVER RESPONSE
    // ==============================

    private void SendResult(
        ulong clientId,
        UpgradeAttemptResult result)
    {
        if (!IsServer || !IsSpawned)
            return;

        UpgradeCompletedRpc(
            (int)result.result,

            new FixedString128Bytes(
                result.instanceId ?? string.Empty
            ),

            result.previousLevel,

            result.currentLevel,

            result.materialsConsumed,

            RpcTarget.Single(
                clientId,
                RpcTargetUse.Temp
            )
        );
    }

    [Rpc(
        SendTo.SpecifiedInParams,
        InvokePermission = RpcInvokePermission.Server)]
    private void UpgradeCompletedRpc(
        int result,
        FixedString128Bytes instanceId,
        int previousLevel,
        int currentLevel,
        bool materialsConsumed,
        RpcParams rpcParams = default)
    {
        UpgradeAttemptResult attempt =
            new UpgradeAttemptResult(
                (UpgradeResult)result,
                instanceId.ToString(),
                previousLevel,
                currentLevel,
                materialsConsumed
            );

        OnUpgradeCompleted?.Invoke(attempt);
    }
}