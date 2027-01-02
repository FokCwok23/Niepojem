using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode.Components;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
[DisallowMultipleComponent]
public class EncounterMapGenerator : NetworkBehaviour
{
    [Tooltip("Register every ordinary QuestDungeonProfile that can lead to this scene.")]
    [SerializeField] private QuestDungeonProfile[] availableProfiles = Array.Empty<QuestDungeonProfile>();

    [Header("Network portal prefabs (register in Network Prefabs)")]
    [SerializeField] private GameObject nextDungeonPortalPrefab;
    [SerializeField] private GameObject extractionPortalPrefab;
    [Tooltip("Optional special Depth portal prefab; empty uses Next Dungeon Portal Prefab.")]
    [SerializeField] private GameObject depthPortalPrefab;
    [Serializable]
    private sealed class BiomePortalColor
    {
        public QuestDungeonProfile mapProfile;
        [ColorUsage(false, false)] public Color color = Color.white;
    }

    [Header("Debug / Portal biome colors")]
    [SerializeField] private bool tintPortalsByBiome = true;
    [Tooltip("Overrides by destination map profile. All tiers use the same biome color.")]
    [SerializeField] private BiomePortalColor[] biomePortalColors = Array.Empty<BiomePortalColor>();

    // Only the host resolves the tint from the frozen encounter route.
    // 0 is no override; the highest byte is a flag, the other bytes are RGB.
    internal uint GetPortalBiomeTint(int slot)
    {
        if (!IsServer || !tintPortalsByBiome ||
            !TryGetNextChoice(slot, out var map, out _, out _)) return 0u;

        Color color;
        foreach (var entry in biomePortalColors ?? Array.Empty<BiomePortalColor>())
        {
            if (entry == null || entry.mapProfile != map) continue;
            return PackPortalColor(entry.color);
        }

        string id = (map.profileId ?? "").Trim().ToLowerInvariant();
        switch (id)
        {
            case "forest":
            case "map_forest":
                color = new Color32(82, 220, 100, 255);
                break;
            case "cave":
            case "map_cave":
                color = new Color32(166, 105, 240, 255);
                break;
            default:
                // Deterministic hue for new maps without an Inspector override.
                uint hash = 2166136261u;
                foreach (char c in id) hash = unchecked((hash ^ c) * 16777619u);
                color = Color.HSVToRGB((hash % 360u) / 360f, .68f, .95f);
                break;
        }
        return PackPortalColor(color);
    }

    private static uint PackPortalColor(Color color)
    {
        Color32 rgb = color;
        return 0x01000000u | ((uint)rgb.r << 16) | ((uint)rgb.g << 8) | rgb.b;
    }

    public static EncounterMapGenerator Instance { get; private set; }
    public bool PortalsReady { get; private set; }
    public bool ArrivalConfirmed { get; private set; }
    public bool CompletionRecorded { get; private set; }
    private QuestDungeonProfile sourceProfile;
    private readonly List<NetworkObject> spawnedPortals = new List<NetworkObject>();

    [Header("Room placement")]
    [SerializeField] private Transform roomOrigin;

    // Host plan: actual normal destination tiers and optional continued Depth route.
    private readonly NetworkVariable<FixedString4096Bytes> synchronizedPlan =
        new NetworkVariable<FixedString4096Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private GameObject instance;
    public bool GenerationComplete { get; private set; }
    public ExpeditionSessionState CurrentExpedition { get; private set; }
    public EncounterProfile CurrentEncounter { get; private set; }
    public EncounterRoomLayout RoomLayout { get; private set; }
    private QuestDungeonProfile[] destinations = Array.Empty<QuestDungeonProfile>();
    private DungeonTier[] destinationTiers = Array.Empty<DungeonTier>();
    public bool HasDepthPortal { get; private set; }

    public QuestDungeonProfile GetNextMap(int slot) =>
        TryGetNextChoice(slot, out var map, out _, out _) ? map : null;

