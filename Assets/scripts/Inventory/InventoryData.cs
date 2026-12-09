using System;
using System.Collections.Generic;

[Serializable]
public class InventoryData
{
    public const int DefaultCapacity = 20;

    public List<InventorySlot> slots =
        new List<InventorySlot>();

    public int Capacity => slots.Count;

    public InventoryData()
        : this(DefaultCapacity)
    {
    }

    public InventoryData(int capacity)
    {
        if (capacity < DefaultCapacity)
            capacity = DefaultCapacity;

        for (int i = 0; i < capacity; i++)
        {
            slots.Add(new InventorySlot());
        }
    }

    public bool IsValidIndex(int index)
    {
        return index >= 0 &&
               index < slots.Count;
    }

    public InventorySlot GetSlot(int index)
    {
        if (!IsValidIndex(index))
            return null;

        return slots[index];
    }

    public int GetUsedSlots()
    {
        int count = 0;

        foreach (InventorySlot slot in slots)
        {
            if (slot != null && !slot.IsEmpty)
                count++;
        }

        return count;
    }

    public int GetFreeSlots()
    {
        return Capacity - GetUsedSlots();
    }

    public bool IsFull()
    {
        return GetFreeSlots() == 0;
    }

    public int FindEmptySlot()
    {
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i] != null &&
                slots[i].IsEmpty)
            {
                return i;
            }
        }

        return -1;
    }

    public bool ExpandCapacity(int additionalSlots)
    {
        if (additionalSlots <= 0)
            return false;

        for (int i = 0; i < additionalSlots; i++)
        {
            slots.Add(new InventorySlot());
        }

        return true;
    }
}