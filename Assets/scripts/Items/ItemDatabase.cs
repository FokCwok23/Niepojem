using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "ItemDatabase", menuName = "Items/Database")]
public class ItemDatabase : ScriptableObject
{
    [SerializeField] private ItemData[] items = Array.Empty<ItemData>();
    public IReadOnlyList<ItemData> Items => items;

    public ItemData GetItem(string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId) || items == null) return null;
        ItemData result = null;
        foreach (var item in items)
        {
            if (item == null || !string.Equals(item.itemId, itemId, StringComparison.Ordinal)) continue;
            if (result != null)
            {
                Debug.LogError("[ItemDatabase] Duplicate ID: " + itemId, this);
                return null;
            }
            result = item;
        }
        return result;
    }

    [ContextMenu("Validate Database")]
    public void ValidateDatabase()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        bool valid = true;
        if (items == null || items.Length == 0)
        {
            Debug.LogWarning("[ItemDatabase] Database is empty.", this);
            return;
        }
        foreach (var item in items)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.itemId) || item.itemId != item.itemId.Trim())
            {
                Debug.LogError("[ItemDatabase] Missing item or invalid ID.", this);
                valid = false;
                continue;
            }
            if (!ids.Add(item.itemId))
            {
                Debug.LogError("[ItemDatabase] Duplicate ID: " + item.itemId, this);
                valid = false;
            }
        }
        if (valid) Debug.Log("[ItemDatabase] Valid: " + ids.Count + " items.", this);
    }
}
