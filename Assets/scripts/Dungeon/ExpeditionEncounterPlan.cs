using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public class ExpeditionEncounterPlan
{
    public ExpeditionSessionState session;
    public string encounterId;
    public string[] nextMapIds = Array.Empty<string>();
    public DungeonTier[] nextMapTiers = Array.Empty<DungeonTier>();
    public bool hasDepthPortal;

    public const int DepthPortalSlot = 3;

    private struct WeightedChoice
    {
        public QuestDungeonProfile profile;
        public DungeonTier tier;
        public double weight;
    }

    private static bool TryChooseTier(QuestDungeonProfile target, ExpeditionSessionState session,
        Func<QuestDungeonProfile, DungeonTier, bool> isRegistered, out DungeonTier tier)
    {
        tier = default;
        if (target == null || !target.IsValidId || target.RequiresStoryAccess ||
            !target.TryValidateGenerationOverrides(out _) ||
            !HUBSaveSystem.TryGetMapProgress(target, out MapCompletionCounts counts))
            return false;

        // The current floor is credited on encounter arrival, before any portal
        // can be used. Forecast that single clear for the source biome only;
        // actual unlock and successful save are rechecked at departure.
        long t1 = counts.Tier1;
        long t2 = counts.Tier2;
        if (target.profileId == session.profileId)
        {
            if (session.tier == DungeonTier.T1 && t1 < long.MaxValue) t1++;
            if (session.tier == DungeonTier.T2 && t2 < long.MaxValue) t2++;
        }

        // A map can always downgrade to its highest unlocked eligible tier;
        // it cannot exceed the tier originally selected at the station.
        for (int value = (int)session.startingTier; value >= (int)DungeonTier.T1; value--)
        {
            var candidate = (DungeonTier)value;
            if (target.SupportsExpedition(candidate, ExpeditionMode.Normal) &&
                target.IsTierUnlocked(candidate, t1, t2) &&
                (isRegistered == null || isRegistered(target, candidate)))
            {
                tier = candidate;
                return true;
            }
        }
        return false;
    }

    private static void RollNormalChoices(QuestDungeonProfile source, ExpeditionSessionState session,
        System.Random random, Func<QuestDungeonProfile, DungeonTier, bool> isRegistered,
        out string[] ids, out DungeonTier[] tiers)
    {
        ids = Array.Empty<string>();
        tiers = Array.Empty<DungeonTier>();
        if (source.nextDungeonPool == null || session.depth == int.MaxValue) return;

        var choices = new List<WeightedChoice>();
        double total = 0;
        foreach (var entry in source.nextDungeonPool)
        {
            // Filters refer to the current source dungeon, not the rolled destination.
            if (entry == null || entry.filter == null ||
                !entry.filter.Allows(session.tier, session.mode, session.PoolDepth) ||
                !TryChooseTier(entry.mapProfile, session, isRegistered, out var tier))
                continue;
            double weight = entry.filter.weight;
            if (double.IsNaN(weight) || double.IsInfinity(weight) || weight <= 0) continue;
            choices.Add(new WeightedChoice { profile = entry.mapProfile, tier = tier, weight = weight });
            total += weight;
        }
        if (choices.Count == 0 || total <= 0 || double.IsInfinity(total)) return;

        ids = new string[3];
        tiers = new DungeonTier[3];
        for (int slot = 0; slot < 3; slot++)
        {
            double roll = random.NextDouble() * total;
            WeightedChoice chosen = choices[choices.Count - 1];
            foreach (var choice in choices)
            {
                roll -= choice.weight;
                if (roll < 0)
                {
                    chosen = choice;
                    break;
                }
            }
            // Independent choices intentionally permit duplicates.
            ids[slot] = chosen.profile.profileId;
            tiers[slot] = chosen.tier;
        }
    }

    public string DescribeDestinations()
    {
        var labels = new List<string>();
        if (nextMapIds != null && nextMapTiers != null)
            for (int i = 0; i < Math.Min(nextMapIds.Length, nextMapTiers.Length); i++)
                labels.Add(nextMapIds[i] + " " + nextMapTiers[i] + " Normal");
        if (hasDepthPortal)
            labels.Add(session.profileId + " T3 Depth (Streak " + (session.depthStreak + 1) + ")");
        labels.Add("Extract to HUB");
        return string.Join(", ", labels);
    }

    // Server rolls exactly once from the source biome, not all available profiles.
    internal static bool TryRoll(QuestDungeonProfile source, ExpeditionSessionState session,
        System.Random random, out ExpeditionEncounterPlan plan, out string reason,
        Func<QuestDungeonProfile, DungeonTier, bool> isRegistered = null)
    {
        plan = null;
        reason = null;
        if (random == null || source == null || source.RequiresStoryAccess || !source.IsValidId ||
            !session.IsValid || session.profileId != source.profileId ||
            !source.SupportsExpedition(session.tier, session.mode))
        {
            reason = "No eligible ordinary expedition.";
            return false;
        }

        EncounterProfile encounter = DungeonExpeditionRoller.RollEncounter(source,
            session.tier, session.mode, session.PoolDepth, random);
        if (encounter == null || !encounter.IsValid)
        {
            reason = "No eligible encounter in " + source.DisplayName + ".";
            return false;
        }

        RollNormalChoices(source, session, random, isRegistered, out var ids, out var tiers);
        bool hasDepth = session.IsDepthMode && session.depth < int.MaxValue &&
            session.depthStreak < int.MaxValue;
        var candidate = new ExpeditionEncounterPlan
        {
            session = session,
            encounterId = encounter.encounterId,
            nextMapIds = ids,
            nextMapTiers = tiers,
            hasDepthPortal = hasDepth
        };
        if (!TryResolve(source, candidate, out _, out _, out reason)) return false;
        plan = candidate;
        return true;
    }

    // Clients use this exact plan and resolve assets; no random calls or save reads.
    internal static bool TryResolve(QuestDungeonProfile source, ExpeditionEncounterPlan plan,
        out EncounterProfile encounter, out QuestDungeonProfile[] nextMaps, out string reason)
    {
        encounter = null;
        nextMaps = null;
        reason = "Invalid encounter plan.";
        if (source == null || !source.IsValidId || source.RequiresStoryAccess ||
            plan == null || !plan.session.IsValid || plan.session.profileId != source.profileId ||
            !source.SupportsExpedition(plan.session.tier, plan.session.mode) ||
            string.IsNullOrEmpty(plan.encounterId) ||
            plan.nextMapIds == null || (plan.nextMapIds.Length != 0 && plan.nextMapIds.Length != 3) ||
            plan.nextMapTiers == null || plan.nextMapTiers.Length != plan.nextMapIds.Length ||
            plan.hasDepthPortal != (plan.session.IsDepthMode && plan.session.depth < int.MaxValue &&
                plan.session.depthStreak < int.MaxValue))
            return false;

        if (source.encounterPool != null)
            foreach (var entry in source.encounterPool)
            {
                if (entry == null || entry.encounter == null ||
                    entry.encounter.encounterId != plan.encounterId) continue;
                if (encounter != null && encounter != entry.encounter)
                {
                    reason = "Duplicate encounter ID in source profile.";
                    return false;
                }
                encounter = entry.encounter;
            }

        if (encounter == null || !encounter.IsValid ||
            !encounter.roomPrefab.TryGetComponent<EncounterRoomLayout>(out var room))
        {
            reason = "Encounter room prefab needs EncounterRoomLayout.";
            return false;
        }
        if (!room.TryValidate(plan.hasDepthPortal, out reason)) return false;
        if (encounter.roomPrefab.GetComponentInChildren<NetworkObject>(true) != null)
        {
            reason = "Encounter room geometry cannot contain NetworkObjects.";
            return false;
        }

        nextMaps = new QuestDungeonProfile[plan.nextMapIds.Length];
        for (int i = 0; i < nextMaps.Length; i++)
        {
            QuestDungeonProfile target = null;
            if (source.nextDungeonPool != null)
                foreach (var entry in source.nextDungeonPool)
                {
                    if (entry == null || entry.mapProfile == null ||
                        entry.mapProfile.profileId != plan.nextMapIds[i]) continue;
                    if (target != null && target != entry.mapProfile)
                    {
                        reason = "Duplicate map profile ID in source next dungeon pool.";
                        return false;
                    }
                    target = entry.mapProfile;
                }
            DungeonTier targetTier = plan.nextMapTiers[i];
            if (target == null || !target.IsValidId || target.RequiresStoryAccess ||
                !Enum.IsDefined(typeof(DungeonTier), targetTier) ||
                (int)targetTier > (int)plan.session.startingTier ||
                !target.SupportsExpedition(targetTier, ExpeditionMode.Normal) ||
                !target.TryValidateGenerationOverrides(out reason))
            {
                if (string.IsNullOrEmpty(reason)) reason = "Unknown next dungeon profile.";
                return false;
            }
            nextMaps[i] = target;
        }

        reason = null;
        return true;
    }
}

