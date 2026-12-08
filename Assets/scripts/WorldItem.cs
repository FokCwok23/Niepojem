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

    public bool Initialize(ItemStack stack)
    {
        if (IsSpawned)
            return false;

        WorldItemData data = new WorldItemData(stack);

        if (!data.IsValid(database))
            return false;

        if (System.Text.Encoding.UTF8.GetByteCount(
            stack.item.itemId) > 125)
            return false;

        worldItemData = data;

        return true;
    }

    public override void OnNetworkSpawn()
    {
        ItemId.OnValueChanged += OnItemChanged;

        if (IsServer && worldItemData != null)
        {
            ItemStack stack = worldItemData.stack;

            ItemId.Value = new FixedString128Bytes(
                stack.item.itemId);

            Amount.Value = stack.amount;
            Rarity.Value = (int)stack.item.rarity;
            UpgradeLevel.Value = stack.item.upgradeLevel;
        }

        RefreshVisual();
    }

    public override void OnNetworkDespawn()
    {
        ItemId.OnValueChanged -= OnItemChanged;
        base.OnNetworkDespawn();
    }

    private void OnItemChanged(
        FixedString128Bytes previous,
        FixedString128Bytes current)
    {
        RefreshVisual();
    }

    private void RefreshVisual()
    {
        if (spriteRenderer == null)
        {
            spriteRenderer =
                GetComponentInChildren<SpriteRenderer>(true);
        }

        if (spriteRenderer == null)
        {
            Debug.LogError("[WorldItem] Missing SpriteRenderer!");
            return;
        }

        if (database == null)
        {
            Debug.LogError("[WorldItem] Missing ItemDatabase!");
            return;
        }

        ItemData data = database.GetItem(
            ItemId.Value.ToString());

        spriteRenderer.sprite =
            data != null && data.icon != null
                ? data.icon
                : fallbackSprite;

        spriteRenderer.enabled = true;

        Debug.Log(
            $"[WorldItem] Client: {NetworkManager.LocalClientId} " +
            $"ID: {ItemId.Value} " +
            $"Sprite: {spriteRenderer.sprite != null}"
        );
    }

    public ItemStack GetStack()
    {
        if (!IsServer)
            return null;

        return worldItemData?.stack;
    }
}