using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "EssenceDatabase",
    menuName = "Crafting/Essence Database")]
public class EssenceDatabase : ScriptableObject
{
    [SerializeField]
    private ItemDatabase itemDatabase;

    public ItemDatabase ItemDatabase =>
        itemDatabase;

    public List<EssenceData> GetAllEssences()
    {
        List<EssenceData> result = new();

        if (itemDatabase == null)
            return result;

        foreach (ItemData item in itemDatabase.Items)
        {
            if (item is EssenceData essence &&
                essence.IsValidEssence())
            {
                result.Add(essence);
            }
        }

        return result;
    }

    public EssenceData GetEssence(string essenceId)
    {
        if (itemDatabase == null)
            return null;

        EssenceData essence =
            itemDatabase.GetItem(essenceId)
                as EssenceData;

        return essence != null &&
            essence.IsValidEssence()
                ? essence
                : null;
    }

    public EssenceData GetEssenceForMaterial(
        string materialId)
    {
        if (itemDatabase == null)
            return null;

        EssenceData result = null;

        foreach (EssenceData essence in GetAllEssences())
        {
            if (essence.SourceMaterial.itemId != materialId)
                continue;

            if (result != null)
                return null;

            result = essence;
        }

        return result;
    }

    public List<EssenceData> GetEssencesByTier(
        ItemTier tier)
    {
        List<EssenceData> result = new();

        foreach (EssenceData essence in GetAllEssences())
        {
            if (essence.tier == tier)
                result.Add(essence);
        }

        return result;
    }

    public bool IsDatabaseValid()
    {
        if (itemDatabase == null ||
            !itemDatabase.IsDatabaseValid())
            return false;

        HashSet<string> materials = new();

        int count = 0;

        foreach (ItemData item in itemDatabase.Items)
        {
            if (item.itemType != ItemType.Essence &&
                !(item is EssenceData))
                continue;

            if (!(item is EssenceData essence) ||
                !essence.IsValidEssence())
                return false;

            if (itemDatabase.GetItem(
                essence.SourceMaterial.itemId) !=
                essence.SourceMaterial)
                return false;

            if (!materials.Add(
                essence.SourceMaterial.itemId))
                return false;

            count++;
        }

        return count > 0;
    }
}