// One-shot host handoff. The next transition step will call this only after
// validating the exit and locking inventories. It neither loads a scene nor credits a clear.
internal static class ExpeditionEncounterTransfer
{
    private static NetworkManager owner;
    private static ExpeditionEncounterPlan pending;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Cancel();

    internal static bool TryPrepare(RoomManager rooms, out string reason)
    {
        reason = "Encounter departure is not available.";
        var manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsListening || !manager.IsServer ||
            SceneManager.GetActiveScene().name != "DungeonMap" ||
            rooms == null || !rooms.IsSpawned || !rooms.IsServer || !rooms.GenerationComplete)
            return false;

        Cancel(); // Never keep a stale plan after a failed reroll.
        if (!DungeonObjectiveDirector.CanExit(rooms, out _, out reason)) return false;
        var random = new System.Random(UnityEngine.Random.Range(1, int.MaxValue));
        if (!ExpeditionEncounterPlan.TryRoll(rooms.ActiveDungeonProfile,
            rooms.CurrentExpedition, random, out var plan, out reason, rooms.IsRegisteredTier)) return false;

        owner = manager;
        pending = plan;
        owner.OnServerStopped += OnServerStopped;
        return true;
    }

    private static void OnServerStopped(bool wasHost) => Cancel();

    internal static void Cancel()
    {
        if (owner != null) owner.OnServerStopped -= OnServerStopped;
        owner = null;
        pending = null;
    }

    internal static bool TryConsume(string sceneName, out ExpeditionEncounterPlan plan)
    {
        plan = null;
        var manager = NetworkManager.Singleton;
        if (manager == null || manager != owner || !manager.IsServer ||
            sceneName != "EncounterMap" || pending == null) return false;
        plan = pending;
        Cancel();
        return true;
    }
}
