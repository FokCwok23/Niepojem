using System;
using UnityEngine;

[Serializable]
public class UpgradeIngredient
{
    public ItemData material;

    [Min(0.01f)]
    public float costMultiplier = 1f;

    public bool IsValid()
    {
        if (material == null)
            return false;

        if (!ItemDatabase.IsValidItemId(
            material.itemId))
            return false;

        if (material.itemType != ItemType.Material)
            return false;

        if (!material.stackable)
            return false;

        if (float.IsNaN(costMultiplier) ||
            float.IsInfinity(costMultiplier))
            return false;

        return costMultiplier >= 0.01f &&
               costMultiplier <= 100f;
    }

    public int GetRequiredAmount(int baseCost)
    {
        if (!IsValid() || baseCost <= 0)
            return 0;

        decimal multiplier =
            (decimal)costMultiplier;

        decimal cost =
            Math.Ceiling(
                baseCost * multiplier
            );

        if (cost <= 0 ||
            cost > int.MaxValue)
            return 0;

        return (int)cost;
    }
}