    // Server freezes the rolled route and tier at portal creation. Clients use
    // the same synchronized plan, never the local HUB save.
    public bool TryGetNextChoice(int slot, out QuestDungeonProfile map,
        out DungeonTier tier, out ExpeditionMode mode)
    {
        map = null;
        tier = default;
        mode = ExpeditionMode.Normal;
        if (!GenerationComplete) return false;
        if (slot == ExpeditionEncounterPlan.DepthPortalSlot && HasDepthPortal)
        {
            map = sourceProfile;
            tier = DungeonTier.T3;
            mode = ExpeditionMode.Depth;
            return map != null && CurrentExpedition.IsDepthMode;
        }
        if (slot < 0 || slot >= destinations.Length || slot >= destinationTiers.Length) return false;
        map = destinations[slot];
        tier = destinationTiers[slot];
        return map != null;
    }
    public Transform PlayerSpawnPoint => RoomLayout != null ? RoomLayout.playerSpawnPoint : null;

    public override void OnNetworkSpawn()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("[EncounterMap] Only one generator is allowed.", this);
            return;
        }
        Instance = this;
        if (IsServer)
        {
            if (!ExpeditionEncounterTransfer.TryConsume(gameObject.scene.name, out var plan))
            {
                Debug.LogWarning("[EncounterMap] No prepared encounter. Enter through a dungeon exit.", this);
                return;
            }

            string json = JsonUtility.ToJson(plan);
            if (System.Text.Encoding.UTF8.GetByteCount(json) > 4000)
            {
                Debug.LogError("[EncounterMap] Plan too large.", this);
                return;
            }

            if (TryBuild(plan))
            {
                synchronizedPlan.Value = new FixedString4096Bytes(json);
                StartCoroutine(SpawnPortals());
            }
        }
        else
        {
            synchronizedPlan.OnValueChanged += OnPlanChanged;
            TryReadPlan(synchronizedPlan.Value);
        }
    }

    private void OnPlanChanged(FixedString4096Bytes previous, FixedString4096Bytes current)
        => TryReadPlan(current);

    private void TryReadPlan(FixedString4096Bytes value)
    {
        if (GenerationComplete || value.Length == 0) return;
        try
        {
            TryBuild(JsonUtility.FromJson<ExpeditionEncounterPlan>(value.ToString()));
        }
        catch (Exception exception)
        {
            Debug.LogError("[EncounterMap] Invalid synchronized plan: " + exception, this);
        }
    }

    private bool TryBuild(ExpeditionEncounterPlan plan)
    {
        if (GenerationComplete || plan == null) return false;

        QuestDungeonProfile source = null;
        foreach (var profile in availableProfiles ?? Array.Empty<QuestDungeonProfile>())
        {
            if (profile == null || profile.profileId != plan.session.profileId) continue;
            if (source != null && source != profile)
            {
                Debug.LogError("[EncounterMap] Duplicate source profile ID.", this);
                return false;
            }
            source = profile;
        }

        if (!ExpeditionEncounterPlan.TryResolve(source, plan, out var encounter,
            out var maps, out string reason))
        {
            Debug.LogError("[EncounterMap] " + reason, this);
            return false;
        }

        Transform origin = roomOrigin != null ? roomOrigin : transform;
        instance = Instantiate(encounter.roomPrefab, origin.position, origin.rotation);
        instance.name = "Encounter_" + encounter.encounterId;
        // A dynamically instantiated, non-network room belongs to EncounterMap.
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(instance, gameObject.scene);
        RoomLayout = instance.GetComponent<EncounterRoomLayout>();
        sourceProfile = source;
        CurrentExpedition = plan.session;
        CurrentEncounter = encounter;
        destinations = maps;
        destinationTiers = plan.nextMapTiers;
        HasDepthPortal = plan.hasDepthPortal;
        GenerationComplete = true;
        if (IsClient) StartCoroutine(SpawnLocalPlayer());
        Debug.Log("[EncounterMap] " + encounter.DisplayName + " | " + CurrentExpedition +
            " | next: " + plan.DescribeDestinations(), this);
        return true;
    }

