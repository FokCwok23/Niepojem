using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// Kept in a separate file so future quest changes don't touch inventory code.
public partial class PlayerCharacter
{
    private bool questProgressDirty;
    private QuestProgressData localHubQuestProgress;
    private QuestProgressData pendingHubQuestSnapshot;
    private int expectedHubQuestRecords;

    public bool CanChangeQuestsServer =>
        IsServer && IsSpawned && serverCharacter != null &&
        playerStats != null && playerStats.IsInitialized.Value &&
        playerStats.IsAlive && !IsTransitionLocked();

    public QuestProgressData GetServerPersonalQuestProgress()
    {
        if (!IsServer || serverCharacter == null)
            return null;

        return serverCharacter.questProgress?.Copy() ?? new QuestProgressData();
    }

    public QuestStatus GetServerPersonalQuestStatus(string questId)
    {
        if (!IsServer || serverCharacter == null)
            return QuestStatus.NotStarted;

        return serverCharacter.questProgress?.GetStatus(questId) ?? QuestStatus.NotStarted;
    }

    // Only the owning client has access to its local journal.
    public QuestProgressData GetLocalPersonalQuestProgress()
    {
        if (!IsOwner || !IsSpawned)
            return null;

        CharacterData character = GameSession.SelectedCharacter;
        if (character == null || character.characterId != localCharacterId ||
            character.isPermanentlyDead)
            return null;

        return character.questProgress?.Copy() ?? new QuestProgressData();
    }

    public QuestProgressData GetLocalHubQuestProgress()
    {
        if (!IsOwner || !IsSpawned)
            return null;

        // Null means the initial shared snapshot has not arrived.
        return localHubQuestProgress?.Copy();
    }

    internal bool CommitPersonalQuestProgress(QuestProgressData next, List<QuestRecord> changes)
    {
        if (!CanChangeQuestsServer || next == null ||
            !QuestProgressData.IsStructurallyValid(next) || changes == null)
            return false;

        serverCharacter.questProgress = next.Copy();

        foreach (QuestRecord record in changes)
        {
            if (IsOwner)
                ApplyLocalPersonalQuestRecord(record);
            else
                PersonalQuestRecordRpc(new FixedString4096Bytes(JsonUtility.ToJson(record)));
        }

        return true;
    }

    // Server-to-owner only; there is no corresponding client progress RPC.
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void PersonalQuestRecordRpc(FixedString4096Bytes payload)
    {
        QuestRecord record = DecodeQuestRecord(payload);
        if (record != null)
            ApplyLocalPersonalQuestRecord(record);
    }

    private void ApplyLocalPersonalQuestRecord(QuestRecord record)
    {
        if (!IsOwner || !IsSpawned)
            return;

        CharacterData character = GameSession.SelectedCharacter;
        if (character == null || character.characterId != localCharacterId ||
            character.isPermanentlyDead)
            return;

        QuestProgressData next = character.questProgress?.Copy() ?? new QuestProgressData();
        next.Upsert(record);

        if (!QuestProgressData.IsStructurallyValid(next))
        {
            Debug.LogError("[QuestSync] Rejected invalid personal quest update.");
            return;
        }

        // All existing character-save paths clone this selected character.
        character.questProgress = next;
        questProgressDirty = true;
        nextSaveAttempt = 0f;
        nextDungeonSave = 0f;
        Debug.Log("[QuestSync] Personal " + record.questId + ": " + record.status);
    }

    internal void SendHubQuestSnapshot(QuestProgressData progress)
    {
        if (!IsServer || !IsSpawned || progress == null ||
            !QuestProgressData.IsStructurallyValid(progress))
            return;

        if (IsOwner)
        {
            localHubQuestProgress = progress.Copy();
            return;
        }

        BeginHubQuestSnapshotRpc(progress.records.Count);

        foreach (QuestRecord record in progress.records)
        {
            HubQuestRecordRpc(new FixedString4096Bytes(JsonUtility.ToJson(record)));
        }

        EndHubQuestSnapshotRpc();
    }

    internal void SendHubQuestRecord(QuestRecord record)
    {
        if (!IsServer || !IsSpawned || record == null || !record.IsStructurallyValid())
            return;

        if (IsOwner)
            ApplyHubQuestRecord(record);
        else
            HubQuestRecordRpc(new FixedString4096Bytes(JsonUtility.ToJson(record)));
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void BeginHubQuestSnapshotRpc(int recordCount)
    {
        if (!IsOwner || recordCount < 0 || recordCount > 256)
            return;

        expectedHubQuestRecords = recordCount;
        pendingHubQuestSnapshot = new QuestProgressData();
        localHubQuestProgress = null;
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void HubQuestRecordRpc(FixedString4096Bytes payload)
    {
        QuestRecord record = DecodeQuestRecord(payload);
        if (record != null)
            ApplyHubQuestRecord(record);
    }

    private void ApplyHubQuestRecord(QuestRecord record)
    {
        if (!IsOwner || !IsSpawned)
            return;

        QuestProgressData current = pendingHubQuestSnapshot ?? localHubQuestProgress;
        if (current == null)
            return;

        QuestProgressData next = current.Copy();
        next.Upsert(record);

        if (!QuestProgressData.IsStructurallyValid(next))
        {
            Debug.LogError("[QuestSync] Invalid HUB quest update.");
            return;
        }

        if (pendingHubQuestSnapshot != null)
            pendingHubQuestSnapshot = next;
        else
        {
            localHubQuestProgress = next;
            Debug.Log("[QuestSync] HUB " + record.questId + ": " + record.status);
        }
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void EndHubQuestSnapshotRpc()
    {
        if (!IsOwner || pendingHubQuestSnapshot == null)
            return;

        if (pendingHubQuestSnapshot.records.Count == expectedHubQuestRecords &&
            QuestProgressData.IsStructurallyValid(pendingHubQuestSnapshot))
            localHubQuestProgress = pendingHubQuestSnapshot;
        else
            Debug.LogError("[QuestSync] Incomplete HUB quest snapshot.");

        pendingHubQuestSnapshot = null;
        expectedHubQuestRecords = 0;
    }

    private static QuestRecord DecodeQuestRecord(FixedString4096Bytes payload)
    {
        try
        {
            QuestRecord record = JsonUtility.FromJson<QuestRecord>(payload.ToString());
            return record != null && record.IsStructurallyValid() ? record : null;
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[QuestSync] Invalid record: " + exception.Message);
            return null;
        }
    }

    private void ResetQuestSync()
    {
        questProgressDirty = false;
        localHubQuestProgress = null;
        pendingHubQuestSnapshot = null;
        expectedHubQuestRecords = 0;
    }

    [ContextMenu("Quest Debug/Print Local Journal")]
    private void PrintLocalQuestJournal()
    {
        if (!Application.isPlaying || !IsOwner)
            return;

        QuestProgressData personal = GetLocalPersonalQuestProgress();
        QuestProgressData hub = GetLocalHubQuestProgress();
        Debug.Log("[QuestSync] Local personal: " + (personal == null ? "Not ready" : JsonUtility.ToJson(personal, true)));
        Debug.Log("[QuestSync] Local HUB: " + (hub == null ? "Not ready" : JsonUtility.ToJson(hub, true)));
    }
}
