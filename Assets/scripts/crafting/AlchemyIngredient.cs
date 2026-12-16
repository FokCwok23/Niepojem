using System;
using UnityEngine;

[Serializable]
public class AlchemyIngredient
{
    public ItemData material;

    [Min(1)]
    public int amount = 1;

    public bool IsValid()
    {
        return material != null &&
               material.itemType == ItemType.Material &&
               amount > 0 &&
               amount <= 1000;
    }
}