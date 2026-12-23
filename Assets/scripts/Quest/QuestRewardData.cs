using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class QuestItemReward
{
    public ItemData item;
    [Min(1)] public int amount = 1;
}

public enum RandomQuestRewardKind
{
    Item = 0,
    Experience = 1
}

[Serializable]
public class RandomQuestRewardEntry
{
    public RandomQuestRewardKind kind = RandomQuestRewardKind.Item;
    [Tooltip("Required for an Item entry. Gold is configured as an item.")]
    public ItemData item;
    [Min(1)] public int minAmount = 1;
    [Min(1)] public int maxAmount = 1;
    [Tooltip("Relative chance compared to the other entries. Not a percentage.")]
    [Min(1)] public int weight = 1;

    public bool IsValid()
    {
        if (minAmount < 1 || maxAmount < minAmount || maxAmount > 1000000 ||
            weight < 1 || weight > 1000000)
            return false;

        if (kind == RandomQuestRewardKind.Experience)
            return true;

        return kind == RandomQuestRewardKind.Item && item != null &&
            maxAmount <= 10000 && ItemDatabase.IsValidItemId(item.itemId);
    }
}

[Serializable]
public class QuestRewardData
{
    [Header("Guaranteed Rewards")]
    [Min(0)] public int experience;
    public QuestItemReward[] items = new QuestItemReward[0];

    [Header("Random Rewards (Optional)")]
    [Tooltip("Number of weighted draws. 0 disables the pool.")]
    [Range(0, 16)] public int randomRolls = 1;
    [Tooltip("If disabled, the same pool entry cannot be selected twice in one claim.")]
    public bool allowRepeatedEntries;
    public RandomQuestRewardEntry[] randomPool = new RandomQuestRewardEntry[0];

    public bool HasRandomRewards =>
        randomRolls > 0 && randomPool != null && randomPool.Length > 0;

    public bool HasRewards =>
        experience > 0 || (items != null && items.Length > 0) || HasRandomRewards;

    public bool IsValid()
    {
        if (experience < 0 || randomRolls < 0 || randomRolls > 16)
            return false;

        int fixedLines = items != null ? items.Length : 0;
        if (fixedLines > 32)
            return false;

        long fixedAmount = 0;
        if (items != null)
            foreach (QuestItemReward line in items)
            {
                if (line == null || line.item == null || line.amount <= 0 ||
                    !ItemDatabase.IsValidItemId(line.item.itemId))
                    return false;
                fixedAmount += line.amount;
                if (fixedAmount > 10000)
                    return false;
            }

        // Old assets have no pool. A disabled pool is not a reward.
        if (!HasRandomRewards)
            return true;

        if (randomPool.Length > 64 || (!allowRepeatedEntries && randomRolls > randomPool.Length))
            return false;

        List<int> itemAmounts = new List<int>();
        List<int> xpAmounts = new List<int>();
        foreach (RandomQuestRewardEntry entry in randomPool)
        {
            if (entry == null || !entry.IsValid())
                return false;
            if (entry.kind == RandomQuestRewardKind.Item)
                itemAmounts.Add(entry.maxAmount);
            else
                xpAmounts.Add(entry.maxAmount);
        }

        // Every possible outcome must fit the existing reward transaction limits.
        int maxItemLines = itemAmounts.Count == 0 ? 0 :
            (allowRepeatedEntries ? randomRolls : Math.Min(randomRolls, itemAmounts.Count));

        return fixedLines + maxItemLines <= 32 &&
            fixedAmount + WorstAmount(itemAmounts) <= 10000 &&
            (long)experience + WorstAmount(xpAmounts) <= int.MaxValue;
    }

    private long WorstAmount(List<int> amounts)
    {
        if (amounts.Count == 0)
            return 0;
        amounts.Sort((a, b) => b.CompareTo(a));
        if (allowRepeatedEntries)
            return (long)amounts[0] * randomRolls;
        long total = 0;
        for (int i = 0; i < Math.Min(randomRolls, amounts.Count); i++)
            total += amounts[i];
        return total;
    }

    // Pure resolver. Runtime callers use only a server-owned RNG.
    // The returned data has fixed rewards only; the asset is never mutated.
    public bool TryResolve(System.Random random, out QuestRewardData result)
    {
        result = null;
        if (!IsValid() || (HasRandomRewards && random == null))
            return false;

        List<QuestItemReward> resolvedItems = new List<QuestItemReward>();
        if (items != null)
            foreach (QuestItemReward line in items)
                resolvedItems.Add(new QuestItemReward { item = line.item, amount = line.amount });

        int resolvedXp = experience;

        if (HasRandomRewards)
        {
            List<RandomQuestRewardEntry> remaining =
                new List<RandomQuestRewardEntry>(randomPool);

            for (int roll = 0; roll < randomRolls; roll++)
            {
                int totalWeight = 0;
                foreach (RandomQuestRewardEntry entry in remaining)
                    totalWeight += entry.weight;

                int ticket = random.Next(totalWeight);
                int selected = 0;
                for (; selected < remaining.Count - 1; selected++)
                {
                    if (ticket < remaining[selected].weight)
                        break;
                    ticket -= remaining[selected].weight;
                }

                RandomQuestRewardEntry chosen = remaining[selected];
                int quantity = random.Next(chosen.minAmount, chosen.maxAmount + 1);
                if (chosen.kind == RandomQuestRewardKind.Experience)
                    resolvedXp += quantity;
                else
                    resolvedItems.Add(new QuestItemReward { item = chosen.item, amount = quantity });

                if (!allowRepeatedEntries)
                    remaining.RemoveAt(selected);
            }
        }

        result = new QuestRewardData
        {
            experience = resolvedXp,
            items = resolvedItems.ToArray(),
            randomRolls = 0,
            allowRepeatedEntries = false,
            randomPool = new RandomQuestRewardEntry[0]
        };
        return result.IsValid();
    }
}
