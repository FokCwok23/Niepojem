using System;
using System.Collections.Generic;

[Serializable]
public class InventoryData
{
    public const int DefaultCapacity = 20;
    public const int HotbarCapacity = 6;
    public const int BackpackStartIndex = HotbarCapacity;
public const int MaxBackpackCapacity = 500;

public const int MaxTotalCapacity =
    MaxBackpackCapacity + HotbarCapacity;
    public List<InventorySlot> slots =
        new List<InventorySlot>();

    // Total inventory capacity
    public int Capacity => slots.Count;

    // Backpack capacity without hotbar
    public int BackpackCapacity =>
        Math.Max(0, Capacity - HotbarCapacity);

    public InventoryData()
        : this(DefaultCapacity)
    {
    }

public InventoryData(int capacity)
{
    capacity = Math.Clamp(
        capacity,
        DefaultCapacity,
        MaxBackpackCapacity
    );

    int totalCapacity =
        capacity + HotbarCapacity;

    for (int i = 0; i < totalCapacity; i++)
    {
        slots.Add(new InventorySlot());
    }
}

    // ==============================
    // INDEX VALIDATION
    // ==============================

    public bool IsValidIndex(int index)
    {
        return index >= 0 &&
               index < slots.Count;
    }

    public bool IsHotbarIndex(int index)
    {
        return IsValidIndex(index) &&
               index < HotbarCapacity;
    }

    public bool IsBackpackIndex(int index)
    {
        return IsValidIndex(index) &&
               index >= BackpackStartIndex;
    }

    public int GetHotbarIndex(int localIndex)
    {
        if (localIndex < 0 ||
            localIndex >= HotbarCapacity)
            return -1;

        return IsHotbarIndex(localIndex)
            ? localIndex
            : -1;
    }

    public int GetBackpackIndex(int localIndex)
    {
        if (localIndex < 0 ||
            localIndex >= BackpackCapacity)
            return -1;

        return BackpackStartIndex + localIndex;
    }

    // ==============================
    // SLOT ACCESS
    // ==============================

    public InventorySlot GetSlot(int index)
    {
        if (!IsValidIndex(index))
            return null;

        return slots[index];
    }

    public InventorySlot GetHotbarSlot(int localIndex)
    {
        return GetSlot(GetHotbarIndex(localIndex));
    }

    public InventorySlot GetBackpackSlot(int localIndex)
    {
        return GetSlot(GetBackpackIndex(localIndex));
    }

    // ==============================
    // USED SLOTS
    // ==============================

    public int GetUsedSlots()
    {
        return CountUsedSlots(0, Capacity);
    }

    public int GetUsedHotbarSlots()
    {
        return CountUsedSlots(
            0,
            HotbarCapacity
        );
    }

    public int GetUsedBackpackSlots()
    {
        return CountUsedSlots(
            BackpackStartIndex,
            Capacity
        );
    }

    private int CountUsedSlots(
        int startIndex,
        int endIndex)
    {
        int count = 0;

        endIndex = Math.Min(endIndex, Capacity);

        for (int i = startIndex; i < endIndex; i++)
        {
            InventorySlot slot = slots[i];

            if (slot != null && !slot.IsEmpty)
                count++;
        }

        return count;
    }

    // ==============================
    // FREE SLOTS
    // ==============================

    public int GetFreeSlots()
    {
        return Capacity - GetUsedSlots();
    }

    public int GetFreeHotbarSlots()
    {
        return HotbarCapacity - GetUsedHotbarSlots();
    }

    public int GetFreeBackpackSlots()
    {
        return BackpackCapacity - GetUsedBackpackSlots();
    }

    public bool IsFull()
    {
        return GetFreeSlots() == 0;
    }

    public bool IsHotbarFull()
    {
        return GetFreeHotbarSlots() == 0;
    }

    public bool IsBackpackFull()
    {
        return GetFreeBackpackSlots() == 0;
    }

    // ==============================
    // FIND EMPTY SLOTS
    // ==============================

    public int FindEmptySlot()
    {
        // Hotbar has priority.

        int hotbarIndex = FindEmptyHotbarSlot();

        if (hotbarIndex != -1)
            return hotbarIndex;

        return FindEmptyBackpackSlot();
    }

    public int FindEmptyHotbarSlot()
    {
        return FindEmptySlotInRange(
            0,
            HotbarCapacity
        );
    }

    public int FindEmptyBackpackSlot()
    {
        return FindEmptySlotInRange(
            BackpackStartIndex,
            Capacity
        );
    }

    private int FindEmptySlotInRange(
        int startIndex,
        int endIndex)
    {
        endIndex = Math.Min(endIndex, Capacity);

        for (int i = startIndex; i < endIndex; i++)
        {
            if (slots[i] != null &&
                slots[i].IsEmpty)
            {
                return i;
            }
        }

        return -1;
    }

    // ==============================
    // BACKPACK EXPANSION
    // ==============================

public bool ExpandCapacity(int additionalSlots)
{
    if (additionalSlots <= 0)
        return false;

    if (additionalSlots >
        MaxBackpackCapacity - BackpackCapacity)
        return false;

    for (int i = 0; i < additionalSlots; i++)
    {
        slots.Add(new InventorySlot());
    }

    return true;
}
}