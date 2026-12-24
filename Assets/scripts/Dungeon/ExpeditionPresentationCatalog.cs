using System;
using UnityEngine;

public enum PresentationTierFilter { Any = 0, T1 = 1, T2 = 2, T3 = 3 }
public enum PresentationModeFilter { Any = 0, Normal = 1, Depth = 2 }

[Serializable]
public class MapPresentationEntry
{
    [Tooltip("Logical map profile (Forest / Cave), not the separate tier geometry asset.")]
    public QuestDungeonProfile map;
    public PresentationTierFilter tier = PresentationTierFilter.Any;
    public PresentationModeFilter mode = PresentationModeFilter.Any;
    public ExpeditionPresentationProfile presentation;
}

[Serializable]
public class EncounterPresentationEntry
{
    public EncounterProfile encounter;
    [Tooltip("Optional: restrict this override to an encounter reached from this biome. Leave empty for any biome.")]
    public QuestDungeonProfile sourceMap;
    public PresentationTierFilter tier = PresentationTierFilter.Any;
    public PresentationModeFilter mode = PresentationModeFilter.Any;
    public ExpeditionPresentationProfile presentation;
}

[CreateAssetMenu(fileName = "ExpeditionPresentationCatalog", menuName = "Expedition/Presentation Catalog")]
public class ExpeditionPresentationCatalog : ScriptableObject
{
    [Header("Optional fallback for unconfigured maps (or direct scene tests)")]
    public ExpeditionPresentationProfile defaultPresentation;

    [Header("Map presentation")]
    public MapPresentationEntry[] maps = Array.Empty<MapPresentationEntry>();

    [Header("Optional encounter-specific presentation")]
    public EncounterPresentationEntry[] encounters = Array.Empty<EncounterPresentationEntry>();

    // Encounter override (most specific), otherwise source map (most specific),
    // otherwise default. The same catalog is referenced by both scenes.
    public ExpeditionPresentationProfile Resolve(string profileId, DungeonTier tier,
        ExpeditionMode mode, EncounterProfile encounter = null)
    {
        if (encounter != null)
        {
            ExpeditionPresentationProfile bestEncounter = null;
            int bestScore = -1;
            foreach (var entry in encounters ?? Array.Empty<EncounterPresentationEntry>())
            {
                if (entry == null || entry.presentation == null || entry.encounter != encounter ||
                    (entry.sourceMap != null && entry.sourceMap.profileId != profileId) ||
                    !Matches(entry.tier, entry.mode, tier, mode)) continue;
                int score = (entry.sourceMap != null ? 4 : 0) +
                    (entry.tier != PresentationTierFilter.Any ? 2 : 0) +
                    (entry.mode != PresentationModeFilter.Any ? 1 : 0);
                if (score <= bestScore) continue;
                bestScore = score;
                bestEncounter = entry.presentation;
            }
            if (bestEncounter != null) return bestEncounter;
        }

        ExpeditionPresentationProfile bestMap = null;
        int mapScore = -1;
        foreach (var entry in maps ?? Array.Empty<MapPresentationEntry>())
        {
            if (entry == null || entry.map == null || entry.presentation == null ||
                entry.map.profileId != profileId || !Matches(entry.tier, entry.mode, tier, mode)) continue;

            int score = (entry.tier != PresentationTierFilter.Any ? 2 : 0) +
                (entry.mode != PresentationModeFilter.Any ? 1 : 0);
            if (score <= mapScore) continue;
            mapScore = score;
            bestMap = entry.presentation;
        }

        return bestMap != null ? bestMap : defaultPresentation;
    }

    private static bool Matches(PresentationTierFilter filterTier, PresentationModeFilter filterMode,
        DungeonTier tier, ExpeditionMode mode)
    {
        bool tierMatches = filterTier == PresentationTierFilter.Any || (int)filterTier == (int)tier;
        bool modeMatches = filterMode == PresentationModeFilter.Any ||
            (filterMode == PresentationModeFilter.Normal && mode == ExpeditionMode.Normal) ||
            (filterMode == PresentationModeFilter.Depth && mode == ExpeditionMode.Depth);
        return tierMatches && modeMatches;
    }

#if UNITY_EDITOR
    [ContextMenu("Debug/Validate Presentation Catalog")]
    private void DebugValidate()
    {
        var mapKeys = new System.Collections.Generic.HashSet<string>();
        var encounterKeys = new System.Collections.Generic.HashSet<string>();
        int problems = 0;
        var profiles = new System.Collections.Generic.HashSet<ExpeditionPresentationProfile>();
        if (defaultPresentation != null) profiles.Add(defaultPresentation);
        foreach (var entry in maps ?? Array.Empty<MapPresentationEntry>())
        {
            if (entry == null || entry.map == null || entry.presentation == null)
            {
                Debug.LogError("[Presentation] Map entry needs Map and Presentation.", this);
                problems++;
                continue;
            }
            string key = entry.map.profileId + "|" + entry.tier + "|" + entry.mode;
            if (!mapKeys.Add(key))
            {
                Debug.LogError("[Presentation] Duplicate map presentation: " + key, this);
                problems++;
            }
            profiles.Add(entry.presentation);
        }
        foreach (var entry in encounters ?? Array.Empty<EncounterPresentationEntry>())
        {
            if (entry == null || entry.encounter == null || entry.presentation == null)
            {
                Debug.LogError("[Presentation] Encounter entry needs Encounter and Presentation.", this);
                problems++;
                continue;
            }
            string key = entry.encounter.encounterId + "|" +
                (entry.sourceMap != null ? entry.sourceMap.profileId : "*") +
                "|" + entry.tier + "|" + entry.mode;
            if (!encounterKeys.Add(key))
            {
                Debug.LogError("[Presentation] Duplicate encounter presentation: " + key, this);
                problems++;
            }
            profiles.Add(entry.presentation);
        }
        foreach (var profile in profiles)
        {
            if (profile.backgroundPrefab == null) continue;
            if (profile.backgroundPrefab.GetComponentInChildren<Unity.Netcode.NetworkObject>(true) != null ||
                profile.backgroundPrefab.GetComponentInChildren<Camera>(true) != null ||
                profile.backgroundPrefab.GetComponentInChildren<AudioListener>(true) != null ||
                profile.backgroundPrefab.GetComponentInChildren<AudioSource>(true) != null)
            {
                Debug.LogError("[Presentation] Background must be local visual geometry only (no NetworkObject, Camera, AudioListener, or AudioSource): " + profile.name, profile);
                problems++;
            }
        }
        if (problems == 0) Debug.Log("[Presentation] Catalog references OK.", this);
    }
#endif
}
