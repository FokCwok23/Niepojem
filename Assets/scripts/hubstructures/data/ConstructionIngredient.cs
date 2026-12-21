using System;
using UnityEngine;

[Serializable]
public class ConstructionIngredient
{
    [Header("Material")]
    public ItemData material;

    [Min(1)]
    public int amount = 10;

    public const int MaxAmount = 100000;

    public bool IsValid()
    {
        return Validate(out _);
    }

    public bool Validate(out string error)
    {
        error = string.Empty;

        if (material == null)
        {
            error = "Missing construction material.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(material.itemId))
        {
            error = "Invalid material ID.";
            return false;
        }

        if (amount < 1 || amount > MaxAmount)
        {
            error = "Invalid material amount.";
            return false;
        }

        return true;
    }

    public int GetRequiredAmount(
        CraftingStationLevel constructionLevel,
        bool constructionTableAvailable)
    {
        if (!IsValid())
            return 0;

        if (!constructionTableAvailable)
            return amount;

        switch (constructionLevel)
        {
            case CraftingStationLevel.Level0:
            case CraftingStationLevel.Level1:
                return amount;

            case CraftingStationLevel.Level2:
                return Mathf.Max(
                    1,
                    Mathf.CeilToInt(amount * 0.9f)
                );

            case CraftingStationLevel.Level3:
                return Mathf.Max(
                    1,
                    Mathf.CeilToInt(amount * 0.8f)
                );

            default:
                return amount;
        }
    }
}