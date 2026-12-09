using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;
using TMPro;

public class InventoryUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject inventoryPanel;
    [SerializeField] private Transform backpackContent;
    [SerializeField] private InventorySlotUI slotPrefab;
    [SerializeField] private TMP_Text capacityText;
    [SerializeField] private ItemDatabase database;

    private PlayerInventory playerInventory;

    private readonly List<InventorySlotUI> slots =
        new List<InventorySlotUI>();

    public bool IsOpen =>
        inventoryPanel != null &&
        inventoryPanel.activeSelf;

    private void Start()
    {
        CloseInventory();
    }

    private void Update()
    {
        FindLocalInventory();

        if (Keyboard.current == null)
            return;

        if (Keyboard.current.tabKey.wasPressedThisFrame)
        {
            ToggleInventory();
        }
    }

    // ==============================
    // LOCAL PLAYER INVENTORY
    // ==============================

    private void FindLocalInventory()
    {
        NetworkManager manager = NetworkManager.Singleton;

        PlayerInventory currentInventory = null;

        if (manager != null &&
            manager.IsListening &&
            manager.IsClient)
        {
            NetworkObject player =
                manager.LocalClient?.PlayerObject;

            if (player != null && player.IsSpawned)
            {
                currentInventory =
                    player.GetComponent<PlayerInventory>();
            }
        }

        if (playerInventory == currentInventory)
            return;

        UnbindInventory();

        playerInventory = currentInventory;

        if (playerInventory == null)
        {
            ClearSlots();
            CloseInventory();
            return;
        }

        playerInventory.NetworkSlots.OnListChanged +=
            OnInventoryChanged;

        if (IsOpen)
            RefreshInventory();
    }

    private void UnbindInventory()
    {
        if (playerInventory != null &&
            playerInventory.NetworkSlots != null)
        {
            playerInventory.NetworkSlots.OnListChanged -=
                OnInventoryChanged;
        }

        playerInventory = null;
    }

    // ==============================
    // OPEN & CLOSE
    // ==============================

    public void ToggleInventory()
    {
        if (IsOpen)
            CloseInventory();
        else
            OpenInventory();
    }

    public void OpenInventory()
    {
        if (inventoryPanel == null)
            return;

        if (PauseMenu.IsPaused)
            return;

        FindLocalInventory();

        if (playerInventory == null)
            return;

        PlayerStats stats =
            playerInventory.GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive)
            return;

        inventoryPanel.SetActive(true);

        RefreshInventory();
    }

    public void CloseInventory()
    {
        if (inventoryPanel != null)
            inventoryPanel.SetActive(false);
    }

    // ==============================
    // GENERATE SLOTS
    // ==============================

    private void GenerateSlots(int capacity)
    {
        if (slotPrefab == null || backpackContent == null)
            return;

        while (slots.Count > capacity)
        {
            int lastIndex = slots.Count - 1;

            InventorySlotUI slot = slots[lastIndex];

            slots.RemoveAt(lastIndex);

            slot.gameObject.SetActive(false);

            Destroy(slot.gameObject);
        }

        while (slots.Count < capacity)
        {
            int index = slots.Count;

            InventorySlotUI newSlot = Instantiate(
                slotPrefab,
                backpackContent
            );

            newSlot.gameObject.name =
                $"InventorySlot_{index + 1:00}";

            newSlot.Initialize(index);

            slots.Add(newSlot);
        }
    }

    // ==============================
    // REFRESH INVENTORY
    // ==============================

    public void RefreshInventory()
    {
        if (playerInventory == null)
            return;

        int capacity =
            playerInventory.GetSyncedCapacity();

        GenerateSlots(capacity);

        for (int i = 0; i < slots.Count; i++)
        {
            InventorySlotNetworkData data =
                playerInventory.GetSyncedSlot(i);

            slots[i].Refresh(data, database);
        }

        RefreshCapacity();
    }

    // ==============================
    // NETWORK EVENTS
    // ==============================

    private void OnInventoryChanged(
        NetworkListEvent<InventorySlotNetworkData> change)
    {
        if (!IsOpen || playerInventory == null)
            return;

        if (change.Type ==
            NetworkListEvent<InventorySlotNetworkData>
                .EventType.Value &&
            change.Index >= 0 &&
            change.Index < slots.Count)
        {
            slots[change.Index].Refresh(
                playerInventory.GetSyncedSlot(change.Index),
                database
            );

            RefreshCapacity();
        }
        else
        {
            RefreshInventory();
        }
    }

    // ==============================
    // CAPACITY COUNTER
    // ==============================

    private void RefreshCapacity()
    {
        if (capacityText == null ||
            playerInventory == null)
            return;

        int used =
            playerInventory.GetSyncedUsedSlots();

        int capacity =
            playerInventory.GetSyncedCapacity();

        capacityText.text = $"{used}/{capacity}";

        capacityText.color =
            capacity > 0 && used >= capacity
                ? new Color32(235, 75, 75, 255)
                : Color.white;
    }

    // ==============================
    // CLEANUP
    // ==============================

    private void ClearSlots()
    {
        foreach (InventorySlotUI slot in slots)
        {
            if (slot != null)
            {
                slot.gameObject.SetActive(false);
                Destroy(slot.gameObject);
            }
        }

        slots.Clear();

        if (capacityText != null)
        {
            capacityText.text = "0/0";
            capacityText.color = Color.white;
        }
    }

    private void OnDestroy()
    {
        UnbindInventory();
    }
}