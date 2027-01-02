using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;
using Unity.Collections;

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(PortalReadySystem))]
public class HubReturnPortal : NetworkBehaviour
{
    [Header("Scene Settings")]
    [SerializeField] private string hubScene = "MapaHUB";

    [Header("Synchronization Settings")]
    [SerializeField, Min(1f)]
    private float synchronizationTimeout = 30f;

    private static bool returnOwned;
    public static bool ReturnInProgress => returnOwned || ExpeditionTravel.IsLoading;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState() => returnOwned = false;

    private enum ExitKind { Automatic, Extract, Continue }
    private ExitKind exitKind;
    private int nextSlot = -1;
    private EncounterMapGenerator encounterOwner;
    private QuestDungeonProfile nextProfile;
    private DungeonTier nextTier;
    private ExpeditionMode nextMode;
    private QuestExpeditionSnapshot nextQuestSnapshot;
    private string configuredLabel;
    [SerializeField] private bool fallbackToHubIfEncounterUnavailable = true;
    private readonly NetworkVariable<FixedString128Bytes> destinationLabel =
        new NetworkVariable<FixedString128Bytes>();
    public string DestinationLabel => destinationLabel.Value.ToString();

    [Header("Debug / Encounter portal tint")]
    [Tooltip("Assign only the SpriteRenderers that should change color. Empty = all child SpriteRenderers.")]
    [SerializeField] private SpriteRenderer[] portalTintRenderers;
    private readonly NetworkVariable<uint> destinationBiomeTint = new NetworkVariable<uint>(
        0u, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private uint configuredBiomeTint;
    private SpriteRenderer[] activeTintRenderers;
    private Color[] originalTintColors;

    private void CachePortalTintRenderers()
    {
        activeTintRenderers = portalTintRenderers != null && portalTintRenderers.Length > 0
            ? portalTintRenderers : GetComponentsInChildren<SpriteRenderer>(true);
        originalTintColors = new Color[activeTintRenderers.Length];
        for (int i = 0; i < activeTintRenderers.Length; i++)
            if (activeTintRenderers[i] != null)
                originalTintColors[i] = activeTintRenderers[i].color;
    }

    private void ApplyBiomeTint(uint packed)
    {
        if (activeTintRenderers == null || originalTintColors == null) return;
        bool hasTint = packed != 0u;
        float red = ((packed >> 16) & 255u) / 255f;
        float green = ((packed >> 8) & 255u) / 255f;
        float blue = (packed & 255u) / 255f;

        for (int i = 0; i < activeTintRenderers.Length; i++)
        {
            SpriteRenderer renderer = activeTintRenderers[i];
            if (renderer == null) continue;
            // Keep the prefab's alpha. A disabled tint restores the exact original color.
            renderer.color = hasTint
                ? new Color(red, green, blue, originalTintColors[i].a)
                : originalTintColors[i];
        }
    }

    private void OnBiomeTintChanged(uint previous, uint current) => ApplyBiomeTint(current);

    // Called only by the server, before spawning the prefab.
    internal void ConfigureEncounterExit(EncounterMapGenerator owner, int slot, string label)
    {
        if (IsSpawned) throw new System.InvalidOperationException("Configure portal before Spawn.");
        encounterOwner = owner;
        nextSlot = slot;
        exitKind = slot < 0 ? ExitKind.Extract : ExitKind.Continue;
        configuredLabel = label;
        configuredBiomeTint = slot >= 0 && owner != null ? owner.GetPortalBiomeTint(slot) : 0u;
    }

    internal bool CanReadyForObjective(out string reason)
    {
        reason = "";
        if (gameObject.scene.name != ExpeditionScenes.Dungeon || exitKind != ExitKind.Automatic) return true;
        if (DungeonObjectiveDirector.CanExit(RoomManager.Instance, out bool failure, out reason)) return true;
        return failure && fallbackToHubIfEncounterUnavailable;
    }

    private bool PrepareRoute(out string reason)
    {
        reason = null;
        nextProfile = null;
        nextTier = default;
        nextMode = ExpeditionMode.Normal;
        nextQuestSnapshot = null;
        string scene = SceneManager.GetActiveScene().name;
        if (scene == ExpeditionScenes.Dungeon && exitKind == ExitKind.Automatic)
        {
            if (DungeonObjectiveDirector.CanExit(RoomManager.Instance, out bool failure, out reason)) return true;
            return failure && fallbackToHubIfEncounterUnavailable; // Emergency return, no completion.
        }
        if (scene != ExpeditionScenes.Encounter || encounterOwner == null ||
            encounterOwner != EncounterMapGenerator.Instance || !encounterOwner.ArrivalConfirmed)
        {
            reason = "Encounter is not ready.";
            return false;
        }
        if (exitKind == ExitKind.Extract)
        {
            encounterOwner.TryRecordCompletion(); // best effort; never trap players on a disk error
            return true;
        }
        if (exitKind != ExitKind.Continue)
        {
            reason = "Invalid encounter portal.";
            return false;
        }
        if (!encounterOwner.TryGetNextChoice(nextSlot, out nextProfile, out nextTier, out nextMode) ||
            !encounterOwner.TryRecordCompletion() ||
            !HUBSaveSystem.IsMapTierUnlocked(nextProfile, nextTier) ||
            !nextProfile.SupportsExpedition(nextTier, nextMode))
        {
            reason = "Map locked or HUB progress could not be saved.";
            return false;
        }
        if (QuestManager.Instance == null)
        {
            reason = "QuestManager unavailable.";
            return false;
        }
        // Snapshot before locking. Quest mutations are blocked during the transfer.
        return QuestManager.Instance.TryCaptureExpedition(out nextQuestSnapshot, out reason);
    }

    private PortalReadySystem readySystem;

    private enum ReturnPhase
    {
        Idle,
        Synchronizing,
        Loading
    }

    private struct InventorySnapshot
    {
        public ulong revision;
        public int capacity;
        public FixedString128Bytes hash;
    }

    private ReturnPhase phase = ReturnPhase.Idle;

    private readonly HashSet<ulong> participants = new();

    private readonly List<PlayerCharacter> party = new();

    private readonly Dictionary<ulong, InventorySnapshot>
        snapshots = new();

    private float deadline;
    private bool ownsTransition;
    private bool inventoriesLocked;

    private void Awake()
    {
        readySystem = GetComponent<PortalReadySystem>();
    }

    public override void OnNetworkSpawn()
    {
        phase = ReturnPhase.Idle;

        ownsTransition = false;
        inventoriesLocked = false;

        CachePortalTintRenderers();
        destinationBiomeTint.OnValueChanged += OnBiomeTintChanged;
        if (IsServer)
        {
            string label = configuredLabel;
            if (string.IsNullOrEmpty(label))
                label = gameObject.scene.name == ExpeditionScenes.Dungeon
                    ? "Dungeon exit" : "Extraction";
            if (System.Text.Encoding.UTF8.GetByteCount(label) > 125) label = "Expedition portal";
            destinationLabel.Value = new FixedString128Bytes(label);
            destinationBiomeTint.Value = configuredBiomeTint;
            readySystem.AllPlayersReady += BeginHubReturn;
        }

        // Initial replicated value must also be applied on clients (including late joins).
        if (destinationBiomeTint.Value != 0u)
            ApplyBiomeTint(destinationBiomeTint.Value);
    }

    public override void OnNetworkDespawn()
    {
        destinationBiomeTint.OnValueChanged -= OnBiomeTintChanged;
        if (destinationBiomeTint.Value != 0u) ApplyBiomeTint(0u);
        activeTintRenderers = null;
        originalTintColors = null;
        configuredBiomeTint = 0u;

        if (readySystem != null)
        {
            readySystem.AllPlayersReady -= BeginHubReturn;
        }

        if (IsServer && ownsTransition)
        {
            if (phase == ReturnPhase.Synchronizing &&
                inventoriesLocked)
            {
                InventoryTransitionManager.UnlockParty(
                    participants
                );
            }

            returnOwned = false;
        }

        ownsTransition = false;
        inventoriesLocked = false;

        participants.Clear();
        party.Clear();
        snapshots.Clear();

        phase = ReturnPhase.Idle;
        deadline = 0f;

        base.OnNetworkDespawn();
    }

    // ==============================
    // BEGIN HUB RETURN
    // ==============================

    private void BeginHubReturn()
    {
        if (!IsServer || !IsSpawned)
            return;

        if (ReturnInProgress ||
            DungeonPortal.EntryInProgress ||
            phase != ReturnPhase.Idle ||
            !ExpeditionScenes.IsDungeon())
        {
            readySystem.ResetReadyState();
            return;
        }

        if (!readySystem.AreAllPlayersStillReady())
        {
            readySystem.ResetReadyState();
            return;
        }

        var manager = NetworkManager.Singleton;

        if (manager == null || !manager.IsListening)
        {
            readySystem.ResetReadyState();
            return;
        }

        participants.Clear();
        party.Clear();
        snapshots.Clear();

        foreach (var client in manager.ConnectedClientsList)
        {
            if (client.PlayerObject == null ||
                !client.PlayerObject.IsSpawned)
            {
                AbortReturn("Missing player object.");
                return;
            }

            PlayerStats stats =
                client.PlayerObject.GetComponent<PlayerStats>();

            PlayerCharacter character =
                client.PlayerObject.GetComponent<PlayerCharacter>();

            InventorySynchronization synchronization =
                client.PlayerObject
                    .GetComponent<InventorySynchronization>();

            InventorySaveProtection protection =
                client.PlayerObject
                    .GetComponent<InventorySaveProtection>();

            if (stats == null ||
                character == null ||
                synchronization == null ||
                protection == null ||
                !stats.IsInitialized.Value ||
                !stats.IsAlive)
            {
                AbortReturn("Invalid participant.");
                return;
            }

            participants.Add(client.ClientId);
            party.Add(character);
        }

        if (participants.Count == 0)
        {
            AbortReturn("No participants.");
            return;
        }

        if (!PrepareRoute(out string routeReason))
        {
            AbortReturn(routeReason);
            return;
        }

        if (!InventoryTransitionManager.LockParty(participants))
        {
            AbortReturn("Failed to lock inventories.");
            return;
        }

        inventoriesLocked = true;

        returnOwned = true;
        ownsTransition = true;

        phase = ReturnPhase.Synchronizing;

        deadline =
            Time.realtimeSinceStartup +
            synchronizationTimeout;

        Debug.Log(
            "[HubReturnPortal] Inventories locked."
        );
    }

    // ==============================
    // SERVER UPDATE
    // ==============================

    private void Update()
    {
        if (!IsServer ||
            !IsSpawned ||
            phase != ReturnPhase.Synchronizing)
            return;

        if (!ValidateParticipants())
        {
            AbortReturn("Party changed.");
            return;
        }

        if (!readySystem.AreAllPlayersStillReady())
        {
            AbortReturn("A player left the portal.");
            return;
        }

        if (!InventoryTransitionManager.IsPartyLocked(
            participants))
        {
            AbortReturn("Inventory lock lost.");
            return;
        }

        if (Time.realtimeSinceStartup >= deadline)
        {
            AbortReturn("Synchronization timeout.");
            return;
        }

        if (!TryCollectSnapshots())
            return;

        LoadHub();
    }

    // ==============================
    // PARTICIPANT VALIDATION
    // ==============================

    private bool ValidateParticipants()
    {
        var manager = NetworkManager.Singleton;

        if (manager == null || !manager.IsListening)
            return false;

        if (manager.ConnectedClientsList.Count !=
            participants.Count)
            return false;

        foreach (ulong clientId in participants)
        {
            if (!manager.ConnectedClients.TryGetValue(
                clientId, out var client))
                return false;

            if (client.PlayerObject == null ||
                !client.PlayerObject.IsSpawned)
                return false;

            PlayerStats stats =
                client.PlayerObject.GetComponent<PlayerStats>();

            if (stats == null ||
                !stats.IsInitialized.Value ||
                !stats.IsAlive)
                return false;
        }

        return true;
    }

    // ==============================
    // COLLECT SNAPSHOTS
    // ==============================

    private bool TryCollectSnapshots()
    {
        var manager = NetworkManager.Singleton;

        if (manager == null ||
            !InventoryTransitionManager.IsPartyLocked(
                participants))
            return false;

        snapshots.Clear();

        foreach (ulong clientId in participants)
        {
            if (!manager.ConnectedClients.TryGetValue(
                clientId, out var client))
                return false;

            if (client.PlayerObject == null)
                return false;

            InventorySynchronization synchronization =
                client.PlayerObject
                    .GetComponent<InventorySynchronization>();

            if (synchronization == null)
                return false;

            if (!synchronization.TryGetTransitionSnapshot(
                out ulong revision,
                out int capacity,
                out FixedString128Bytes hash))
                return false;

            snapshots.Add(
                clientId,
                new InventorySnapshot
                {
                    revision = revision,
                    capacity = capacity,
                    hash = hash
                }
            );
        }

        return snapshots.Count == participants.Count;
    }

    // ==============================
    // VALIDATE SNAPSHOTS
    // ==============================

    private bool ValidateAllSnapshots()
    {
        var manager = NetworkManager.Singleton;

        if (manager == null ||
            snapshots.Count != participants.Count)
            return false;

        foreach (ulong clientId in participants)
        {
            if (!snapshots.TryGetValue(
                clientId, out InventorySnapshot snapshot))
                return false;

            if (!manager.ConnectedClients.TryGetValue(
                clientId, out var client))
                return false;

            if (client.PlayerObject == null)
                return false;

            InventorySynchronization synchronization =
                client.PlayerObject
                    .GetComponent<InventorySynchronization>();

            if (synchronization == null)
                return false;

            if (!synchronization.MatchesServerSnapshot(
                snapshot.revision,
                snapshot.capacity,
                snapshot.hash))
                return false;
        }

        return true;
    }

    // ==============================
    // LOAD HUB
    // ==============================

    private void LoadHub()
    {
        if (!IsServer ||
            phase != ReturnPhase.Synchronizing)
            return;

        var manager = NetworkManager.Singleton;

        if (manager == null ||
            manager.SceneManager == null)
        {
            AbortReturn("Missing NetworkSceneManager.");
            return;
        }

        if (!ValidateParticipants() ||
            !readySystem.AreAllPlayersStillReady() ||
            !InventoryTransitionManager.IsPartyLocked(
                participants) ||
            !ValidateAllSnapshots())
        {
            AbortReturn("Final validation failed.");
            return;
        }

        foreach (PlayerCharacter character in party)
        {
            if (character == null ||
                !character.IsSpawned)
            {
                AbortReturn("Missing character.");
                return;
            }
        }

        string source = SceneManager.GetActiveScene().name;
        if (source == ExpeditionScenes.Dungeon && exitKind == ExitKind.Automatic)
        {
            RoomManager rooms = RoomManager.Instance;
            bool ordinary = rooms != null && rooms.GenerationComplete &&
                rooms.ActiveDungeonProfile != null && !rooms.ActiveDungeonProfile.RequiresStoryAccess &&
                rooms.CurrentExpedition.IsValid;
            if (!DungeonObjectiveDirector.CanExit(rooms, out bool objectiveFailure, out string objectiveReason))
            {
                if (!objectiveFailure || !fallbackToHubIfEncounterUnavailable)
                {
                    AbortReturn(objectiveReason);
                    return;
                }
                ordinary = false;
                Debug.LogWarning("[Expedition] " + objectiveReason + " Emergency extraction, no map clear.");
            }
            if (ordinary)
            {
                string routeError = "EncounterMap missing in Build Profiles.";
                if (ExpeditionScenes.IsInBuild(ExpeditionScenes.Encounter) &&
                    ExpeditionEncounterTransfer.TryPrepare(rooms, out routeError))
                {
                    BeginTravel(ExpeditionScenes.Encounter, rooms.CurrentExpedition);
                    return;
                }
                if (!fallbackToHubIfEncounterUnavailable)
                {
                    AbortReturn(routeError);
                    return;
                }
                Debug.LogWarning("[Expedition] " + routeError + " Safe extraction fallback; no map clear.");
            }
        }
        else if (source == ExpeditionScenes.Encounter && exitKind == ExitKind.Continue)
        {
            if (encounterOwner == null || encounterOwner != EncounterMapGenerator.Instance ||
                !encounterOwner.ArrivalConfirmed ||
                !encounterOwner.TryGetNextChoice(nextSlot, out var confirmedProfile,
                    out DungeonTier confirmedTier, out ExpeditionMode confirmedMode) ||
                nextProfile != confirmedProfile || nextTier != confirmedTier || nextMode != confirmedMode ||
                nextQuestSnapshot == null || QuestManager.Instance == null ||
                !ExpeditionScenes.IsInBuild(ExpeditionScenes.Dungeon) ||
                !ExpeditionSession.TryPrepareNext(encounterOwner.CurrentExpedition, nextProfile,
                    nextTier, nextMode, out ExpeditionSessionState nextState))
            {
                AbortReturn("Next dungeon unavailable.");
                return;
            }

            QuestManager.Instance.PrepareExpedition(ExpeditionScenes.Dungeon,
                nextProfile.profileId, nextQuestSnapshot);
            BeginTravel(ExpeditionScenes.Dungeon, nextState);
            return;
        }
        else if (source != ExpeditionScenes.Encounter || exitKind != ExitKind.Extract ||
            encounterOwner == null || !encounterOwner.ArrivalConfirmed)
        {
            AbortReturn("Invalid exit route.");
            return;
        }

        // Register scene completion callbacks before
        // starting the scene transition.

        foreach (PlayerCharacter character in party)
        {
            if (!snapshots.TryGetValue(character.OwnerClientId,
                    out InventorySnapshot snapshot) ||
                !character.PrepareHubReturn(snapshot.revision,
                    snapshot.capacity, snapshot.hash))
            {
                AbortReturn("Player return preparation failed.");
                return;
            }
        }

        phase = ReturnPhase.Loading;

        SceneEventProgressStatus status;
        try
        {
            status = manager.SceneManager.LoadScene(hubScene, LoadSceneMode.Single);
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[HubReturnPortal] Uncertain load outcome: " + exception);
            manager.Shutdown(); // Preserve dungeon markers and do not unlock.
            return;
        }

        if (status != SceneEventProgressStatus.Started)
        {
            AbortReturn("Scene loading failed: " + status);
            return;
        }

        // Inventory remains locked.
        // PlayerCharacter saves the confirmed inventory
        // after HUB loading and unlocks it after confirmation.

        Debug.Log(
            $"[HubReturnPortal] Loading {hubScene}."
        );
    }

    // ==============================
    // ABORT RETURN
    // ==============================

    private void BeginTravel(string scene, ExpeditionSessionState state)
    {
        phase = ReturnPhase.Loading;
        if (!ExpeditionTravel.TryStart(scene, state, participants, out string reason))
        {
            phase = ReturnPhase.Synchronizing;
            AbortReturn(reason);
        }
    }

    private void AbortReturn(string reason)
    {
        if (!IsServer)
            return;

        Debug.LogWarning(
            "[HubReturnPortal] Return aborted: " + reason
        );

        if (ownsTransition)
        {
            ExpeditionEncounterTransfer.Cancel();
            ExpeditionSession.CancelPending();
            if (QuestManager.Instance != null) QuestManager.Instance.ClearPreparedExpedition();
        }
        nextProfile = null;
        nextTier = default;
        nextMode = ExpeditionMode.Normal;
        nextQuestSnapshot = null;

        foreach (PlayerCharacter character in party)
        {
            if (character != null &&
                character.IsSpawned)
            {
                character.CancelHubReturn();
            }
        }

        if (inventoriesLocked)
        {
            InventoryTransitionManager.UnlockParty(
                participants
            );

            inventoriesLocked = false;
        }

        if (ownsTransition)
        {
            returnOwned = false;
        }

        ownsTransition = false;

        participants.Clear();
        party.Clear();
        snapshots.Clear();

        phase = ReturnPhase.Idle;
        deadline = 0f;

        readySystem.ResetReadyState();
        readySystem.SetQuestBlockReason(reason);

        Debug.Log(
            "[HubReturnPortal] Players remain in dungeon."
        );
    }
}