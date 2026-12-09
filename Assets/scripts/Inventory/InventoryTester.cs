using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerInventory))]
public class InventoryTester : NetworkBehaviour
{
    private PlayerInventory inventory;

    private void Awake()
    {
        inventory = GetComponent<PlayerInventory>();
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner)
            return;

        if (Keyboard.current == null)
            return;

        if (Keyboard.current.numpad6Key.wasPressedThisFrame)
            DisplayInventoryRpc();

        if (Keyboard.current.numpad7Key.wasPressedThisFrame)
            RemoveTestItemRpc();

        if (Keyboard.current.numpad8Key.wasPressedThisFrame)
            ExpandInventoryRpc();

        if (Keyboard.current.numpad9Key.wasPressedThisFrame)
            SplitStackRpc();

        if (Keyboard.current.numpad0Key.wasPressedThisFrame)
            MergeStacksRpc();

        if (Keyboard.current.numpadPlusKey.wasPressedThisFrame)
            MoveItemRpc();
    }

    [Rpc(SendTo.Server)]
    private void DisplayInventoryRpc(
        RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        inventory.DisplayInventory();
    }

    [Rpc(SendTo.Server)]
    private void RemoveTestItemRpc(
        RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        inventory.TryRemoveItem(0, 1);
    }

    [Rpc(SendTo.Server)]
    private void ExpandInventoryRpc(
        RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        inventory.ExpandInventory(5);
    }

    [Rpc(SendTo.Server)]
    private void SplitStackRpc(
        RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        InventorySlot slot = inventory.GetSlot(0);

        if (slot == null || slot.IsEmpty)
            return;

        int amount = slot.stack.amount / 2;

        bool success = inventory.TrySplitStack(0, 1, amount);

        Debug.Log($"[TEST] Split result: {success}");

        inventory.DisplayInventory();
    }

    [Rpc(SendTo.Server)]
    private void MergeStacksRpc(
        RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        bool success = inventory.TryMergeStacks(1, 0);

        Debug.Log($"[TEST] Merge result: {success}");

        inventory.DisplayInventory();
    }

    [Rpc(SendTo.Server)]
    private void MoveItemRpc(
        RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId)
            return;

        bool success = inventory.TryMoveItem(0, 2);

        Debug.Log($"[TEST] Move result: {success}");

        inventory.DisplayInventory();
    }
}