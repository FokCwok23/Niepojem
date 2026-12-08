using UnityEngine;

public class ItemInstanceTester : MonoBehaviour
{
    [SerializeField] private ItemDatabase database;
    [SerializeField] private ItemData testItem;

    [ContextMenu("Test Item Instances")]
    private void TestInstances()
    {
        if (database == null || testItem == null || database.GetItem(testItem.itemId) != testItem)
        {
            Debug.LogError("[ItemInstance] Assign database and a registered test item.", this);
            return;
        }
        for (int i = 0; i < 10; i++)
        {
            ItemInstance item = ItemInstance.Create(testItem);
            string json = JsonUtility.ToJson(item);
            ItemInstance restored = JsonUtility.FromJson<ItemInstance>(json);
            bool valid = restored != null && restored.IsValid(database) &&
                restored.instanceId == item.instanceId && restored.itemId == item.itemId &&
                restored.rarity == item.rarity && restored.upgradeLevel == item.upgradeLevel;
            Debug.Log($"[ItemInstance] {item.GetDisplayName(database)} | {item.rarity} | {item.instanceId} | JSON: {(valid ? "OK" : "ERROR")}", this);
        }
    }
}
