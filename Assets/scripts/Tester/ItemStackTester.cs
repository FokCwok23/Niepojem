using UnityEngine;

public class ItemStackTester : MonoBehaviour
{
    [SerializeField] private ItemDatabase database;
    [SerializeField] private ItemData testItem;

    [ContextMenu("Test Item Stacks")]
    private void TestStacks()
    {
        if (database == null || testItem == null ||
            database.GetItem(testItem.itemId) != testItem ||
            testItem.StackLimit < 99)
        {
            Debug.LogError(
                "Assign database and Wood with stack limit 99.");
            return;
        }

        ItemStack first = new ItemStack(
            ItemInstance.Create(testItem), 60);

        ItemStack second = new ItemStack(
            ItemInstance.Create(testItem), 55);

        int transferred = first.Merge(second, database);

        Debug.Log("Transferred: " + transferred);
        Debug.Log("First stack: " + first.amount);
        Debug.Log("Second stack: " + second.amount);

        ItemStack split = first.Split(40, database);

        if (split == null)
        {
            Debug.LogError("Split failed.");
            return;
        }

        Debug.Log("After split: " + first.amount);
        Debug.Log("New stack: " + split.amount);

        string json = JsonUtility.ToJson(split);

        ItemStack restored =
            JsonUtility.FromJson<ItemStack>(json);

        bool success =
            transferred == 39 &&
            first.amount == 59 &&
            second.amount == 16 &&
            split.amount == 40 &&
            restored != null &&
            restored.IsValid(database) &&
            restored.amount == split.amount &&
            restored.item.instanceId ==
                split.item.instanceId;

        Debug.Log("[ItemStack] Test: " +
            (success ? "OK" : "ERROR"));
    }
}