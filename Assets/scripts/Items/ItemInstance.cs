using System;
using UnityEngine;

[Serializable]
public class ItemInstance
{
    public const int MaxUpgradeLevel = 10;
    public const int MaxQualityLevel = 3;

    public string instanceId;
    public string itemId;

    public ItemRarity rarity;

    [Range(0, MaxUpgradeLevel)]
    public int upgradeLevel;

    public ItemQuality quality = ItemQuality.Normal;

    public static bool IsEquipment(ItemData data)
    {
        return data != null &&
            (data.itemType == ItemType.Weapon ||
             data.itemType == ItemType.Armor ||
             data.itemType == ItemType.Accessory ||
             data.itemType == ItemType.Tool);
    }

    public static bool IsValidQuality(ItemQuality quality)
    {
        return Enum.IsDefined(
            typeof(ItemQuality),
            quality
        );
    }

    public static bool SupportsQuality(ItemData data)
    {
        return data != null && data.SupportsQuality;
    }

    public int GetQualityLevel()
    {
        return (int)quality;
    }

    public static bool IsValidInstanceId(string id)
    {
        return Guid.TryParseExact(
            id,
            "D",
            out Guid guid
        ) && guid != Guid.Empty;
    }

    public static ItemInstance Create(ItemData data)
    {
        return Create(data, ItemQuality.Normal);
    }

    public static ItemInstance Create(
        ItemData data,
        ItemQuality quality)
    {
        if (data == null ||
            !ItemDatabase.IsValidItemId(data.itemId) ||
            !Enum.IsDefined(typeof(ItemType), data.itemType) ||
            !Enum.IsDefined(typeof(ItemRarity), data.rarity) ||
            !Enum.IsDefined(typeof(ItemTier), data.tier) ||
            !IsValidQuality(quality))
            return null;

        if (!SupportsQuality(data) &&
            quality != ItemQuality.Normal)
            return null;

        if (data.itemType == ItemType.Tool &&
            (!(data is ToolData tool) ||
             !tool.IsValidTool()))
            return null;

        ItemInstance instance = new ItemInstance
        {
            instanceId = Guid.NewGuid().ToString("D"),
            itemId = data.itemId,
            upgradeLevel = 0,
            quality = quality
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

    public ItemData GetData(ItemDatabase database)
    {
        return database == null
            ? null
            : database.GetItem(itemId);
    }

    public ItemTier GetTier(ItemDatabase database)
    {
        ItemData data = GetData(database);

        return data != null
            ? data.tier
            : ItemTier.None;
    }

    public int GetTierLevel(ItemDatabase database)
    {
        return (int)GetTier(database);
    }

    public bool IsValid(ItemDatabase database)
    {
        if (database == null ||
            !IsValidInstanceId(instanceId) ||
            !ItemDatabase.IsValidItemId(itemId))
            return false;

        ItemData data = GetData(database);

        if (data == null)
            return false;

        if (!Enum.IsDefined(typeof(ItemType), data.itemType) ||
            !Enum.IsDefined(typeof(ItemRarity), data.rarity) ||
            !Enum.IsDefined(typeof(ItemRarity), rarity) ||
            !Enum.IsDefined(typeof(ItemTier), data.tier))
            return false;

        if (!IsValidQuality(quality))
            return false;

        if (!SupportsQuality(data) &&
            quality != ItemQuality.Normal)
            return false;

        if (upgradeLevel < 0 ||
            upgradeLevel > MaxUpgradeLevel)
            return false;

        if (data.itemType == ItemType.Tool &&
            (!(data is ToolData tool) ||
             !tool.IsValidTool()))
            return false;

        if (!IsEquipment(data))
        {
            if (upgradeLevel != 0 ||
                rarity != data.rarity)
                return false;
        }

        return true;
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

    public string GetDisplayName(ItemDatabase database)
    {
        ItemData data = GetData(database);

        if (data == null)
            return itemId;

        if (SupportsQuality(data))
        {
            return data.itemName +
                (quality != ItemQuality.Normal
                    ? " +" + (int)quality
                    : "");
        }

        return data.itemName +
            (upgradeLevel > 0
                ? " +" + upgradeLevel
                : "");
    }
}