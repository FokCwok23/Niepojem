using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

[CreateAssetMenu(
    fileName = "ItemDatabase",
    menuName = "Items/Database")]
public class ItemDatabase : ScriptableObject
{
    [SerializeField]
    private ItemData[] items = Array.Empty<ItemData>();

    public IReadOnlyList<ItemData> Items => items;

    // ==============================
    // ITEM ID VALIDATION
    // ==============================

    public static bool IsValidItemId(string itemId)
    {
        return !string.IsNullOrWhiteSpace(itemId) &&
            itemId == itemId.Trim() &&
            Encoding.UTF8.GetByteCount(itemId) <= 125 &&
            !ContainsControlCharacters(itemId);
    }

    private static bool ContainsControlCharacters(string value)
    {
        foreach (char character in value)
        {
            if (char.IsControl(character))
                return true;
        }

        return false;
    }

    // ==============================
    // GET ITEM
    // ==============================

    public ItemData GetItem(string itemId)
    {
        if (!IsValidItemId(itemId) || items == null)
            return null;

        ItemData result = null;

        foreach (ItemData item in items)
        {
            if (item == null ||
                !string.Equals(
                    item.itemId,
                    itemId,
                    StringComparison.Ordinal))
                continue;

            if (result != null)
            {
                Debug.LogError(
                    "[ItemDatabase] Duplicate ID: " + itemId,
                    this
                );

                return null;
            }

            result = item;
        }

        return result;
    }

    // ==============================
    // DATABASE VALIDATION
    // ==============================

    public bool IsDatabaseValid()
    {
        if (items == null || items.Length == 0)
        {
            Debug.LogError(
                "[ItemDatabase] Database is empty.",
                this
            );

            return false;
        }

        HashSet<string> ids =
            new HashSet<string>(StringComparer.Ordinal);

        bool valid = true;

        foreach (ItemData item in items)
        {
            if (item == null)
            {
                Debug.LogError(
                    "[ItemDatabase] Missing item asset.",
                    this
                );

                valid = false;
                continue;
            }

            if (!IsValidItemId(item.itemId))
            {
                Debug.LogError(
                    "[ItemDatabase] Invalid item ID: " +
                    item.itemId,
                    this
                );

                valid = false;
                continue;
            }

            if (!ids.Add(item.itemId))
            {
                Debug.LogError(
                    "[ItemDatabase] Duplicate ID: " +
                    item.itemId,
                    this
                );

                valid = false;
            }

            if (!Enum.IsDefined(
                typeof(ItemType),
                item.itemType))
            {
                Debug.LogError(
                    "[ItemDatabase] Invalid item type: " +
                    item.itemId,
                    this
                );

                valid = false;
            }

            if (!Enum.IsDefined(
                typeof(ItemRarity),
                item.rarity))
            {
                Debug.LogError(
                    "[ItemDatabase] Invalid rarity: " +
                    item.itemId,
                    this
                );

                valid = false;
            }

            if (item.StackLimit <= 0)
            {
                Debug.LogError(
                    "[ItemDatabase] Invalid stack limit: " +
                    item.itemId,
                    this
                );

                valid = false;
            }
        }

        return valid;
    }

    // ==============================
    // INSPECTOR VALIDATION
    // ==============================

    [ContextMenu("Validate Database")]
    public void ValidateDatabase()
    {
        if (IsDatabaseValid())
        {
            Debug.Log(
                "[ItemDatabase] Valid: " +
                items.Length + " items.",
                this
            );
        }
    }
}