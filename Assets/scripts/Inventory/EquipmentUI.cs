using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public class EquipmentUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private InventoryUI inventoryUI;
    [SerializeField] private ItemDatabase database;
    [SerializeField] private EquipmentSlotUI slotPrefab;
    [SerializeField] private RectTransform slotContainer;

    [Header("Slot Size")]
    [SerializeField] private Vector2 slotSize =
        new Vector2(64, 64);

    [Header("Armor Positions")]
    [SerializeField] private Vector2 helmetPosition =
        new Vector2(-100, 80);

    [SerializeField] private Vector2 chestplatePosition =
        new Vector2(-100, 0);

    [SerializeField] private Vector2 leggingsPosition =
        new Vector2(-100, -80);

    [Header("Accessory Positions")]
    [SerializeField] private Vector2 necklacePosition =
        new Vector2(100, 80);

    [SerializeField] private Vector2 ring1Position =
        new Vector2(100, 0);

    [SerializeField] private Vector2 ring2Position =
        new Vector2(100, -80);

    [Header("Weapon Position")]
    [SerializeField] private Vector2 weaponPosition =
        new Vector2(0, -160);

    [Header("Tool Positions")]
    [SerializeField] private Vector2 pickaxePosition =
        new Vector2(-80, -250);

    [SerializeField] private Vector2 axePosition =
        new Vector2(0, -250);

    [SerializeField] private Vector2 sicklePosition =
        new Vector2(80, -250);

    private PlayerEquipment playerEquipment;
    private PlayerInventory playerInventory;

    private readonly Dictionary<EquipmentSlot, EquipmentSlotUI>
        registeredSlots = new();

    public PlayerEquipment PlayerEquipment => playerEquipment;
    public PlayerInventory PlayerInventory => playerInventory;
    public ItemDatabase Database => database;

    public bool CanInteract =>
        isActiveAndEnabled &&
        inventoryUI != null &&
        inventoryUI.CanInteract &&
        playerEquipment != null &&
        playerEquipment.IsSpawned &&
        playerEquipment.IsOwner &&
        playerEquipment.IsEquipmentInitialized.Value &&
        playerInventory != null &&
        playerInventory.IsSpawned &&
        playerInventory.IsInventoryLoaded.Value &&
        database != null;

    private void Awake()
    {
        if (inventoryUI == null)
            inventoryUI = GetComponentInParent<InventoryUI>();

        if (slotContainer == null)
            slotContainer = transform as RectTransform;

        GenerateSlots();
    }

    private void GenerateSlots()
    {
        if (slotPrefab == null || slotContainer == null)
        {
            Debug.LogError(
                "[EquipmentUI] Missing prefab or container!"
            );

            return;
        }

        if (registeredSlots.Count > 0)
            return;

        foreach (EquipmentSlot slot
                 in global::PlayerEquipment.GetAllSlots())
        {
            EquipmentSlotUI instance = Instantiate(
                slotPrefab,
                slotContainer
            );

            instance.name = slot + "Slot";

            RectTransform rect =
                instance.GetComponent<RectTransform>();

            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);

            rect.sizeDelta = slotSize;
            rect.anchoredPosition = GetSlotPosition(slot);
            rect.localScale = Vector3.one;

            instance.Initialize(this, slot);

            registeredSlots.Add(slot, instance);

            instance.gameObject.SetActive(true);
        }
    }

    private Vector2 GetSlotPosition(EquipmentSlot slot)
    {
        switch (slot)
        {
            case EquipmentSlot.Helmet:
                return helmetPosition;

            case EquipmentSlot.Chestplate:
                return chestplatePosition;

            case EquipmentSlot.Leggings:
                return leggingsPosition;

            case EquipmentSlot.Necklace:
                return necklacePosition;

            case EquipmentSlot.Ring1:
                return ring1Position;

            case EquipmentSlot.Ring2:
                return ring2Position;

            case EquipmentSlot.Weapon:
                return weaponPosition;

            case EquipmentSlot.Pickaxe:
                return pickaxePosition;

            case EquipmentSlot.Axe:
                return axePosition;

            case EquipmentSlot.Sickle:
                return sicklePosition;

            default:
                return Vector2.zero;
        }
    }

    private void OnEnable()
    {
        FindLocalPlayer();
        RefreshEquipment();
    }

    private void Update()
    {
        FindLocalPlayer();
    }

    private void FindLocalPlayer()
    {
        NetworkManager manager = NetworkManager.Singleton;

        PlayerEquipment currentEquipment = null;
        PlayerInventory currentInventory = null;

        if (manager != null &&
            manager.IsListening &&
            manager.IsClient)
        {
            NetworkObject player =
                manager.LocalClient?.PlayerObject;

            if (player != null && player.IsSpawned)
            {
                currentEquipment =
                    player.GetComponent<PlayerEquipment>();

                currentInventory =
                    player.GetComponent<PlayerInventory>();

                if (currentEquipment != null &&
                    (!currentEquipment.IsSpawned ||
                     !currentEquipment.IsOwner))
                {
                    currentEquipment = null;
                }
            }
        }

        if (playerEquipment == currentEquipment &&
            playerInventory == currentInventory)
            return;

        UnbindPlayer();

        playerEquipment = currentEquipment;
        playerInventory = currentInventory;

        if (playerEquipment != null)
        {
            playerEquipment.OnEquipmentChanged +=
                RefreshEquipment;

            playerEquipment.IsEquipmentInitialized.OnValueChanged +=
                OnEquipmentInitialized;
        }

        RefreshEquipment();
    }

    private void OnEquipmentInitialized(
        bool previous,
        bool current)
    {
        RefreshEquipment();
    }

    public EquipmentSlotUI GetSlot(EquipmentSlot slot)
    {
        registeredSlots.TryGetValue(
            slot,
            out EquipmentSlotUI result
        );

        return result;
    }

    public bool IsValidEquipmentSlot(EquipmentSlotUI slot)
    {
        return slot != null &&
               slot.isActiveAndEnabled &&
               GetSlot(slot.SlotType) == slot;
    }

    public void RefreshEquipment()
    {
        foreach (var entry in registeredSlots)
        {
            InventorySlotNetworkData data = default;

            if (playerEquipment != null &&
                playerEquipment.IsSpawned &&
                playerEquipment.IsEquipmentInitialized.Value)
            {
                data = playerEquipment.GetSyncedSlot(
                    entry.Key
                );
            }

            entry.Value.Refresh(data, database);
        }
    }

    public bool TryAutoEquip(InventorySlotUI source)
    {
        if (!CanInteract ||
            source == null ||
            source.IsEmpty ||
            !inventoryUI.IsValidStorageSlot(source))
            return false;

        InventorySlotNetworkData data =
            playerInventory.GetSyncedSlot(
                source.SlotIndex
            );

        if (!data.Equals(source.SlotData))
            return false;

        ItemData item = database.GetItem(
            data.ItemId.ToString()
        );

        if (item == null ||
            !ItemInstance.IsEquipment(item) ||
            data.Amount != 1)
            return false;

        if (EquipmentSlotValidator
            .GetCompatibleSlots(item).Length == 0)
            return false;

        playerEquipment.RequestAutoEquipItemRpc(
            source.SlotIndex,
            data
        );

        return true;
    }

    public bool TryAutoUnequip(EquipmentSlotUI source)
    {
        if (!CanInteract ||
            !IsValidEquipmentSlot(source) ||
            source.IsEmpty)
            return false;

        InventorySlotNetworkData data =
            playerEquipment.GetSyncedSlot(
                source.SlotType
            );

        if (!data.Equals(source.SlotData))
            return false;

        playerEquipment.RequestAutoUnequipItemRpc(
            source.SlotType,
            data
        );

        return true;
    }

    public bool TryTransfer(
        InventorySlotUI storageSlot,
        EquipmentSlotUI equipmentSlot)
    {
        if (!CanInteract ||
            !inventoryUI.IsValidStorageSlot(storageSlot) ||
            !IsValidEquipmentSlot(equipmentSlot))
            return false;

        InventorySlotNetworkData storageData =
            playerInventory.GetSyncedSlot(
                storageSlot.SlotIndex
            );

        InventorySlotNetworkData equipmentData =
            playerEquipment.GetSyncedSlot(
                equipmentSlot.SlotType
            );

        if (!storageData.Equals(storageSlot.SlotData) ||
            !equipmentData.Equals(equipmentSlot.SlotData))
            return false;

        if (storageData.IsEmpty && equipmentData.IsEmpty)
            return false;

        if (!storageData.IsEmpty)
        {
            ItemData item = database.GetItem(
                storageData.ItemId.ToString()
            );

            if (storageData.Amount != 1 ||
                !EquipmentSlotValidator.CanEquip(
                    item,
                    equipmentSlot.SlotType))
                return false;
        }

        playerEquipment.RequestTransferItemRpc(
            storageSlot.SlotIndex,
            equipmentSlot.SlotType,
            storageData,
            equipmentData
        );

        return true;
    }

    public bool TrySwap(
        EquipmentSlotUI first,
        EquipmentSlotUI second)
    {
        if (!CanInteract ||
            first == second ||
            !IsValidEquipmentSlot(first) ||
            !IsValidEquipmentSlot(second))
            return false;

        InventorySlotNetworkData firstData =
            playerEquipment.GetSyncedSlot(
                first.SlotType
            );

        InventorySlotNetworkData secondData =
            playerEquipment.GetSyncedSlot(
                second.SlotType
            );

        if (!firstData.Equals(first.SlotData) ||
            !secondData.Equals(second.SlotData))
            return false;

        if (firstData.IsEmpty && secondData.IsEmpty)
            return false;

        if (!firstData.IsEmpty &&
            !EquipmentSlotValidator.CanEquip(
                database.GetItem(
                    firstData.ItemId.ToString()
                ),
                second.SlotType))
            return false;

        if (!secondData.IsEmpty &&
            !EquipmentSlotValidator.CanEquip(
                database.GetItem(
                    secondData.ItemId.ToString()
                ),
                first.SlotType))
            return false;

        playerEquipment.RequestSwapEquipmentSlotsRpc(
            first.SlotType,
            second.SlotType,
            firstData,
            secondData
        );

        return true;
    }

    private void UnbindPlayer()
    {
        if (playerEquipment != null)
        {
            playerEquipment.OnEquipmentChanged -=
                RefreshEquipment;

            playerEquipment.IsEquipmentInitialized.OnValueChanged -=
                OnEquipmentInitialized;
        }

        playerEquipment = null;
        playerInventory = null;
    }

    private void OnDisable()
    {
        UnbindPlayer();

        if (ItemTooltipUI.Instance != null)
            ItemTooltipUI.Instance.Hide();

        RefreshEquipment();
    }

    private void OnDestroy()
    {
        UnbindPlayer();
    }
}