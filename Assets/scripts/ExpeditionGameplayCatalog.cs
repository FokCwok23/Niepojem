using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum ExpeditionTimeOfDay { Day = 0, Night = 1 }
public enum ExpeditionTimeFilter { Any = 0, Day = 1, Night = 2 }
public enum DungeonObjectiveKind { Activate, Collect, Kill, Boss }
public enum DungeonBossTrigger { OnEntry, ObjectiveProgress, ObjectiveComplete, AfterSeconds }
public enum DungeonMarkerKind { Objective, Boss }

[Serializable]
public class DungeonObjectiveOption
{
    public string title = "Activate the shrines";
    public DungeonObjectiveKind kind;
    [Min(1)] public int amount = 3;
    [Min(1)] public int weight = 1;
    public GameObject targetPrefab;
}

[Serializable]
public class DungeonBossRule
{
    public GameObject bossPrefab;
    public DungeonBossTrigger trigger;
    [Min(1)] public int requiredProgress = 1;
    [Min(0)] public float seconds = 60;
    [Range(0,100)] public float chance = 100;
    public ExpeditionTimeFilter time = ExpeditionTimeFilter.Any;
    [Min(0)] public int minimumDepthStreak;
}

[Serializable]
public class ExpeditionWeatherOption
{
    public string weatherName = "Rain";
    public ExpeditionTimeFilter time = ExpeditionTimeFilter.Any;
    [Min(1)] public int weight = 1;
    [Tooltip("Local visual prefab, e.g. particles; no network objects or camera.")]
    public GameObject localWeatherPrefab;
    public ExpeditionPresentationProfile presentationOverride;
}

[Serializable]
public class ExpeditionGameplayEntry
{
    public QuestDungeonProfile map;
    public PresentationTierFilter tier = PresentationTierFilter.Any;
    [Header("One required task per floor")]
    public bool requireObjective;
    public DungeonObjectiveOption[] objectives = Array.Empty<DungeonObjectiveOption>();
    [Header("Optional conditional bosses")]
    public DungeonBossRule[] bosses = Array.Empty<DungeonBossRule>();
    [Header("Night")]
    [Min(1)] public float nightHealth = 1.2f;
    [Min(1)] public float nightDamage = 1.2f;
    [Min(1)] public float nightLootAmount = 1.2f;
    [Min(1)] public float nightExperience = 1.2f;
    public ExpeditionPresentationProfile nightDungeonPresentation;
    public ExpeditionPresentationProfile nightEncounterPresentation;
    [Range(0,0.95f)] public float nightDarkness = 0.55f;
    [Header("Weather: clear is also a weighted outcome")]
    [Min(0)] public int clearWeight = 3;
    public ExpeditionWeatherOption[] weather = Array.Empty<ExpeditionWeatherOption>();
}

[CreateAssetMenu(fileName = "ExpeditionGameplayCatalog", menuName = "Expedition/Gameplay Catalog")]
public sealed class ExpeditionGameplayCatalog : ScriptableObject
{
    public ExpeditionGameplayEntry[] maps = Array.Empty<ExpeditionGameplayEntry>();
    private static ExpeditionGameplayCatalog cached;
    private static bool loaded;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache() { cached = null; loaded = false; }

    public static ExpeditionGameplayEntry Resolve(string profileId, DungeonTier tier)
    {
        if (!loaded)
        {
            cached = Resources.Load<ExpeditionGameplayCatalog>("ExpeditionGameplayCatalog");
            loaded = true;
        }
        if (cached == null) return null;
        ExpeditionGameplayEntry fallback = null;
        foreach (var entry in cached.maps ?? Array.Empty<ExpeditionGameplayEntry>())
        {
            if (entry == null || entry.map == null || entry.map.RequiresStoryAccess ||
                entry.map.profileId != profileId) continue;
            if ((int)entry.tier == (int)tier) return entry;
            if (entry.tier == PresentationTierFilter.Any && fallback == null) fallback = entry;
        }
        return fallback;
    }

    public static bool Matches(ExpeditionTimeFilter filter, ExpeditionTimeOfDay time) =>
        filter == ExpeditionTimeFilter.Any || (int)filter == (int)time + 1;

    // Weather takes the server's chosen index, not a local random roll.
    internal static int RollWeather(ExpeditionSessionState state)
    {
        var entry = Resolve(state.profileId, state.tier);
        if (entry == null) return -1;
        var weather = entry.weather ?? Array.Empty<ExpeditionWeatherOption>();
        long total = Mathf.Clamp(entry.clearWeight, 0, 1000000);
        foreach (var option in weather)
            if (option != null && Matches(option.time, state.timeOfDay))
                total += Mathf.Clamp(option.weight, 0, 1000000);
        if (total <= 0) return -1;
        var random = new System.Random(Guid.ParseExact(state.floorId, "N").GetHashCode());
        double roll = random.NextDouble() * total;
        roll -= Mathf.Clamp(entry.clearWeight, 0, 1000000);
        if (roll < 0) return -1;
        for (int i = 0; i < weather.Length; i++)
        {
            var option = weather[i];
            if (option == null || !Matches(option.time, state.timeOfDay)) continue;
            roll -= Mathf.Clamp(option.weight, 0, 1000000);
            if (roll < 0) return i;
        }
        return -1;
    }

    public static ExpeditionWeatherOption GetWeather(ExpeditionSessionState state)
    {
        if (!state.IsValid || state.weatherIndex < 0) return null;
        var entry = Resolve(state.profileId, state.tier);
        var list = entry?.weather;
        return list != null && state.weatherIndex < list.Length ? list[state.weatherIndex] : null;
    }

    public static bool TryGetCurrent(out ExpeditionSessionState state)
    {
        state = default;
        var scene = SceneManager.GetActiveScene();
        if (scene.name == ExpeditionScenes.Dungeon && RoomManager.Instance != null &&
            RoomManager.Instance.gameObject.scene == scene && RoomManager.Instance.GenerationComplete)
            state = RoomManager.Instance.CurrentExpedition;
        else if (scene.name == ExpeditionScenes.Encounter && EncounterMapGenerator.Instance != null &&
            EncounterMapGenerator.Instance.gameObject.scene == scene && EncounterMapGenerator.Instance.GenerationComplete)
            state = EncounterMapGenerator.Instance.CurrentExpedition;
        return state.IsValid;
    }

    public static float SafeMultiplier(float value) =>
        float.IsNaN(value) || float.IsInfinity(value) ? 1f : Mathf.Clamp(value, 1f, 20f);

    public static int ScaleExperience(int amount)
    {
        if (amount <= 0 || !TryGetCurrent(out var state) || state.timeOfDay != ExpeditionTimeOfDay.Night)
            return amount;
        var config = Resolve(state.profileId, state.tier);
        double scaled = Math.Min(int.MaxValue, amount * (double)SafeMultiplier(config?.nightExperience ?? 1.2f));
        int whole = (int)Math.Floor(scaled);
        return whole < int.MaxValue && UnityEngine.Random.value < scaled - whole ? whole + 1 : whole;
    }
}
