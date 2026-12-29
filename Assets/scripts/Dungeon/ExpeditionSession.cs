using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Immutable-by-convention value copied into the authoritative dungeon layout.
[Serializable]
public struct ExpeditionSessionState
{
    public string runId;
    public string floorId;
    public string profileId;
    public DungeonTier tier;
    public ExpeditionMode mode;
    public int depth;
    // The logical tier cap stays fixed even after a destination downgrades.
    public DungeonTier startingTier;
    // Current consecutive Depth challenge number. On arrival at the encounter
    // it is the number of completed consecutive Depth floors.
    public int depthStreak;
    public ExpeditionTimeOfDay timeOfDay;
    public int weatherIndex;

    public bool IsValid =>
        Guid.TryParseExact(runId, "N", out Guid run) && run != Guid.Empty &&
        Guid.TryParseExact(floorId, "N", out Guid floor) && floor != Guid.Empty &&
        Enum.IsDefined(typeof(DungeonTier), startingTier) &&
        Enum.IsDefined(typeof(ExpeditionTimeOfDay), timeOfDay) && weatherIndex >= -1 &&
        DungeonExpeditionRoller.IsValidRun(tier, mode, depth) &&
        (int)tier <= (int)startingTier &&
        (mode == ExpeditionMode.Normal ? depthStreak == 0 :
            tier == DungeonTier.T3 && startingTier == DungeonTier.T3 &&
            depthStreak >= 1 && depthStreak <= depth);

    public int RunDepth => depth;
    public int DepthStreak => IsValid && mode == ExpeditionMode.Depth ? depthStreak : 0;
    // Actual scaling uses the streak, NEVER the total run depth.
    public int ScalingDepth => DepthStreak;
    public bool IsDepthMode => IsValid && mode == ExpeditionMode.Depth;
    public int PoolDepth => IsDepthMode ? depthStreak : 1;

    internal static ExpeditionSessionState First(QuestDungeonProfile profile,
        DungeonTier tier, ExpeditionMode mode, ExpeditionTimeOfDay time = ExpeditionTimeOfDay.Day)
    {
        var state = new ExpeditionSessionState
        {
            runId = Guid.NewGuid().ToString("N"),
            floorId = Guid.NewGuid().ToString("N"),
            profileId = profile != null ? profile.profileId : "",
            tier = tier,
            startingTier = tier,
            mode = mode,
            depth = 1,
            depthStreak = mode == ExpeditionMode.Depth ? 1 : 0,
            timeOfDay = profile == null || profile.RequiresStoryAccess ? ExpeditionTimeOfDay.Day : time,
            weatherIndex = -1
        };
        state.weatherIndex = ExpeditionGameplayCatalog.RollWeather(state);
        return state;
    }

    internal bool TryNext(QuestDungeonProfile target, DungeonTier targetTier,
        ExpeditionMode targetMode, out ExpeditionSessionState next)
    {
        next = default;
        if (!IsValid || target == null || !target.IsValidId || target.RequiresStoryAccess ||
            depth == int.MaxValue || !Enum.IsDefined(typeof(DungeonTier), targetTier) ||
            (int)targetTier > (int)startingTier ||
            !target.SupportsExpedition(targetTier, targetMode))
            return false;

        // Only the special same-biome portal may continue Depth. Once a player
        // chooses Normal, re-entry into Depth is impossible during this run.
        if (targetMode == ExpeditionMode.Depth)
        {
            if (!IsDepthMode || targetTier != DungeonTier.T3 ||
                target.profileId != profileId || depthStreak == int.MaxValue)
                return false;
        }
        else if (targetMode != ExpeditionMode.Normal)
            return false;

        next = this;
        next.floorId = Guid.NewGuid().ToString("N");
        next.profileId = target.profileId;
        next.tier = targetTier;
        next.mode = targetMode;
        next.depth = depth + 1;
        next.depthStreak = targetMode == ExpeditionMode.Depth ? depthStreak + 1 : 0;
        next.weatherIndex = ExpeditionGameplayCatalog.RollWeather(next);
        return next.IsValid;
    }

    public override string ToString() =>
        IsValid ? $"{profileId} | {tier} | {mode} | Depth {depth} | Cap {startingTier} | Streak {DepthStreak}"
            : "No active expedition";
}

// Host-only, one-shot handoff. No persistent save, no player-supplied values.
// The actual authoritative session in DungeonMap is part of RoomManager's layout.
public static class ExpeditionSession
{
    private static NetworkManager owner;
    private static ExpeditionSessionState pending;
    private static string destination;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => CancelPending();

    internal static bool TryPrepareStart(QuestDungeonProfile profile, DungeonTier tier,
        ExpeditionMode mode, string sceneName, ExpeditionTimeOfDay time = ExpeditionTimeOfDay.Day)
    {
        if (!Enum.IsDefined(typeof(ExpeditionTimeOfDay), time) || !CanPrepare("MapaHUB", sceneName)) return false;
        if (profile == null)
        {
            if (tier != DungeonTier.T1 || mode != ExpeditionMode.Normal) return false;
        }
        else if (!profile.IsValidId || !profile.SupportsExpedition(tier, mode))
            return false;

        Stage(ExpeditionSessionState.First(profile, tier, mode, time), sceneName);
        return true;
    }

    // EncounterMap-to-DungeonMap handoff. Does not spend a ticket.
    internal static bool TryPrepareNext(ExpeditionSessionState current, QuestDungeonProfile target,
        DungeonTier targetTier, ExpeditionMode targetMode, out ExpeditionSessionState next)
    {
        next = default;
        if (!CanPrepare("EncounterMap", "DungeonMap") ||
            !current.TryNext(target, targetTier, targetMode, out next) ||
            !HUBSaveSystem.IsMapTierUnlocked(target, next.tier))
            return false;
        Stage(next, "DungeonMap");
        return true;
    }

    private static bool CanPrepare(string source, string target)
    {
        NetworkManager manager = NetworkManager.Singleton;
        return manager != null && manager.IsServer && manager.IsListening &&
            SceneManager.GetActiveScene().name == source && target == "DungeonMap";
    }

    private static void Stage(ExpeditionSessionState state, string sceneName)
    {
        CancelPending();
        owner = NetworkManager.Singleton;
        pending = state;
        destination = sceneName;
        owner.OnServerStopped += OnServerStopped;
    }

    private static void OnServerStopped(bool wasHost) => CancelPending();

    internal static void CancelPending()
    {
        if (owner != null) owner.OnServerStopped -= OnServerStopped;
        owner = null;
        pending = default;
        destination = null;
    }

    internal static bool TryConsumeDungeon(string sceneName, string profileId,
        out ExpeditionSessionState state)
    {
        state = default;
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsServer || manager != owner || destination != sceneName)
            return false;

        ExpeditionSessionState candidate = pending;
        CancelPending();
        if (!candidate.IsValid || candidate.profileId != (profileId ?? ""))
        {
            Debug.LogError("[Expedition] Prepared profile mismatch. Run metadata discarded.");
            return false;
        }
        state = candidate;
        return true;
    }
}
