using System;
using System.Collections.Generic;

[Serializable]
public class EquipmentSaveData
{
    public int saveVersion = 1;

    public List<EquipmentSlotSaveData> slots =
        new List<EquipmentSlotSaveData>();
}

[Serializable]
public class EquipmentSlotSaveData
{
    public EquipmentSlot slot;

    public string instanceId;
    public string itemId;

    public ItemRarity rarity;

    public int upgradeLevel;
}