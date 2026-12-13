using UnityEngine;
using Unity.Netcode;
using Unity.Collections;

public class WorldItem : NetworkBehaviour
{
    [Header("References")]
    [SerializeField] private ItemDatabase database;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Sprite fallbackSprite;

    public NetworkVariable<FixedString128Bytes> ItemId = new();
    public NetworkVariable<int> Amount = new();
    public NetworkVariable<int> Rarity = new();
    public NetworkVariable<int> UpgradeLevel = new();

    private WorldItemData worldItemData;

    // Pickup protection - server only

    private bool hasPickupProtection;
    private ulong protectedClientId;
    private float protectionEndTime;

    private bool pickupInProgress;
    private ulong pickupClientId;

    public bool IsReservedBy(ulong clientId) =>
        IsServer && IsSpawned && pickupInProgress && pickupClientId == clientId;

    // ==============================
    // INITIALIZATION
    // ==============================

    public bool Initialize(ItemStack stack)
    {
        if (IsSpawned)
            return false;

        WorldItemData data =
            new WorldItemData(stack);

        if (!data.IsValid(database))
            return false;

        if (System.Text.Encoding.UTF8.GetByteCount(
            stack.item.itemId) > 125)
            return false;

        // Create independent world item data.

        ItemInstance clonedItem = new ItemInstance
        {
            instanceId = stack.item.instanceId,
            itemId = stack.item.itemId,
            rarity = stack.item.rarity,
            upgradeLevel = stack.item.upgradeLevel
        };

        ItemStack clonedStack = new ItemStack(
            clonedItem,
            stack.amount
        );

        worldItemData =
            new WorldItemData(clonedStack);

        return true;
    }

    // ==============================
    // PICKUP PROTECTION
    // ==============================

    public void SetPickupProtection(
        ulong clientId,
        float duration)
    {
        if (IsSpawned)
            return;

        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null || !manager.IsServer)
            return;

        hasPickupProtection = duration > 0f;

        protectedClientId = clientId;

        protectionEndTime =
            Time.unscaledTime + Mathf.Max(0f, duration);
    }

    public bool CanBePickedUpBy(ulong clientId)
    {
        if (!IsServer ||
            !IsSpawned ||
            pickupInProgress ||
            worldItemData == null ||
            worldItemData.stack == null ||
            worldItemData.stack.amount <= 0)
            return false;

        if (!hasPickupProtection)
            return true;

        if (Time.unscaledTime >= protectionEndTime)
        {
            hasPickupProtection = false;
            return true;
        }

        return clientId != protectedClientId;
    }

    public bool TryBeginPickup(ulong clientId)
    {
        if (!CanBePickedUpBy(clientId))
            return false;

        pickupClientId = clientId;
        pickupInProgress = true;

        return true;
    }

    public void CancelPickup()
    {
        if (!IsServer)
            return;

        pickupInProgress = false;
    }

    // ==============================
    // COMPLETE PICKUP
    // ==============================

    public bool CompletePickup(int pickedAmount)
    {
        if (!IsServer ||
            !IsSpawned ||
            !pickupInProgress ||
            worldItemData == null ||
            worldItemData.stack == null)
            return false;

        ItemStack stack = worldItemData.stack;

        if (pickedAmount <= 0 ||
            pickedAmount > stack.amount)
            return false;

        // Remove picked items from the world stack.

        stack.amount -= pickedAmount;

        // Entire stack was picked up.

        if (stack.amount == 0)
        {
            Amount.Value = 0;

            NetworkObject.Despawn(true);

            return true;
        }

        // Partial pickup - synchronize remaining amount.

        Amount.Value = stack.amount;

        pickupInProgress = false;

        return true;
    }

    // ==============================
    // NETWORK SPAWN
    // ==============================

    public override void OnNetworkSpawn()
    {
        ItemId.OnValueChanged += OnItemChanged;

        if (IsServer && worldItemData != null)
        {
            ItemStack stack = worldItemData.stack;

            ItemId.Value = new FixedString128Bytes(
                stack.item.itemId
            );

            Amount.Value = stack.amount;

            Rarity.Value = (int)stack.item.rarity;

            UpgradeLevel.Value =
                stack.item.upgradeLevel;
        }

        RefreshVisual();
    }

    public override void OnNetworkDespawn()
    {
        ItemId.OnValueChanged -= OnItemChanged;

        pickupInProgress = false;
        hasPickupProtection = false;

        base.OnNetworkDespawn();
    }

    private void OnItemChanged(
        FixedString128Bytes previous,
        FixedString128Bytes current)
    {
        RefreshVisual();
    }

    // ==============================
    // VISUAL
    // ==============================

    private void RefreshVisual()
    {
        if (spriteRenderer == null)
        {
            spriteRenderer =
                GetComponentInChildren<SpriteRenderer>(true);
        }

        if (spriteRenderer == null)
        {
            Debug.LogError(
                "[WorldItem] Missing SpriteRenderer!"
            );

            return;
        }

        if (database == null)
        {
            Debug.LogError(
                "[WorldItem] Missing ItemDatabase!"
            );

            return;
        }

        ItemData data = database.GetItem(
            ItemId.Value.ToString()
        );

        spriteRenderer.sprite =
            data != null && data.icon != null
                ? data.icon
                : fallbackSprite;

        spriteRenderer.enabled = true;
    }

    // ==============================
    // ITEM DATA
    // ==============================

    public ItemStack GetStack()
{
    if (!IsServer ||
        !IsSpawned ||
        worldItemData == null ||
        worldItemData.stack == null)
        return null;

    ItemStack source = worldItemData.stack;

    if (!source.IsValid(database))
        return null;

    ItemInstance clonedItem = new ItemInstance
    {
        instanceId = source.item.instanceId,
        itemId = source.item.itemId,
        rarity = source.item.rarity,
        upgradeLevel = source.item.upgradeLevel
    };

    return new ItemStack(
        clonedItem,
        source.amount
    );
}
}