#if UNITY_EDITOR
    [ContextMenu("Debug/Validate Encounter Setup")]
    private void DebugValidateSetup()
    {
        if (!ValidPortal(extractionPortalPrefab) || !ValidPortal(nextDungeonPortalPrefab) ||
            (depthPortalPrefab != null && !ValidPortal(depthPortalPrefab)))
        {
            Debug.LogError("[EncounterMap] Assign valid extraction and next-dungeon portal prefabs.", this);
            return;
        }
        var profiles = availableProfiles ?? Array.Empty<QuestDungeonProfile>();
        if (profiles.Length == 0)
        {
            Debug.LogError("[EncounterMap] Available Profiles is empty.", this);
            return;
        }
        bool ok = true;
        var ids = new HashSet<string>();
        foreach (var profile in profiles)
        {
            if (profile == null || !profile.IsValidId || profile.RequiresStoryAccess || !ids.Add(profile.profileId))
            {
                Debug.LogError("[EncounterMap] Invalid or duplicate logical map profile.", this);
                ok = false;
                continue;
            }
            if (profile.encounterPool == null) continue;
            foreach (var entry in profile.encounterPool)
            {
                if (entry == null || entry.encounter == null || !entry.encounter.IsValid ||
                    !entry.encounter.roomPrefab.TryGetComponent<EncounterRoomLayout>(out var room))
                {
                    Debug.LogError("[EncounterMap] " + profile.DisplayName +
                        ": encounter prefab needs EncounterRoomLayout on root.", this);
                    ok = false;
                    continue;
                }
                bool needsDepth = profile.SupportsExpedition(DungeonTier.T3, ExpeditionMode.Depth) &&
                    entry.filter != null && entry.filter.Allows(DungeonTier.T3, ExpeditionMode.Depth,
                        int.MaxValue);
                if (!room.TryValidate(needsDepth, out string reason))
                {
                    Debug.LogError("[EncounterMap] " + profile.DisplayName + ": " + reason, this);
                    ok = false;
                }
                if (entry.encounter.roomPrefab.GetComponentInChildren<NetworkObject>(true) != null)
                {
                    Debug.LogError("[EncounterMap] NetworkObject inside encounter geometry.", this);
                    ok = false;
                }
            }
        }
        if (ok) Debug.Log("[EncounterMap] Setup references OK. Check Network Prefabs registration and Build Profiles.", this);
    }
