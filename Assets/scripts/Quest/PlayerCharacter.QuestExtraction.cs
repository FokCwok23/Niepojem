using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// Personal extraction credit is included in the existing safe-return save.
// It is staged on the host before loading HUB, but is not applied until the
// owner saves the confirmed inventory, resources and character together.
public partial class PlayerCharacter
{
    private ExpeditionSessionState stagedExtractionSession;
    private QuestProgressData stagedExtractionProgress;
    private List<QuestRecord> stagedExtractionChanges;

    private readonly List<QuestRecord> localExtractionChanges = new List<QuestRecord>();
    private ulong localExtractionRevision;
    private int localExtractionExpectedCount = -1;
    private bool localExtractionInvalid;

    internal bool CanStageExtractionQuestServer =>
        IsServer && IsSpawned && serverCharacter != null &&
        playerStats != null && playerStats.IsInitialized.Value &&
        playerStats.IsAlive && transitionLock != null && transitionLock.IsLocked.Value;

    private void StageExtractionQuestProgress()
    {
        ClearServerExtractionQuestProgress();
        if (!CanStageExtractionQuestServer ||
            !QuestGameplayEvents.TryGetExtractionSource(out ExpeditionSessionState session))
            return;

        QuestManager manager = QuestManager.Instance;
        if (manager == null)
            return;

        try
        {
            if (!manager.TryPrepareExtractionQuest(this, session.profileId,
                    out QuestProgressData progress, out List<QuestRecord> changes, out string reason))
            {
                // A quest configuration error must never trap the party in a dungeon.
                Debug.LogWarning("[QuestGameplay] Extraction quest preparation failed: " + reason, this);
                return;
            }

            stagedExtractionSession = session;
            stagedExtractionProgress = progress;
            stagedExtractionChanges = changes;
        }
        catch (System.Exception exception)
        {
            ClearServerExtractionQuestProgress();
            Debug.LogException(exception, this);
        }
    }

    // Called after the authoritative HUB scene event has confirmed arrival and
    // before CompleteHubReturnRpc. Reliable RPCs on this same NetworkObject
    // deliver the batch before the return-save request.
    private void SendExtractionQuestRecords(ulong revision)
    {
        int count = stagedExtractionChanges?.Count ?? 0;
        BeginExtractionRecordsRpc(revision, count);
        if (stagedExtractionChanges == null)
            return;
        foreach (QuestRecord record in stagedExtractionChanges)
            ExtractionRecordRpc(revision, new FixedString4096Bytes(JsonUtility.ToJson(record)));
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void BeginExtractionRecordsRpc(ulong revision, int count)
    {
        if (!IsOwner || !IsSpawned || localReturnSavePending)
            return;
        ClearLocalExtractionQuestProgress();
        if (revision == 0 || count < 0 || count > 256)
        {
            localExtractionInvalid = true;
            return;
        }
        localExtractionRevision = revision;
        localExtractionExpectedCount = count;
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void ExtractionRecordRpc(ulong revision, FixedString4096Bytes payload)
    {
        if (!IsOwner || !IsSpawned || localReturnSavePending)
            return;
        if (localExtractionInvalid || localExtractionExpectedCount < 0 ||
            revision != localExtractionRevision ||
            localExtractionChanges.Count >= localExtractionExpectedCount)
        {
            localExtractionInvalid = true;
            return;
        }
        QuestRecord record = DecodeQuestRecord(payload);
        if (record == null || localExtractionChanges.Exists(x => x.questId == record.questId))
        {
            localExtractionInvalid = true;
            return;
        }
        localExtractionChanges.Add(record);
    }

    private bool TryApplyExtractionRecordsToSave(CharacterData pendingSave)
    {
        if (pendingSave == null || localExtractionInvalid ||
            localExtractionRevision != localReturnRevision ||
            localExtractionExpectedCount < 0 ||
            localExtractionChanges.Count != localExtractionExpectedCount)
            return false;

        if (localExtractionChanges.Count == 0)
            return true;
        QuestProgressData progress = pendingSave.questProgress?.Copy() ?? new QuestProgressData();
        foreach (QuestRecord record in localExtractionChanges)
            progress.Upsert(record);
        if (!QuestProgressData.IsStructurallyValid(progress))
            return false;

        pendingSave.questProgress = progress;
        return true;
    }

    // The local save and inventory validation already succeeded. The normal
    // quest RPC is intentionally NOT used: the owner saved these exact records.
    private void CommitConfirmedExtractionQuestProgress()
    {
        if (stagedExtractionProgress != null && serverCharacter != null)
            serverCharacter.questProgress = stagedExtractionProgress.Copy();
    }

    private void ReportConfirmedSharedExtraction()
    {
        ExpeditionSessionState session = stagedExtractionSession;
        ClearServerExtractionQuestProgress();
        if (!session.IsValid)
            return;
        try
        {
            QuestManager.Instance?.ReportConfirmedExtraction(this, session);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception, this);
        }
    }

    private void ClearServerExtractionQuestProgress()
    {
        stagedExtractionSession = default;
        stagedExtractionProgress = null;
        stagedExtractionChanges = null;
    }

    private void ClearLocalExtractionQuestProgress()
    {
        localExtractionChanges.Clear();
        localExtractionRevision = 0;
        localExtractionExpectedCount = -1;
        localExtractionInvalid = false;
    }
}
