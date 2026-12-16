using System;

[Serializable]
public class InventorySlotSaveData
{
    public int slotIndex;
    public string instanceId;
    public string itemId;
    public int amount;
    public ItemRarity rarity;
    public int upgradeLevel;
    public ItemQuality quality = ItemQuality.Normal;
}