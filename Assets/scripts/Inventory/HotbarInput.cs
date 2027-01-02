using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;

public class HotbarInput : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private ItemDatabase database;

    private PlayerInventory playerInventory;
    private PlayerStats playerStats;
    private PlayerCombat2D combat;

    private static readonly Key[] hotbarKeys =
    {
        Key.Digit1,
        Key.Digit2,
        Key.Digit3,
        Key.Digit4,
        Key.Digit5,
        Key.Digit6
    };

    // ==============================
    // UPDATE
    // ==============================

    private void Update()
    {
        FindLocalPlayer();

        if (!CanUseHotbar())
            return;

        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
            return;

        for (int i = 0; i < hotbarKeys.Length; i++)
        {
            if (keyboard[hotbarKeys[i]].wasPressedThisFrame)
            {
                TryUseSlot(i);
            }
        }
    }

    // ==============================
    // LOCAL PLAYER
    // ==============================

    private void FindLocalPlayer()
    {
        NetworkManager manager =
            NetworkManager.Singleton;

        PlayerInventory foundInventory = null;

        if (manager != null &&
            manager.IsListening &&
            manager.IsClient)
        {
            NetworkObject player =
                manager.LocalClient?.PlayerObject;

            if (player != null &&
                player.IsSpawned &&
                player.IsOwner)
            {
                foundInventory =
                    player.GetComponent<PlayerInventory>();

                if (foundInventory != null &&
                    !foundInventory.IsSpawned)
                {
                    foundInventory = null;
                }
            }
        }

        if (foundInventory == playerInventory)
            return;

        playerInventory = foundInventory;

        playerStats = playerInventory != null
            ? playerInventory.GetComponent<PlayerStats>()
            : null;
        combat = playerInventory != null
            ? playerInventory.GetComponent<PlayerCombat2D>()
            : null;
    }

    // ==============================
    // VALIDATION
    // ==============================

    private bool CanUseHotbar()
    {
        if (database == null)
            return false;

        if (playerInventory == null ||
            !playerInventory.IsSpawned ||
            !playerInventory.IsOwner)
            return false;

        if (playerStats == null ||
            !playerStats.IsInitialized.Value ||
            !playerStats.IsAlive)
            return false;

        // The six keys belong exclusively to the skill bar in Combat Mode.
        if (combat != null && (combat.IsCombatModeActive || combat.IsHotbarModeTransitioning))
            return false;

        if (PauseMenu.IsPaused || !Application.isFocused)
            return false;

        if (InventoryDragManager.Instance != null &&
            InventoryDragManager.Instance.IsDragging)
            return false;

        if (SplitStackUI.Instance != null &&
            SplitStackUI.Instance.IsOpen)
            return false;

        return true;
    }

    // ==============================
    // USE HOTBAR SLOT
    // ==============================

    public bool TryUseSlot(int localIndex)
    {
        if (!CanUseHotbar())
            return false;

        if (localIndex < 0 ||
            localIndex >= InventoryData.HotbarCapacity)
            return false;

        int globalIndex =
            playerInventory.GetSyncedHotbarIndex(
                localIndex
            );

        if (globalIndex == -1)
            return false;

        InventorySlotNetworkData slot =
            playerInventory.GetSyncedSlot(globalIndex);

        if (slot.IsEmpty)
            return false;

        ItemData data = database.GetItem(
            slot.ItemId.ToString()
        );

        if (data == null)
            return false;

        switch (data.itemType)
        {
            case ItemType.Consumable:

                if (!(data is ConsumableData))
                    return false;

                playerInventory.RequestUseConsumableRpc(
                    globalIndex,
                    slot
                );

                return true;

            default:

                // Item has no supported use action.

                return false;
        }
    }
}