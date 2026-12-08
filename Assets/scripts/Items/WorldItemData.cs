using System;

[Serializable]
public class WorldItemData
{
    public ItemStack stack;

    public WorldItemData(ItemStack stack)
    {
        this.stack = stack;
    }

    public bool IsValid(ItemDatabase database)
    {
        return stack != null &&
               stack.IsValid(database);
    }

    public ItemData GetItemData(ItemDatabase database)
    {
        if (stack == null || stack.item == null)
            return null;

        return stack.item.GetData(database);
    }

    public int GetAmount()
    {
        return stack != null ? stack.amount : 0;
    }
}