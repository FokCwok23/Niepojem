using System;

[Serializable]
public class InventorySlot
{
    public ItemStack stack;

    public bool IsEmpty
    {
        get
        {
            return stack == null ||
                   stack.item == null ||
                   stack.amount <= 0;
        }
    }

    public InventorySlot()
    {
        stack = null;
    }

    public InventorySlot(ItemStack stack)
    {
        this.stack = stack;
    }

    public void Clear()
    {
        stack = null;
    }
}