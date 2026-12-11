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

    // ==============================
    // EQUIPMENT VALIDATION
    // ==============================

    public static bool IsEquipment(ItemData data)
    {
        return data != null &&
            (data.itemType == ItemType.Weapon ||
             data.itemType == ItemType.Armor ||
             data.itemType == ItemType.Accessory);
    }

    // ==============================
    // INSTANCE ID VALIDATION
    // ==============================

    public static bool IsValidInstanceId(string id)
    {
        return Guid.TryParseExact(
            id,
            "D",
            out Guid guid
        ) && guid != Guid.Empty;
    }

    // ==============================
    // CREATE INSTANCE
    // ==============================

    public static ItemInstance Create(ItemData data)
    {
        if (data == null ||
            !ItemDatabase.IsValidItemId(data.itemId) ||
            !Enum.IsDefined(typeof(ItemType), data.itemType) ||
            !Enum.IsDefined(typeof(ItemRarity), data.rarity))
            return null;

        ItemInstance instance = new ItemInstance
        {
            instanceId = Guid.NewGuid().ToString("D"),
            itemId = data.itemId,
            upgradeLevel = 0
        };

        if (IsEquipment(data))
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

    // ==============================
    // GET ITEM DATA
    // ==============================

    public ItemData GetData(ItemDatabase database)
    {
        return database == null
            ? null
            : database.GetItem(itemId);
    }

    // ==============================
    // VALIDATION
    // ==============================

    public bool IsValid(ItemDatabase database)
    {
        if (database == null ||
            !IsValidInstanceId(instanceId) ||
            !ItemDatabase.IsValidItemId(itemId))
            return false;

        ItemData data = GetData(database);

        if (data == null)
            return false;

        if (!Enum.IsDefined(
            typeof(ItemType),
            data.itemType))
            return false;

        if (!Enum.IsDefined(
            typeof(ItemRarity),
            data.rarity))
            return false;

        if (!Enum.IsDefined(
            typeof(ItemRarity),
            rarity))
            return false;

        if (upgradeLevel < 0 ||
            upgradeLevel > MaxUpgradeLevel)
            return false;

        if (!IsEquipment(data))
        {
            if (upgradeLevel != 0 ||
                rarity != data.rarity)
                return false;
        }

        return true;
    }

    // ==============================
    // UPGRADE
    // ==============================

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

    // ==============================
    // RARITY MULTIPLIER
    // ==============================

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

    // ==============================
    // UPGRADE MULTIPLIER
    // ==============================

    public float GetUpgradeMultiplier()
    {
        return 1f +
            Mathf.Clamp(
                upgradeLevel,
                0,
                MaxUpgradeLevel
            ) * 0.1f;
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

    // ==============================
    // DISPLAY NAME
    // ==============================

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