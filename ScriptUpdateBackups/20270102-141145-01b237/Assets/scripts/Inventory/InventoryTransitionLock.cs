using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

[RequireComponent(typeof(PlayerInventory))]
public class InventoryTransitionLock : NetworkBehaviour
{
    public NetworkVariable<bool> IsLocked = new(
        false,
        NetworkVariableReadPermission.Owner,
        NetworkVariableWritePermission.Server
    );

    private NetworkSceneManager subscribedSceneManager;

    public bool CanModifyInventory =>
        IsSpawned &&
        !IsLocked.Value &&
        !DungeonPortal.EntryInProgress &&
        !HubReturnPortal.ReturnInProgress &&
        !SafeLocationTravel.IsLoading;

    // ==============================
    // NETWORK LIFECYCLE
    // ==============================

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        var manager = NetworkManager.Singleton;

        if (manager == null ||
            manager.SceneManager == null)
            return;

        subscribedSceneManager = manager.SceneManager;

        subscribedSceneManager.OnLoadEventCompleted +=
            OnSceneLoadCompleted;
    }

    public override void OnNetworkDespawn()
    {
        if (subscribedSceneManager != null)
        {
            subscribedSceneManager.OnLoadEventCompleted -=
                OnSceneLoadCompleted;

            subscribedSceneManager = null;
        }

        if (IsServer)
        {
            IsLocked.Value = false;
        }

        base.OnNetworkDespawn();
    }

    // ==============================
    // LOCK INVENTORY
    // ==============================

    public bool LockInventory()
    {
        if (!IsServer || !IsSpawned)
            return false;

        if (IsLocked.Value)
            return true;

        IsLocked.Value = true;

        Debug.Log(
            $"[InventoryLock] Player {OwnerClientId} locked."
        );

        return true;
    }

    // ==============================
    // UNLOCK INVENTORY
    // ==============================

    public bool UnlockInventory()
    {
        if (!IsServer || !IsSpawned)
            return false;

        if (!IsLocked.Value)
            return true;

        IsLocked.Value = false;

        Debug.Log(
            $"[InventoryLock] Player {OwnerClientId} unlocked."
        );

        return true;
    }

    // ==============================
    // SCENE LOAD COMPLETED
    // ==============================

    private void OnSceneLoadCompleted(
        string sceneName,
        LoadSceneMode loadSceneMode,
        List<ulong> clientsCompleted,
        List<ulong> clientsTimedOut)
    {
        if (!IsServer ||
            !IsSpawned ||
            !IsLocked.Value)
            return;

        if (NetworkManager.Singleton == null || NetworkManager.Singleton.ShutdownInProgress) return;

        if (loadSceneMode != LoadSceneMode.Single)
            return;

        if (!clientsCompleted.Contains(OwnerClientId))
            return;

        if (clientsTimedOut.Contains(OwnerClientId))
            return;

        PlayerStats stats =
            GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive)
            return;

        // A safe-location transfer has its own confirmed save and roster monitor.
        // Do not unlock or start the dungeon extraction protocol here.
        if (SafeLocationTravel.IsLoading && ExpeditionScenes.IsSafe(sceneName))
            return;

        // Chained expeditions keep the lock until the host monitor has
        // validated generation and every participant's scene completion.
        if (ExpeditionTravel.IsLoading && ExpeditionScenes.IsDungeon(sceneName))
            return;

        switch (sceneName)
        {
            case "DungeonMap":
            case "EncounterMap":

                CompleteDungeonEntry();

                break;

            case "MapaHUB":

                WaitForHubSave();

                break;
        }
    }

    // ==============================
    // DUNGEON ENTRY COMPLETED
    // ==============================

    private void CompleteDungeonEntry()
    {
        if (!IsServer ||
            !IsSpawned ||
            !IsLocked.Value)
            return;

        UnlockInventory();

        Debug.Log(
            $"[InventoryLock] Player {OwnerClientId} " +
            "successfully entered dungeon."
        );
    }

    // ==============================
    // WAIT FOR HUB SAVE
    // ==============================

    private void WaitForHubSave()
    {
        Debug.Log(
            $"[InventoryLock] Player {OwnerClientId} " +
            "returned to HUB. Waiting for save confirmation."
        );

        // Inventory must remain locked until
        // the character and inventory are saved.
    }

    // ==============================
    // SAFE HUB RETURN COMPLETED
    // ==============================

    public bool CompleteHubReturn()
    {
        if (!IsServer ||
            !IsSpawned ||
            !IsLocked.Value)
            return false;

        if (SceneManager.GetActiveScene().name !=
            "MapaHUB")
            return false;

        PlayerStats stats =
            GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive)
            return false;

        if (!UnlockInventory())
            return false;

        Debug.Log(
            $"[InventoryLock] Player {OwnerClientId} " +
            "safe HUB return completed."
        );

        return true;
    }
}