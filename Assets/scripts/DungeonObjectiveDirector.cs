using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public enum DungeonObjectiveStatus : byte { Waiting, Disabled, Active, Complete, Failed }

[RequireComponent(typeof(NetworkObject))]
[DisallowMultipleComponent]
public sealed class DungeonObjectiveDirector : NetworkBehaviour
{
    public static DungeonObjectiveDirector Instance { get; private set; }
    public readonly NetworkVariable<DungeonObjectiveStatus> Status = new();
    public readonly NetworkVariable<FixedString128Bytes> Title = new();
    public readonly NetworkVariable<int> Progress = new();
    public readonly NetworkVariable<int> Required = new();
    public readonly NetworkVariable<DungeonObjectiveKind> Kind = new();
    private readonly HashSet<DungeonObjectiveInteractable> interactables = new();
    private readonly HashSet<Mob2D> mobs = new();
    private readonly List<Transform> bossPoints = new();
    private readonly List<DungeonBossRule> pendingBosses = new();
    private float started;
    private float nextCheck;
    private ExpeditionSessionState session;

    public override void OnNetworkSpawn()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("[Dungeon Objective] More than one director.", this);
            return;
        }
        Instance = this;
        if (IsServer) StartCoroutine(Initialize());
    }

    private IEnumerator Initialize()
    {
        while (IsSpawned && IsServer && (RoomManager.Instance == null ||
            RoomManager.Instance.gameObject.scene != gameObject.scene || !RoomManager.Instance.GenerationComplete))
            yield return null;
        if (!IsSpawned || !IsServer) yield break;
        var rooms = RoomManager.Instance;
        if (rooms == null) yield break;
        session = rooms.CurrentExpedition;
        if (!session.IsValid || rooms.ActiveDungeonProfile == null || rooms.ActiveDungeonProfile.RequiresStoryAccess)
        { Status.Value = DungeonObjectiveStatus.Disabled; yield break; }

        var config = ExpeditionGameplayCatalog.Resolve(session.profileId, session.tier);
        if (config == null) { Status.Value = DungeonObjectiveStatus.Disabled; yield break; }

        // Scan only once, after synchronized geometry has been fully generated.
        List<Transform> points = new();
        foreach (var p in FindObjectsByType<DungeonObjectiveSpawnPoint>(FindObjectsSortMode.None))
        {
            if (p.gameObject.scene != gameObject.scene) continue;
            if (p.kind == DungeonMarkerKind.Boss) bossPoints.Add(p.transform);
            else points.Add(p.transform);
        }
        // Reject overlapping markers; use only distinct world positions.
        RemoveClose(points, null);
        RemoveClose(bossPoints, points);
        var random = new System.Random(Guid.ParseExact(session.floorId, "N").GetHashCode() ^ 0x57f32);
        Shuffle(points, random);
        Shuffle(bossPoints, random);
        started = Time.time;

        if (config.requireObjective)
        {
            var valid = new List<DungeonObjectiveOption>();
            long weight = 0;
            foreach (var option in config.objectives ?? Array.Empty<DungeonObjectiveOption>())
            {
                if (option == null || option.amount < 1 || option.amount > 100 ||
                    option.targetPrefab == null || option.targetPrefab.GetComponent<NetworkObject>() == null ||
                    !Enum.IsDefined(typeof(DungeonObjectiveKind), option.kind)) continue;
                bool kill = option.kind == DungeonObjectiveKind.Kill || option.kind == DungeonObjectiveKind.Boss;
                var pool = option.kind == DungeonObjectiveKind.Boss ? bossPoints : points;
                if (option.amount > pool.Count || (kill
                    ? option.targetPrefab.GetComponent<Mob2D>() == null
                    : option.targetPrefab.GetComponent<DungeonObjectiveInteractable>() == null)) continue;
                valid.Add(option);
                weight += Mathf.Clamp(option.weight, 1, 1000000);
            }
            if (valid.Count == 0) { Fail("No feasible objective or not enough distinct markers."); yield break; }
            double roll = random.NextDouble() * weight;
            DungeonObjectiveOption chosen = valid[valid.Count - 1];
            foreach (var option in valid)
            {
                roll -= Mathf.Clamp(option.weight, 1, 1000000);
                if (roll < 0) { chosen = option; break; }
            }
            string title = string.IsNullOrWhiteSpace(chosen.title) ? chosen.kind.ToString() : chosen.title;
            if (System.Text.Encoding.UTF8.GetByteCount(title) > 125) title = chosen.kind.ToString();
            Title.Value = new FixedString128Bytes(title);
            Required.Value = chosen.amount;
            Progress.Value = 0;
            Kind.Value = chosen.kind;
            var targetPoints = chosen.kind == DungeonObjectiveKind.Boss ? bossPoints : points;
            for (int i = 0; i < chosen.amount; i++)
            {
                var point = targetPoints[targetPoints.Count - 1];
                targetPoints.RemoveAt(targetPoints.Count - 1);
                var target = Spawn(chosen.targetPrefab, point);
                if (target == null) { Fail("Target spawn failed; check GameNetworkPrefabs."); yield break; }
                if (chosen.kind == DungeonObjectiveKind.Kill || chosen.kind == DungeonObjectiveKind.Boss)
                {
                    var mob = target.GetComponent<Mob2D>();
                    mobs.Add(mob);
                    mob.Died += OnTargetDied;
                }
                else interactables.Add(target.GetComponent<DungeonObjectiveInteractable>());
            }
            Status.Value = DungeonObjectiveStatus.Active;
        }
        else Status.Value = DungeonObjectiveStatus.Disabled;

        foreach (var rule in config.bosses ?? Array.Empty<DungeonBossRule>())
        {
            if (rule == null || rule.bossPrefab == null ||
                rule.bossPrefab.GetComponent<Mob2D>() == null ||
                rule.bossPrefab.GetComponent<NetworkObject>() == null ||
                !ExpeditionGameplayCatalog.Matches(rule.time, session.timeOfDay) ||
                session.DepthStreak < rule.minimumDepthStreak || rule.chance <= 0 ||
                random.NextDouble() * 100 >= rule.chance) continue;
            pendingBosses.Add(rule);
        }
    }

    private static void RemoveClose(List<Transform> points, List<Transform> other)
    {
        for (int i = points.Count - 1; i >= 0; i--)
        {
            bool close = false;
            for (int j = 0; j < i; j++)
                if (Vector2.Distance(points[i].position, points[j].position) < 1.5f) { close = true; break; }
            if (!close && other != null)
                foreach (var p in other)
                    if (Vector2.Distance(points[i].position, p.position) < 1.5f) { close = true; break; }
            if (close) points.RemoveAt(i);
        }
    }

    private static void Shuffle<T>(List<T> list, System.Random random)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            T value = list[i]; list[i] = list[j]; list[j] = value;
        }
    }

    private NetworkObject Spawn(GameObject prefab, Transform point)
    {
        GameObject obj = null;
        try
        {
            obj = Instantiate(prefab, point.position, point.rotation);
            var net = obj.GetComponent<NetworkObject>();
            net.Spawn(true);
            return net.IsSpawned ? net : null;
        }
        catch (Exception ex)
        {
            Debug.LogError("[Dungeon Objective] " + ex.Message, this);
            if (obj != null)
            {
                var net = obj.GetComponent<NetworkObject>();
                if (net != null && net.IsSpawned) net.Despawn(true);
                else Destroy(obj);
            }
            return null;
        }
    }

    internal void TryConsume(DungeonObjectiveInteractable target)
    {
        if (!IsServer || !IsSpawned || Status.Value != DungeonObjectiveStatus.Active ||
            target == null || !target.IsSpawned || !interactables.Remove(target)) return;
        Advance();
        target.NetworkObject.Despawn(true);
    }

    private void OnTargetDied(Mob2D mob)
    {
        if (!IsServer || Status.Value != DungeonObjectiveStatus.Active || !mobs.Remove(mob)) return;
        mob.Died -= OnTargetDied;
        Advance();
    }

    private void Advance()
    {
        Progress.Value = Mathf.Min(Required.Value, Progress.Value + 1);
        if (Progress.Value == Required.Value) Status.Value = DungeonObjectiveStatus.Complete;
    }

    private void Fail(string reason)
    {
        Status.Value = DungeonObjectiveStatus.Failed;
        Debug.LogError("[Dungeon Objective] " + reason, this);
    }

    private void Update()
    {
        if (!IsServer || !IsSpawned || Status.Value == DungeonObjectiveStatus.Waiting ||
            Status.Value == DungeonObjectiveStatus.Failed || HubReturnPortal.ReturnInProgress ||
            Time.time < nextCheck) return;
        nextCheck = Time.time + 0.25f;
        if (Status.Value == DungeonObjectiveStatus.Active)
        {
            foreach (var mob in mobs)
                if (mob == null || !mob.IsSpawned) { Fail("Required enemy disappeared without a confirmed kill."); return; }
            foreach (var target in interactables)
                if (target == null || !target.IsSpawned) { Fail("Required objective disappeared."); return; }
        }
        for (int i = pendingBosses.Count - 1; i >= 0; i--)
        {
            var rule = pendingBosses[i];
            bool trigger = rule.trigger == DungeonBossTrigger.OnEntry ||
                (rule.trigger == DungeonBossTrigger.ObjectiveProgress && Progress.Value >= Mathf.Max(1, rule.requiredProgress)) ||
                (rule.trigger == DungeonBossTrigger.ObjectiveComplete && Status.Value == DungeonObjectiveStatus.Complete) ||
                (rule.trigger == DungeonBossTrigger.AfterSeconds && Time.time - started >= Mathf.Max(0, rule.seconds));
            if (!trigger) continue;
            pendingBosses.RemoveAt(i);
            if (bossPoints.Count == 0) { Debug.LogWarning("[Dungeon Boss] No free boss marker.", this); continue; }
            var point = bossPoints[bossPoints.Count - 1]; bossPoints.RemoveAt(bossPoints.Count - 1);
            Spawn(rule.bossPrefab, point);
        }
    }

    internal static bool CanExit(RoomManager rooms, out bool configurationFailure, out string reason)
    {
        configurationFailure = false;
        reason = "";
        if (rooms == null || !rooms.GenerationComplete)
        { reason = "Wait for dungeon generation."; return false; }
        if (!rooms.CurrentExpedition.IsValid || rooms.ActiveDungeonProfile == null ||
            rooms.ActiveDungeonProfile.RequiresStoryAccess) return true;
        var config = ExpeditionGameplayCatalog.Resolve(rooms.CurrentExpedition.profileId, rooms.CurrentExpedition.tier);
        if (config == null || !config.requireObjective) return true;
        var director = Instance;
        if (director == null || !director.IsSpawned || director.gameObject.scene != rooms.gameObject.scene ||
            director.Status.Value == DungeonObjectiveStatus.Failed ||
            director.Status.Value == DungeonObjectiveStatus.Disabled)
        { configurationFailure = true; reason = "Dungeon objective configuration error (no map clear)."; return false; }
        if (director.Status.Value == DungeonObjectiveStatus.Complete) return true;
        reason = director.Status.Value == DungeonObjectiveStatus.Waiting ? "Wait for dungeon objective." :
            director.Title.Value.ToString() + ": " + director.Progress.Value + "/" + director.Required.Value;
        return false;
    }

    public override void OnNetworkDespawn()
    {
        StopAllCoroutines();
        foreach (var mob in mobs) if (mob != null) mob.Died -= OnTargetDied;
        mobs.Clear(); interactables.Clear(); bossPoints.Clear(); pendingBosses.Clear();
        if (Instance == this) Instance = null;
        base.OnNetworkDespawn();
    }
}
