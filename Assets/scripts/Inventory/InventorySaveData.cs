using System;
using System.Collections.Generic;

[Serializable]
public class InventorySaveData
{
    public int saveVersion = 1;

    public int backpackCapacity = 20;

    public List<InventorySlotSaveData> slots =
        new List<InventorySlotSaveData>();
}