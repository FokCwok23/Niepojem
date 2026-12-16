using UnityEngine;

[CreateAssetMenu(
    fileName = "NewItem",
    menuName = "Items/Item")]
public class ItemData : ScriptableObject
{
    [Header("Identity")]
    public string itemId;
    public string itemName;

    [TextArea(3, 5)]
    public string description;

    public Sprite icon;

    [Header("Classification")]
    public ItemType itemType;
    public ItemRarity rarity;

    [Header("Tier")]
    public ItemTier tier = ItemTier.None;

    [Header("Quality")]
    public bool supportsQuality = false;

    [Header("Inventory")]
    public bool stackable;

    [Min(1)]
    public int maxStackSize = 1;

    public int StackLimit =>
        stackable
            ? Mathf.Max(1, maxStackSize)
            : 1;

    [Header("Requirements and Value")]
    [Min(1)]
    public int requiredLevel = 1;

    [Min(0)]
    public int sellPrice;

    public bool HasTier =>
        tier >= ItemTier.T1 &&
        tier <= ItemTier.T6;

    public int TierLevel => (int)tier;

    public bool SupportsQuality =>
        supportsQuality &&
        (itemType == ItemType.Material ||
         itemType == ItemType.Essence);

    protected virtual void OnValidate()
    {
        maxStackSize = stackable
            ? Mathf.Max(1, maxStackSize)
            : 1;

        requiredLevel = Mathf.Max(
            1,
            requiredLevel
        );

        sellPrice = Mathf.Max(
            0,
            sellPrice
        );

        if (!System.Enum.IsDefined(
            typeof(ItemTier),
            tier))
        {
            tier = ItemTier.None;
        }

        if (itemType != ItemType.Material &&
            itemType != ItemType.Essence)
        {
            supportsQuality = false;
        }
    }
}