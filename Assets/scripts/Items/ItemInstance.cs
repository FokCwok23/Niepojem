using System;
using UnityEngine;

[Serializable]
public class ItemInstance
{
    public const int MaxUpgradeLevel = 10;

    public string instanceId;
    public string itemId;
    public ItemRarity rarity;

    [Range(0, MaxUpgradeLevel)]
    public int upgradeLevel;

    public static bool IsEquipment(ItemData data)
    {
        return data != null &&
            (data.itemType == ItemType.Weapon ||
             data.itemType == ItemType.Armor ||
             data.itemType == ItemType.Accessory);
    }

    public static ItemInstance Create(ItemData data)
{
    if (data == null || string.IsNullOrWhiteSpace(data.itemId))
        return null;

    bool isEquipment =
        data.itemType == ItemType.Weapon ||
        data.itemType == ItemType.Armor ||
        data.itemType == ItemType.Accessory;

    ItemInstance instance = new ItemInstance();

    instance.instanceId = System.Guid.NewGuid().ToString();
    instance.itemId = data.itemId;
    instance.upgradeLevel = 0;

    if (isEquipment)
    {
        instance.rarity =
            (ItemRarity)UnityEngine.Random.Range(0, 5);
    }
    else
    {
        instance.rarity = data.rarity;
    }

    return instance;
}

    public ItemData GetData(ItemDatabase database)
    {
        return database == null
            ? null
            : database.GetItem(itemId);
    }

    public bool IsValid(ItemDatabase database)
    {
        ItemData data = GetData(database);

        return data != null &&
            Guid.TryParseExact(instanceId, "D", out _) &&
            Enum.IsDefined(typeof(ItemRarity), rarity) &&
            upgradeLevel >= 0 &&
            upgradeLevel <= MaxUpgradeLevel &&
            (IsEquipment(data) ||
             (upgradeLevel == 0 && rarity == data.rarity));
    }

    public bool CanUpgrade(ItemDatabase database)
    {
        return IsValid(database) &&
            IsEquipment(GetData(database)) &&
            upgradeLevel < MaxUpgradeLevel;
    }

    public bool TryUpgrade(ItemDatabase database)
    {
        if (!CanUpgrade(database))
            return false;

        upgradeLevel++;
        return true;
    }

    public float GetRarityMultiplier()
    {
        switch (rarity)
        {
            case ItemRarity.Common:
                return 1f;

            case ItemRarity.Uncommon:
                return 1.25f;

            case ItemRarity.Rare:
                return 1.5f;

            case ItemRarity.Epic:
                return 1.75f;

            case ItemRarity.Legendary:
                return 2f;

            default:
                return 1f;
        }
    }

    public float GetUpgradeMultiplier()
    {
        return 1f +
            Mathf.Clamp(upgradeLevel, 0, MaxUpgradeLevel)
            * 0.1f;
    }

    public float GetTotalMultiplier()
    {
        return GetRarityMultiplier() *
            GetUpgradeMultiplier();
    }

    public float CalculateStat(float baseStat)
    {
        return baseStat * GetTotalMultiplier();
    }

    public string GetDisplayName(ItemDatabase database)
    {
        ItemData data = GetData(database);

        if (data == null)
            return itemId;

        return data.itemName +
            (upgradeLevel > 0
                ? " +" + upgradeLevel
                : "");
    }
}