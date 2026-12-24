using System;
using System.Collections.Generic;
using UnityEngine;

public enum DungeonTier
{
    T1 = 1,
    T2 = 2,
    T3 = 3
}

public enum ExpeditionMode
{
    Normal = 0,
    Depth = 1
}

public enum ExpeditionModeFilter
{
    Any = 0,
    NormalOnly = 1,
    DepthOnly = 2
}

[Serializable]
public class MapTierProgression
{
    [Min(1)]
    public int tier2RequiredT1Completions = 5;

    [Min(1)]
    public int tier3RequiredT2Completions = 10;

    public bool enableDepthMode = true;

    public bool IsTierUnlocked(
        DungeonTier tier,
        long tier1Completions,
        long tier2Completions)
    {
        bool tier2Unlocked =
            tier1Completions >=
            Mathf.Max(1, tier2RequiredT1Completions);

        bool tier3Unlocked =
            tier2Unlocked &&
            tier2Completions >=
            Mathf.Max(1, tier3RequiredT2Completions);

        switch (tier)
        {
            case DungeonTier.T1:
                return true;

            case DungeonTier.T2:
                return tier2Unlocked;

            case DungeonTier.T3:
                return tier3Unlocked;

            default:
                return false;
        }
    }
}

[Serializable]
public class ExpeditionPoolFilter
{
    [Min(0f)]
    public float weight = 1f;

    public DungeonTier minTier = DungeonTier.T1;
    public DungeonTier maxTier = DungeonTier.T3;

    public ExpeditionModeFilter mode =
        ExpeditionModeFilter.Any;

    [Tooltip("Only affects Depth Mode.")]
    [Min(1)]
    public int minimumDepthModeDepth = 1;

    public bool Allows(
        DungeonTier tier,
        ExpeditionMode expeditionMode,
        int depth)
    {
        if (weight <= 0f ||
            float.IsNaN(weight) ||
            float.IsInfinity(weight))
            return false;

        if ((int)tier < (int)minTier ||
            (int)tier > (int)maxTier)
            return false;

        switch (mode)
        {
            case ExpeditionModeFilter.Any:
                break;

            case ExpeditionModeFilter.NormalOnly:
                if (expeditionMode != ExpeditionMode.Normal)
                    return false;
                break;

            case ExpeditionModeFilter.DepthOnly:
                if (expeditionMode != ExpeditionMode.Depth)
                    return false;
                break;

            default:
                return false;
        }

        // Normal Mode never depends on Depth.

        if (expeditionMode == ExpeditionMode.Depth &&
            depth < Mathf.Max(1, minimumDepthModeDepth))
            return false;

        return true;
    }
}

[Serializable]
public class EncounterPoolEntry
{
    public EncounterProfile encounter;

    public ExpeditionPoolFilter filter =
        new ExpeditionPoolFilter();
}

[Serializable]
public class NextDungeonPoolEntry
{
    public QuestDungeonProfile mapProfile;

    public ExpeditionPoolFilter filter =
        new ExpeditionPoolFilter();
}

public static class DungeonExpeditionRoller
{
    public const int PortalCount = 3;

    public static bool IsValidRun(
        DungeonTier tier,
        ExpeditionMode mode,
        int depth)
    {
        if (!Enum.IsDefined(typeof(DungeonTier), tier))
            return false;

        if (!Enum.IsDefined(typeof(ExpeditionMode), mode))
            return false;

        if (depth < 1)
            return false;

        if (mode == ExpeditionMode.Depth &&
            tier != DungeonTier.T3)
            return false;

        return true;
    }

    // ==============================
    // ENCOUNTER ROLL
    // ==============================

    public static EncounterProfile RollEncounter(
        QuestDungeonProfile source,
        DungeonTier tier,
        ExpeditionMode mode,
        int depth,
        System.Random random)
    {
        if (source == null ||
            random == null ||
            !source.SupportsExpedition(tier, mode) ||
            !IsValidRun(tier, mode, depth))
            return null;

        var candidates = new List<EncounterProfile>();
        var weights = new List<double>();

        if (source.encounterPool == null)
            return null;

        foreach (EncounterPoolEntry entry
                 in source.encounterPool)
        {
            if (entry == null ||
                entry.encounter == null ||
                !entry.encounter.IsValid ||
                entry.filter == null)
                continue;

            if (!entry.filter.Allows(tier, mode, depth))
                continue;

            candidates.Add(entry.encounter);
            weights.Add(entry.filter.weight);
        }

        return PickWeighted(
            candidates,
            weights,
            random
        );
    }

    // ==============================
    // NEXT DUNGEON PORTALS
    // ==============================

    public static QuestDungeonProfile[] RollNextMaps(
        QuestDungeonProfile source,
        DungeonTier tier,
        ExpeditionMode mode,
        int depth,
        System.Random random,
        Func<QuestDungeonProfile, DungeonTier, bool>
            isTierUnlocked)
    {
        if (source == null ||
            random == null ||
            isTierUnlocked == null ||
            !source.SupportsExpedition(tier, mode) ||
            !IsValidRun(tier, mode, depth))
            return Array.Empty<QuestDungeonProfile>();

        var candidates = new List<QuestDungeonProfile>();
        var weights = new List<double>();

        if (source.nextDungeonPool == null)
            return Array.Empty<QuestDungeonProfile>();

        foreach (NextDungeonPoolEntry entry
                 in source.nextDungeonPool)
        {
            if (entry == null ||
                entry.mapProfile == null ||
                entry.filter == null)
                continue;

            QuestDungeonProfile target =
                entry.mapProfile;

            if (!target.IsValidId ||
                target.RequiresStoryAccess ||
                !target.SupportsExpedition(tier, mode))
                continue;

            if (!isTierUnlocked(target, tier))
                continue;

            if (!entry.filter.Allows(tier, mode, depth))
                continue;

            if (!target.TryValidateGenerationOverrides(out _))
                continue;

            candidates.Add(target);
            weights.Add(entry.filter.weight);
        }

        if (candidates.Count == 0)
            return Array.Empty<QuestDungeonProfile>();

        QuestDungeonProfile[] result =
            new QuestDungeonProfile[PortalCount];

        for (int i = 0; i < result.Length; i++)
        {
            result[i] = PickWeighted(
                candidates,
                weights,
                random
            );
        }

        return result;
    }

    // ==============================
    // WEIGHTED RANDOM
    // ==============================

    private static T PickWeighted<T>(
        List<T> candidates,
        List<double> weights,
        System.Random random)
        where T : class
    {
        if (candidates.Count == 0)
            return null;

        double totalWeight = 0;

        foreach (double weight in weights)
            totalWeight += weight;

        if (totalWeight <= 0)
            return null;

        double roll =
            random.NextDouble() * totalWeight;

        for (int i = 0; i < candidates.Count; i++)
        {
            roll -= weights[i];

            if (roll < 0)
                return candidates[i];
        }

        return candidates[candidates.Count - 1];
    }
}