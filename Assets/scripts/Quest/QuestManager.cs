using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

[DisallowMultipleComponent]
public class QuestManager : MonoBehaviour
{
    public static QuestManager Instance { get; private set; }

    [SerializeField] private QuestDatabase database;

    private QuestProgressData hubProgress;
    private readonly HashSet<PlayerCharacter> players = new HashSet<PlayerCharacter>();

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
            players.Clear();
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
    // Item delivery must be validated and consumed by the inventory system first.
    public bool ReportObjectiveEvent(PlayerCharacter player, bool hub,
        QuestObjectiveType type, string targetId, int amount, out string reason)
    {
        if (!EnsureReady(out reason))
            return false;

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

    // SERVER ONLY: validate NPC/board interaction before invoking.
    // Rewards are deliberately not implemented in this stage.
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
        return Commit(player, quest.IsSharedHubQuest, next,
            new List<QuestRecord> { record }, out reason);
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
