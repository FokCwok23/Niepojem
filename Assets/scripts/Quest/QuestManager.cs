using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public class QuestManager : MonoBehaviour
{
    public static QuestManager Instance { get; private set; }

    [SerializeField] private QuestDatabase database;

    private QuestProgressData hubProgress;
    private readonly HashSet<PlayerCharacter> players = new HashSet<PlayerCharacter>();
    private float nextHubRescueReconcile;
    private QuestExpeditionSnapshot preparedExpedition;
    private string preparedScene;
    private string preparedProfile;
    private string lastSharedExtractionRunId;

    [Header("Gameplay Events")]
    [Tooltip("Nearby living party members also receive personal kill quest credit.")]
    [SerializeField] private bool shareNearbyKillCredit = true;
    [SerializeField, Min(0f)] private float nearbyKillCreditRadius = 30f;
    [SerializeField] private bool debugGameplayEvents;


    [Header("Host-only Inspector tests")]
    [SerializeField] private ulong debugClientId;
    [SerializeField] private string debugQuestId;
    [SerializeField] private QuestObjectiveType debugObjectiveType;
    [SerializeField] private string debugTargetId;
    [SerializeField, Min(1)] private int debugAmount = 1;

    public QuestDatabase Database => database;

    private bool IsServerReady =>
        NetworkManager.Singleton != null &&
        NetworkManager.Singleton.IsHost &&
        NetworkManager.Singleton.IsListening &&
        !NetworkManager.Singleton.ShutdownInProgress;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void Update()
    {
        if (!IsServerReady)
        {
            hubProgress = null;
            lastSharedExtractionRunId = null;
            players.Clear();
            nextHubRescueReconcile = 0f;
            ClearPreparedExpedition();
            return;
        }

        // Completed rescue quests remain the durable source of truth even
        // while HUB and its station NetworkObjects are unloaded.
        if (hubProgress != null && Time.unscaledTime >= nextHubRescueReconcile)
        {
            nextHubRescueReconcile = Time.unscaledTime + 1f;
            ReconcileHubRescues();
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private bool EnsureReady(out string reason)
    {
        if (!IsServerReady)
        {
            reason = "QuestManager requires the host.";
            return false;
        }

        if (hubProgress != null)
        {
            reason = null;
            return true;
        }

        if (database == null)
        {
            reason = "Missing QuestDatabase.";
            return false;
        }

        if (!database.ValidateDatabase(out reason))
            return false;
        if (!HUBSaveSystem.TryReadQuestProgress(out QuestProgressData loaded))
        {
            reason = "Cannot read HUB quest progress.";
            return false;
        }
        if (!QuestProgressData.ValidateDefinitions(loaded, database, true, null, out reason))
            return false;

        hubProgress = loaded ?? new QuestProgressData();
        reason = null;
        return true;
    }

    public bool ValidateJoiningCharacter(CharacterData character, out string reason)
    {
        if (character == null)
        {
            reason = "Missing character.";
            return false;
        }

        if (!EnsureReady(out reason))
            return false;

        return QuestProgressData.ValidateDefinitions(character.questProgress,
            database, false, character.destinyId, out reason);
    }

    public void RegisterPlayer(PlayerCharacter player)
    {
        if (player == null || !player.IsSpawned || !EnsureReady(out _))
            return;

        if (players.Add(player))
            player.SendHubQuestSnapshot(hubProgress);
    }

    public void UnregisterPlayer(PlayerCharacter player)
    {
        players.Remove(player);
    }

    public bool TryGetServerViewer(PlayerCharacter player, out QuestViewer viewer)
    {
        viewer = null;
        if (!EnsureReady(out _) || player == null || !players.Contains(player))
            return false;

        CharacterData character = player.GetServerCharacter();
        QuestProgressData personal = player.GetServerPersonalQuestProgress();
        if (character == null || personal == null)
            return false;

        viewer = new QuestViewer(character.characterId, player.Level.Value, character.destinyId,
            personal, hubProgress.Copy());
        return true;
    }

    private QuestStatus HubStatus(QuestData quest)
    {
        return hubProgress.GetStatus(quest.questId);
    }

    private QuestParticipant GetParticipant(PlayerCharacter player)
    {
        CharacterData character = player.GetServerCharacter();
        if (character == null)
            return null;

        return new QuestParticipant(character.characterId, player.Level.Value,
            character.destinyId, quest => player.GetServerPersonalQuestStatus(quest.questId));
    }

    private bool TryGetQuest(PlayerCharacter player, string id, out QuestData quest, out string reason)
    {
        quest = null;

        if (!EnsureReady(out reason))
            return false;

        if (player == null || !players.Contains(player) || !player.CanChangeQuestsServer)
        {
            reason = "Player is unavailable, dead, downed or transitioning.";
            return false;
        }

        quest = database.GetQuest(id);
        if (quest == null)
        {
            reason = "Unknown quest ID: " + id;
            return false;
        }

        reason = null;
        return true;
    }

    private QuestProgressData Snapshot(PlayerCharacter player, bool hub)
    {
        return hub ? hubProgress.Copy() : player.GetServerPersonalQuestProgress();
    }

    private bool Commit(PlayerCharacter player, bool hub, QuestProgressData next,
        List<QuestRecord> changes, out string reason)
    {
        string destiny = player.GetServerCharacter()?.destinyId;

        if (!QuestProgressData.ValidateDefinitions(next, database, hub, destiny, out reason))
            return false;

        if (!hub)
        {
            if (!player.CommitPersonalQuestProgress(next, changes))
            {
                reason = "Personal quest update rejected.";
                return false;
            }

            reason = null;
            return true;
        }

        // Persist shared progress before broadcasting it.
        if (!HUBSaveSystem.TryWriteQuestProgress(next))
        {
            reason = "HUB quest save failed.";
            return false;
        }

        hubProgress = next;
        foreach (PlayerCharacter registered in players)
        {
            if (registered == null || !registered.IsSpawned)
                continue;

            foreach (QuestRecord change in changes)
                registered.SendHubQuestRecord(change);
        }

        reason = null;
        return true;
    }

    // SERVER ONLY: called after an NPC/board interaction has been validated.
    public bool TryAcceptQuest(PlayerCharacter player, string id, out string reason)
    {
        if (!TryGetQuest(player, id, out QuestData quest, out reason))
            return false;

        if (!QuestRequirements.CanAccept(quest, GetParticipant(player), HubStatus, out reason))
            return false;

        QuestProgressData next = Snapshot(player, quest.IsSharedHubQuest);
        QuestRecord record = QuestRecord.Create(quest);
        next.Upsert(record);

        return Commit(player, quest.IsSharedHubQuest, next,
            new List<QuestRecord> { record }, out reason);
    }

    // SERVER ONLY: call once per real event for the relevant scope.
    // hub=false: personal progress (once per eligible player).
    // hub=true: shared HUB progress (once per event, NOT once per player).
    // Delivery is exclusively handled by TryDeliverObjective.
    public bool ReportObjectiveEvent(PlayerCharacter player, bool hub,
        QuestObjectiveType type, string targetId, int amount, out string reason)
    {
        if (!EnsureReady(out reason))
            return false;

        if (type == QuestObjectiveType.DeliverItem || type == QuestObjectiveType.Interact ||
            type == QuestObjectiveType.RescueNPC)
        {
            reason = "This objective requires a validated scene interaction.";
            return false;
        }

        if (player == null || !players.Contains(player) || !player.CanChangeQuestsServer ||
            amount <= 0 || string.IsNullOrWhiteSpace(targetId))
        {
            reason = "Invalid objective event or player.";
            return false;
        }

        QuestProgressData next = Snapshot(player, hub);
        List<QuestRecord> changes = new List<QuestRecord>();

        foreach (QuestRecord record in next.records)
        {
            QuestData quest = database.GetQuest(record.questId);
            if (quest != null && quest.IsSharedHubQuest == hub &&
                record.ApplyEvent(quest, type, targetId, amount))
                changes.Add(record);
        }

        if (changes.Count == 0)
        {
            reason = "No matching active objective.";
            return false;
        }

        return Commit(player, hub, next, changes, out reason);
    }

    // SERVER ONLY: bound to the final lethal hit of a spawned Mob2D.
    // Nearby living party members may advance their own accepted objective.
    // The shared HUB quest counter receives exactly one event per kill.
    internal void ReportMobKill(Mob2D mob, GameObject lethalSource, string enemyId,
        QuestEnemyRank rank)
    {
        if (!IsServerReady || mob == null || !mob.IsServer || !mob.IsSpawned ||
            !mob.IsDead || lethalSource == null || !ItemDatabase.IsValidItemId(enemyId) ||
            !QuestGameplayEvents.TryGetKillType(rank, out QuestObjectiveType type))
            return;

        PlayerCharacter killer = lethalSource.GetComponentInParent<PlayerCharacter>();
        if (killer == null || !players.Contains(killer) || !killer.CanChangeQuestsServer)
            return;

        ReportGameplayObjective(killer, false, type, enemyId, 1);
        if (shareNearbyKillCredit && ExpeditionScenes.IsDungeon())
        {
            float radius = Mathf.Max(0f, nearbyKillCreditRadius);
            // Snapshot the registry in case another callback removes a player.
            foreach (PlayerCharacter player in new List<PlayerCharacter>(players))
            {
                if (player == null || player == killer || !player.CanChangeQuestsServer)
                    continue;
                if (Vector2.Distance(player.transform.position, mob.transform.position) <= radius)
                    ReportGameplayObjective(player, false, type, enemyId, 1);
            }
        }
        ReportGameplayObjective(killer, true, type, enemyId, 1);
    }

    // SERVER ONLY: PlayerItemPickup calls this AFTER both inventory insertion
    // and CompletePickup succeed, with the amount actually inserted.
    internal void ReportCommittedPickup(PlayerCharacter player, string itemId, int amount)
    {
        if (!IsServerReady || player == null || !player.CanChangeQuestsServer ||
            !players.Contains(player) || !ItemDatabase.IsValidItemId(itemId) || amount <= 0)
            return;
        ReportGameplayObjective(player, false, QuestObjectiveType.CollectItem, itemId, amount);
        ReportGameplayObjective(player, true, QuestObjectiveType.CollectItem, itemId, amount);
    }

    private void ReportGameplayObjective(PlayerCharacter player, bool hub,
        QuestObjectiveType type, string targetId, int amount)
    {
        if (ReportObjectiveEvent(player, hub, type, targetId, amount, out string reason))
        {
            if (debugGameplayEvents)
                Debug.Log($"[QuestGameplay] {(hub ? "HUB" : "Personal")} {type} {targetId} +{amount} (player {player.OwnerClientId})");
        }
        else if (reason != "No matching active objective.")
            Debug.LogWarning("[QuestGameplay] Event rejected: " + reason, this);
    }

    private List<QuestRecord> ApplyExtractionObjectives(QuestProgressData next, bool hub, string profileId)
    {
        var changes = new List<QuestRecord>();
        foreach (QuestRecord record in next.records)
        {
            QuestData quest = database.GetQuest(record.questId);
            if (quest != null && quest.IsSharedHubQuest == hub &&
                QuestGameplayEvents.ApplyExtraction(record, quest, profileId))
                changes.Add(record);
        }
        return changes;
    }

    // SERVER ONLY: evaluate on a copy while the party is locked. No mutation,
    // message or disk save occurs until the actual extraction succeeds.
    internal bool TryPrepareExtractionQuest(PlayerCharacter player, string profileId,
        out QuestProgressData next, out List<QuestRecord> changes, out string reason)
    {
        next = null;
        changes = null;
        if (!EnsureReady(out reason))
            return false;
        if (player == null || !players.Contains(player) || !player.CanStageExtractionQuestServer)
        {
            reason = "Player is not ready for a locked extraction.";
            return false;
        }

        QuestProgressData snapshot = player.GetServerPersonalQuestProgress();
        if (snapshot == null)
        {
            reason = "Missing personal quest journal.";
            return false;
        }
        if (!QuestProgressData.ValidateDefinitions(snapshot,
                database, false, player.GetServerCharacter()?.destinyId, out reason))
            return false;

        changes = ApplyExtractionObjectives(snapshot, false, profileId);
        if (!QuestProgressData.ValidateDefinitions(snapshot, database, false,
                player.GetServerCharacter()?.destinyId, out reason))
            return false;
        // An unchanged journal does not need to be sent or overwritten.
        next = changes.Count > 0 ? snapshot : null;
        reason = null;
        return true;
    }

    // SERVER ONLY: after a party member has completed their safe HUB save.
    // One shared update per expedition, regardless of party size. A failed
    // write is not marked as credited, so another confirmation may retry it.
    internal void ReportConfirmedExtraction(PlayerCharacter player, ExpeditionSessionState session)
    {
        if (!session.IsValid || !EnsureReady(out _) || player == null ||
            !players.Contains(player) || !player.IsSpawned || !player.IsServer ||
            SceneManager.GetActiveScene().name != ExpeditionScenes.Hub ||
            player.GetServerCharacter() == null || player.GetServerCharacter().isInDungeon ||
            lastSharedExtractionRunId == session.runId)
            return;

        QuestProgressData next = hubProgress.Copy();
        List<QuestRecord> changes = ApplyExtractionObjectives(next, true, session.profileId);
        if (changes.Count > 0 && !Commit(player, true, next, changes, out string reason))
        {
            Debug.LogWarning("[QuestGameplay] HUB extraction progress save failed: " + reason, this);
            return;
        }

        lastSharedExtractionRunId = session.runId;
        if (debugGameplayEvents)
            Debug.Log($"[QuestGameplay] Confirmed extraction {session.profileId} ({session.runId}), shared changes: {changes.Count}", this);
    }

    [ContextMenu("Quest Debug/Test Gameplay Integration")]
    private void DebugTestGameplayIntegration() => QuestGameplayIntegrationSelfTest.Run();

    // SERVER ONLY: called after the target NPC and interaction range are validated.
    public bool TryFinishDialogueObjective(PlayerCharacter player, string id,
        int objectiveIndex, string npcId, out string reason)
    {
        if (!TryGetQuest(player, id, out QuestData quest, out reason))
            return false;

        QuestProgressData next = Snapshot(player, quest.IsSharedHubQuest);
        QuestRecord record = next.GetRecord(id);

        if (record == null || !record.ApplyTargetedObjectiveEvent(quest, objectiveIndex,
                QuestObjectiveType.TalkToNPC, npcId, 1))
        {
            reason = "This conversation objective is no longer available.";
            return false;
        }

        return Commit(player, quest.IsSharedHubQuest, next,
            new List<QuestRecord> { record }, out reason);
    }

    // SERVER ONLY: explicit, targeted Interact or Rescue action.
    internal bool TryFinishWorldObjective(PlayerCharacter player, string id, int objectiveIndex,
        QuestNpc source, QuestObjectiveType type, out string reason)
    {
        if (!TryGetQuest(player, id, out QuestData quest, out reason))
            return false;

        if ((type != QuestObjectiveType.Interact && type != QuestObjectiveType.RescueNPC) ||
            source == null || source.gameObject.scene != SafeLocationTravel.SceneForPlayer(player) ||
            !source.SupportsObjective(type) || !source.IsInRange(player.transform) ||
            !TryGetServerViewer(player, out QuestViewer viewer) || !source.CanSee(viewer))
        {
            reason = "This quest interaction is unavailable.";
            return false;
        }

        QuestProgressData next = Snapshot(player, quest.IsSharedHubQuest);
        QuestRecord record = next.GetRecord(id);
        if (record == null ||
            !record.ApplyTargetedObjectiveEvent(quest, objectiveIndex, type, source.npcId, 1))
        {
            reason = "This objective is no longer available.";
            return false;
        }

        return Commit(player, quest.IsSharedHubQuest, next,
            new List<QuestRecord> { record }, out reason);
    }

    // SERVER ONLY: the zone itself supplies its ID and validates its area
    // against server-known player positions. No client progress RPC exists.
    internal void PollWorldZone(QuestWorldZone zone, HashSet<ulong> occupants,
        HashSet<ulong> currentOccupants)
    {
        if (zone == null || !zone.IsConfigured ||
            !SafeLocationTravel.IsWorldSceneLoaded(zone.gameObject.scene) || !EnsureReady(out _))
        {
            occupants.Clear();
            return;
        }

        currentOccupants.Clear();
        foreach (PlayerCharacter player in players)
        {
            if (player == null || !player.CanChangeQuestsServer ||
                zone.gameObject.scene != SafeLocationTravel.SceneForPlayer(player) ||
                !zone.Contains(player.transform.position))
                continue;

            ulong id = player.OwnerClientId;
            currentOccupants.Add(id);
            if (occupants.Contains(id)) continue;

            // Both scopes can listen to the same entry. A shared, one-shot
            // objective cannot be duplicated by two different players.
            ReportObjectiveEvent(player, false, zone.ObjectiveType, zone.TargetId, 1, out _);
            ReportObjectiveEvent(player, true, zone.ObjectiveType, zone.TargetId, 1, out _);
        }

        occupants.Clear();
        occupants.UnionWith(currentOccupants);
    }

    public bool HasCompletedHubRescue(string npcId)
    {
        if (string.IsNullOrWhiteSpace(npcId) || !EnsureReady(out _))
            return false;

        foreach (QuestRecord record in hubProgress.records)
        {
            if (record.status != QuestStatus.Completed) continue;
            QuestData quest = database.GetQuest(record.questId);
            if (quest != null && quest.IsSharedHubQuest &&
                record.HasCompletedTarget(quest, QuestObjectiveType.RescueNPC, npcId))
                return true;
        }

        return false;
    }

    private void ReconcileHubRescues()
    {
        // Only modify live station state AFTER the HUB save was restored.
        Scene scene = SceneManager.GetActiveScene();
        bool hubLoaded = false;
        foreach (HUBSaveSystem save in FindObjectsByType<HUBSaveSystem>(FindObjectsSortMode.None))
            if (save.gameObject.scene == scene && save.IsInitialized)
            {
                hubLoaded = true;
                break;
            }
        if (!hubLoaded) return;

        foreach (HUBStructure structure in FindObjectsByType<HUBStructure>(FindObjectsSortMode.None))
        {
            if (structure.gameObject.scene != scene || !structure.IsConfigurationValid() ||
                structure.Data == null || !structure.Data.RequiresNPC || structure.State == null ||
                !structure.State.IsSpawned || structure.State.NPCUnlocked)
                continue;

            if (HasCompletedHubRescue(structure.Data.AssignedNpcId) && structure.State.UnlockNPC())
                Debug.Log("[QuestRescue] Unlocked station NPC: " + structure.Data.AssignedNpcId, structure);
        }
    }

    // SERVER ONLY: invoked after NPC identity, visibility and proximity validation.
    public bool TryDeliverObjective(PlayerCharacter player, string id, int objectiveIndex,
        string npcId, out string reason)
    {
        if (!TryGetQuest(player, id, out QuestData quest, out reason))
            return false;

        bool hub = quest.IsSharedHubQuest;
        QuestProgressData next = Snapshot(player, hub);
        QuestRecord record = next.GetRecord(id);

        if (record == null || !record.CanDeliverObjective(quest, objectiveIndex, npcId))
        {
            reason = "This delivery is not available at this NPC.";
            return false;
        }

        QuestObjectiveData objective = quest.objectives[objectiveIndex];
        int amount = record.RemainingObjectiveAmount(quest, objectiveIndex);
        if (!record.ApplyTargetedObjectiveEvent(quest, objectiveIndex,
                QuestObjectiveType.DeliverItem, objective.TargetId, amount))
        {
            reason = "Delivery objective is no longer available.";
            return false;
        }

        if (!QuestProgressData.ValidateDefinitions(next, database, hub,
                player.GetServerCharacter()?.destinyId, out reason))
            return false;

        System.Func<bool> persistHub = null;
        if (hub)
            persistHub = () =>
            {
                if (!HUBSaveSystem.TryWriteQuestProgress(next))
                    return false;
                hubProgress = next;
                return true;
            };

        if (!player.CommitQuestDelivery(next, record, objective, amount, hub, persistHub, out reason))
            return false;

        if (hub)
            foreach (PlayerCharacter registered in players)
                if (registered != null && registered != player && registered.IsSpawned)
                    registered.SendHubQuestRecord(record);

        return true;
    }

    // SERVER ONLY: validate NPC/board interaction before invoking.
    public bool TryCompleteQuest(PlayerCharacter player, string id, out string reason)
    {
        if (!TryGetQuest(player, id, out QuestData quest, out reason))
            return false;

        QuestProgressData next = Snapshot(player, quest.IsSharedHubQuest);
        QuestRecord record = next.GetRecord(id);

        if (record == null || record.status != QuestStatus.ReadyToTurnIn)
        {
            reason = "Quest objectives are not complete.";
            return false;
        }

        record.status = QuestStatus.Completed;

        if (quest.rewards != null)
        {
            if (!quest.rewards.IsValid() || (quest.IsSharedHubQuest && quest.rewards.HasRewards))
            {
                reason = "Invalid reward configuration.";
                return false;
            }

            if (quest.rewards.HasRewards)
            {
                if (!QuestProgressData.ValidateDefinitions(next, database, false,
                    player.GetServerCharacter().destinyId, out reason))
                    return false;

                return player.CommitQuestReward(next, record, quest.rewards, out reason);
            }
        }

        return Commit(player, quest.IsSharedHubQuest, next,
            new List<QuestRecord> { record }, out reason);
    }

    // SERVER ONLY: capture the entire current connection roster before locks.
    public bool TryCaptureExpedition(out QuestExpeditionSnapshot snapshot, out string reason)
    {
        snapshot = null;
        if (!EnsureReady(out reason)) return false;

        NetworkManager network = NetworkManager.Singleton;
        if (network == null || network.ConnectedClientsList.Count == 0)
        {
            reason = "Expedition has no connected players.";
            return false;
        }

        List<QuestViewer> roster = new List<QuestViewer>();
        HashSet<string> characterIds = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var client in network.ConnectedClientsList)
        {
            PlayerCharacter player = client.PlayerObject != null
                ? client.PlayerObject.GetComponent<PlayerCharacter>() : null;
            if (player == null || !player.IsSpawned || !player.CanChangeQuestsServer ||
                !TryGetServerViewer(player, out QuestViewer viewer) ||
                !viewer.Participant.IsValid || !characterIds.Add(viewer.Participant.CharacterId))
            {
                reason = "Party quest data is not synchronized or a player is unavailable.";
                return false;
            }
            roster.Add(viewer);
        }

        snapshot = new QuestExpeditionSnapshot(database, roster, hubProgress);
        reason = null;
        return true;
    }

    internal void PrepareExpedition(string sceneName, string profileId, QuestExpeditionSnapshot snapshot)
    {
        if (!IsServerReady || snapshot == null) return;
        preparedExpedition = snapshot;
        preparedScene = sceneName;
        preparedProfile = profileId ?? "";
    }

    internal bool TryTakePreparedExpedition(string sceneName, out QuestExpeditionSnapshot snapshot,
        out string profileId)
    {
        snapshot = null;
        profileId = "";
        if (!IsServerReady || preparedExpedition == null || preparedScene != sceneName)
            return false;

        snapshot = preparedExpedition;
        profileId = preparedProfile;
        ClearPreparedExpedition();
        return true;
    }

    internal void ClearPreparedExpedition()
    {
        preparedExpedition = null;
        preparedScene = null;
        preparedProfile = null;
    }

    // SERVER ONLY: the caller must pass the complete expedition roster.
    public bool CanGenerateContent(string id, IReadOnlyList<PlayerCharacter> party,
        QuestContentGate gate, out string reason)
    {
        if (!EnsureReady(out reason))
            return false;

        List<QuestParticipant> participants = new List<QuestParticipant>();

        if (party != null)
        {
            foreach (PlayerCharacter player in party)
            {
                if (player == null || !players.Contains(player))
                {
                    reason = "Party quest data is not synchronized.";
                    return false;
                }
                participants.Add(GetParticipant(player));
            }
        }

        return QuestRequirements.CanGenerateContent(database.GetQuest(id),
            participants, HubStatus, gate, out reason);
    }

    // Debugging is Inspector-only and host-only. No client RPC grants objectives.
    private PlayerCharacter FindDebugPlayer()
    {
        if (!Application.isPlaying || !IsServerReady || !Debug.isDebugBuild)
            return null;

        foreach (PlayerCharacter player in players)
        {
            if (player != null && player.OwnerClientId == debugClientId)
                return player;
        }

        return null;
    }

    [ContextMenu("Quest Debug/Test Runtime")]
    private void DebugTestRuntime()
    {
        QuestRuntimeSelfTest.Run();
    }

    [ContextMenu("Quest Debug/Accept")]
    private void DebugAccept()
    {
        PlayerCharacter player = FindDebugPlayer();
        bool result = TryAcceptQuest(player, debugQuestId, out string reason);
        Debug.Log("[QuestDebug] Accept: " + (result ? "OK" : reason));
    }

    [ContextMenu("Quest Debug/Report Objective")]
    private void DebugReport()
    {
        PlayerCharacter player = FindDebugPlayer();
        QuestData quest = database != null ? database.GetQuest(debugQuestId) : null;
        if (quest == null)
        {
            Debug.LogWarning("[QuestDebug] Unknown quest.");
            return;
        }

        bool result = ReportObjectiveEvent(player, quest.IsSharedHubQuest,
            debugObjectiveType, debugTargetId, debugAmount, out string reason);
        Debug.Log("[QuestDebug] Objective: " + (result ? "OK" : reason));
    }

    [ContextMenu("Quest Debug/Complete")]
    private void DebugComplete()
    {
        PlayerCharacter player = FindDebugPlayer();
        bool result = TryCompleteQuest(player, debugQuestId, out string reason);
        Debug.Log("[QuestDebug] Complete: " + (result ? "OK" : reason));
    }

    [ContextMenu("Quest Debug/Print Progress")]
    private void DebugPrint()
    {
        PlayerCharacter player = FindDebugPlayer();
        if (player == null || !EnsureReady(out _))
            return;
        Debug.Log("[QuestDebug] Personal: " +
            JsonUtility.ToJson(player.GetServerPersonalQuestProgress(), true));
        Debug.Log("[QuestDebug] HUB: " + JsonUtility.ToJson(hubProgress, true));
    }
}
