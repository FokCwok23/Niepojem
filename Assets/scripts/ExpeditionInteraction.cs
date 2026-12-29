using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public static class ExpeditionInteraction
{
    public static bool TryGetPlayer(ulong clientId, Component target, float range,
        out NetworkObject player)
    {
        player = null;
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || !nm.IsListening ||
            DungeonPortal.EntryInProgress || HubReturnPortal.ReturnInProgress || SafeLocationTravel.IsLoading ||
            !nm.ConnectedClients.TryGetValue(clientId, out var client)) return false;
        player = client.PlayerObject;
        if (player == null || !player.IsSpawned ||
            Vector2.Distance(player.transform.position, target.transform.position) > range) return false;
        var stats = player.GetComponent<PlayerStats>();
        var inventoryLock = player.GetComponent<InventoryTransitionLock>();
        return stats != null && stats.IsInitialized.Value && stats.IsAlive &&
            inventoryLock != null && !inventoryLock.IsLocked.Value;
    }

    public static bool TryLocalInput(Component target, float range, out NetworkObject player)
    {
        player = null;
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsClient || !nm.IsConnectedClient || PauseMenu.IsPaused ||
            Keyboard.current == null || !Keyboard.current.wKey.wasPressedThisFrame ||
Keyboard.current.leftShiftKey.isPressed ||
Keyboard.current.rightShiftKey.isPressed) return false;
        player = nm.LocalClient?.PlayerObject;
        if (player == null || !player.IsSpawned ||
            Vector2.Distance(player.transform.position, target.transform.position) > range) return false;
        var stats = player.GetComponent<PlayerStats>();
        var transition = player.GetComponent<InventoryTransitionLock>();
        return stats != null && stats.IsInitialized.Value && stats.IsAlive &&
            transition != null && !transition.IsLocked.Value;
    }
}