#endif

    private static bool ValidPortal(GameObject prefab) => prefab != null &&
        prefab.GetComponent<HubReturnPortal>() != null &&
        prefab.GetComponent<PortalReadySystem>() != null &&
        prefab.GetComponent<NetworkObject>() != null &&
        prefab.GetComponent<DungeonPortal>() == null;

    private IEnumerator SpawnPortals()
    {
        // Let NGO finish spawning scene NetworkObjects before dynamic portals.
        yield return null;
        if (!IsServer || !IsSpawned || !GenerationComplete) yield break;
        GameObject depthPrefab = depthPortalPrefab != null ? depthPortalPrefab : nextDungeonPortalPrefab;
        if (!ValidPortal(extractionPortalPrefab) ||
            (destinations.Length > 0 && !ValidPortal(nextDungeonPortalPrefab)) ||
            (HasDepthPortal && !ValidPortal(depthPrefab)))
        {
            Debug.LogError("[EncounterMap] Assign valid network portal prefab(s) with HubReturnPortal and PortalReadySystem.", this);
            yield break;
        }

        bool success = true;
        try
        {
            for (int i = 0; i < destinations.Length; i++)
            {
                var target = destinations[i];
                SpawnPortal(nextDungeonPortalPrefab, RoomLayout.GetNextPortal(i), i,
                    target.DisplayName + " " + destinationTiers[i] + " / Normal");
            }
            if (HasDepthPortal)
                SpawnPortal(depthPrefab, RoomLayout.depthPortal, ExpeditionEncounterPlan.DepthPortalSlot,
                    "Depth: " + sourceProfile.DisplayName + " T3 | Streak " +
                    (CurrentExpedition.depthStreak + 1));
            SpawnPortal(extractionPortalPrefab, RoomLayout.extractionPortal, -1, "Extract to HUB");
        }
        catch (Exception exception)
        {
            success = false;
            Debug.LogError("[EncounterMap] Portal spawn failed: " + exception, this);
            foreach (var portal in spawnedPortals)
                if (portal != null && portal.IsSpawned) portal.Despawn(true);
            spawnedPortals.Clear();
        }
        PortalsReady = success;
    }

    private void SpawnPortal(GameObject prefab, Transform marker, int slot, string label)
    {
        GameObject obj = Instantiate(prefab, marker.position, marker.rotation);
        try
        {
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj, gameObject.scene);
            obj.GetComponent<HubReturnPortal>().ConfigureEncounterExit(this, slot, label);
            var networkObject = obj.GetComponent<NetworkObject>();
            networkObject.Spawn(true);
            spawnedPortals.Add(networkObject);
        }
        catch
        {
            Destroy(obj);
            throw;
        }
    }

    // Same owner-authoritative teleport convention as the existing DungeonPlayerSpawner.
    private IEnumerator SpawnLocalPlayer()
    {
        while (IsSpawned && NetworkManager.Singleton != null &&
            (!NetworkManager.Singleton.IsConnectedClient ||
                NetworkManager.Singleton.LocalClient?.PlayerObject == null ||
                !NetworkManager.Singleton.LocalClient.PlayerObject.IsSpawned))
            yield return null;

        if (!IsSpawned || NetworkManager.Singleton == null || PlayerSpawnPoint == null)
            yield break;
        var player = NetworkManager.Singleton.LocalClient?.PlayerObject;
        if (player == null || !player.IsOwner) yield break;
        var movement = player.GetComponent<NetworkTransform>();
        if (movement == null)
        {
            Debug.LogError("[EncounterMap] Player missing NetworkTransform.", this);
            yield break;
        }
        var body = player.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.position = PlayerSpawnPoint.position;
        }
        movement.Teleport(PlayerSpawnPoint.position, player.transform.rotation,
            player.transform.localScale);
        Physics2D.SyncTransforms();
    }

    internal void ConfirmPartyArrival()
    {
        if (!IsServer || !IsSpawned || !GenerationComplete || !PortalsReady || ArrivalConfirmed)
            return;
        ArrivalConfirmed = true;
        TryRecordCompletion();
        if (Guid.TryParseExact(CurrentExpedition.floorId, "N", out var floor) && instance != null)
        {
            var random = new System.Random(floor.GetHashCode() ^ 0x65829);
            foreach (var marker in instance.GetComponentsInChildren<EncounterEventSpawnPoint>())
                marker.SpawnEvent(random);
        }
    }

    internal bool TryRecordCompletion()
    {
        if (!IsServer || !IsSpawned || !ArrivalConfirmed) return false;
        if (CompletionRecorded) return true;
        if (!Guid.TryParseExact(CurrentExpedition.floorId, "N", out Guid floor)) return false;
        CompletionRecorded = HUBSaveSystem.TryRecordMapCompletion(sourceProfile,
            CurrentExpedition.tier, CurrentExpedition.mode, floor);
        if (!CompletionRecorded)
            Debug.LogError("[EncounterMap] Clear save failed. Retry by choosing a next portal; extraction remains available.", this);
        return CompletionRecorded;
    }

    public override void OnNetworkDespawn()
    {
        synchronizedPlan.OnValueChanged -= OnPlanChanged;
        StopAllCoroutines();
        if (Instance == this) Instance = null;
        spawnedPortals.Clear();
        sourceProfile = null;
        PortalsReady = false;
        ArrivalConfirmed = false;
        CompletionRecorded = false;
        if (instance != null) Destroy(instance);
        instance = null;
        RoomLayout = null;
        CurrentEncounter = null;
        CurrentExpedition = default;
        destinations = Array.Empty<QuestDungeonProfile>();
        destinationTiers = Array.Empty<DungeonTier>();
        HasDepthPortal = false;
        GenerationComplete = false;
        base.OnNetworkDespawn();
    }
}
