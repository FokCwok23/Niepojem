using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerInventory))]
public class InventorySyncTester : NetworkBehaviour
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

        if (Keyboard.current.numpadMinusKey.wasPressedThisFrame)
        {
            DisplaySyncedInventory();
        }
    }

    private void DisplaySyncedInventory()
    {
        Debug.Log(
            $"===== LOCAL SYNCED INVENTORY =====\n" +
            $"Player: {OwnerClientId}\n" +
            $"Used slots: " +
            $"{inventory.GetSyncedUsedSlots()}/" +
            $"{inventory.GetSyncedCapacity()}"
        );

        for (int i = 0;
             i < inventory.GetSyncedCapacity();
             i++)
        {
            InventorySlotNetworkData slot =
                inventory.GetSyncedSlot(i);

            if (slot.IsEmpty)
            {
                Debug.Log($"Slot {i + 1}: Empty");
                continue;
            }

            Debug.Log(
                $"Slot {i + 1}: " +
                $"{slot.ItemId} x{slot.Amount} | " +
                $"{(ItemRarity)slot.Rarity} | " +
                $"+{slot.UpgradeLevel}"
            );
        }
    }
}