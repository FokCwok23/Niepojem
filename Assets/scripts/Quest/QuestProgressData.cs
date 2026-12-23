using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

[Serializable]
public class QuestObjectiveProgress
{
    public string objectiveId;
    public int amount;
}

[Serializable]
public class QuestRecord
{
    public string questId;
    public QuestStatus status;
    public List<QuestObjectiveProgress> objectives = new List<QuestObjectiveProgress>();

    public static QuestRecord Create(QuestData quest)
    {
        QuestRecord record = new QuestRecord
        {
            questId = quest.questId,
            status = QuestStatus.Active
        };
        foreach (QuestObjectiveData objective in quest.objectives)
            record.objectives.Add(new QuestObjectiveProgress { objectiveId = objective.objectiveId });
        return record;
    }

    public QuestObjectiveProgress GetObjective(string id)
    {
        return objectives.Find(x => x.objectiveId == id);
    }

    public QuestRecord Copy()
    {
        return JsonUtility.FromJson<QuestRecord>(JsonUtility.ToJson(this));
    }

    public bool IsStructurallyValid()
    {
        if (string.IsNullOrWhiteSpace(questId) || questId != questId.Trim() ||
            status == QuestStatus.NotStarted || !Enum.IsDefined(typeof(QuestStatus), status) ||
            objectives == null || objectives.Count == 0 || objectives.Count > 64)
            return false;

        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (QuestObjectiveProgress objective in objectives)
        {
            if (objective == null || string.IsNullOrWhiteSpace(objective.objectiveId) ||
                objective.objectiveId != objective.objectiveId.Trim() || objective.amount < 0 ||
                !ids.Add(objective.objectiveId))
                return false;
        }

        // Every record must fit a FixedString4096Bytes RPC.
        return Encoding.UTF8.GetByteCount(JsonUtility.ToJson(this)) <= 4093;
    }

    public bool MatchesDefinition(QuestData quest)
    {
        if (!IsStructurallyValid() || quest == null || quest.questId != questId ||
            quest.objectives == null || objectives.Count != quest.objectives.Length)
            return false;

        bool allComplete = true;
        bool earlierIncomplete = false;

        foreach (QuestObjectiveData definition in quest.objectives)
        {
            QuestObjectiveProgress progress = GetObjective(definition.objectiveId);
            if (progress == null || progress.amount > definition.requiredAmount)
                return false;
            if (quest.sequentialObjectives && earlierIncomplete && progress.amount > 0)
                return false;
            if (progress.amount < definition.requiredAmount)
            {
                earlierIncomplete = true;
                allComplete = false;
            }
        }

        return status == QuestStatus.Active ? !allComplete : allComplete;
    }

    public bool HasCompletedTarget(QuestData quest, QuestObjectiveType type, string targetId)
    {
        if (quest == null || quest.objectives == null || quest.questId != questId)
            return false;

        foreach (QuestObjectiveData definition in quest.objectives)
        {
            if (definition == null || definition.objectiveType != type || definition.TargetId != targetId)
                continue;
            QuestObjectiveProgress progress = GetObjective(definition.objectiveId);
            if (progress != null && progress.amount >= definition.requiredAmount)
                return true;
        }

        return false;
    }

    // Shared by local dialogue UI and authoritative server validation.
    public bool CanAdvanceObjective(QuestData quest, int objectiveIndex,
        QuestObjectiveType type, string targetId)
    {
        if (status != QuestStatus.Active || !MatchesDefinition(quest) ||
            objectiveIndex < 0 || objectiveIndex >= quest.objectives.Length)
            return false;

        QuestObjectiveData definition = quest.objectives[objectiveIndex];
        if (definition.objectiveType != type || definition.TargetId != targetId ||
            GetObjective(definition.objectiveId).amount >= definition.requiredAmount)
            return false;

        if (quest.sequentialObjectives)
            for (int i = 0; i < objectiveIndex; i++)
            {
                QuestObjectiveData earlier = quest.objectives[i];
                if (GetObjective(earlier.objectiveId).amount < earlier.requiredAmount)
                    return false;
            }

        return true;
    }

    public bool CanDeliverObjective(QuestData quest, int objectiveIndex, string npcId)
    {
        if (quest == null || quest.objectives == null ||
            objectiveIndex < 0 || objectiveIndex >= quest.objectives.Length ||
            string.IsNullOrWhiteSpace(npcId))
            return false;

        QuestObjectiveData definition = quest.objectives[objectiveIndex];
        return definition != null && definition.objectiveType == QuestObjectiveType.DeliverItem &&
            definition.GetDeliveryNpcId(quest) == npcId &&
            CanAdvanceObjective(quest, objectiveIndex, QuestObjectiveType.DeliverItem, definition.TargetId);
    }

    public int RemainingObjectiveAmount(QuestData quest, int objectiveIndex)
    {
        if (quest == null || quest.objectives == null ||
            objectiveIndex < 0 || objectiveIndex >= quest.objectives.Length)
            return 0;

        QuestObjectiveData definition = quest.objectives[objectiveIndex];
        QuestObjectiveProgress progress = definition == null ? null : GetObjective(definition.objectiveId);
        return progress == null ? 0 : Math.Max(0, definition.requiredAmount - progress.amount);
    }

    // Advance precisely one selected objective, even when others share the target.
    public bool ApplyTargetedObjectiveEvent(QuestData quest, int objectiveIndex,
        QuestObjectiveType type, string targetId, int amount)
    {
        if (amount <= 0 || !CanAdvanceObjective(quest, objectiveIndex, type, targetId))
            return false;

        QuestObjectiveData definition = quest.objectives[objectiveIndex];
        QuestObjectiveProgress progress = GetObjective(definition.objectiveId);
        progress.amount += Math.Min(amount, definition.requiredAmount - progress.amount);

        foreach (QuestObjectiveData objective in quest.objectives)
            if (GetObjective(objective.objectiveId).amount < objective.requiredAmount)
                return true;

        status = QuestStatus.ReadyToTurnIn;
        return true;
    }

    // Only server game events may call this on an authoritative record.
    public bool ApplyEvent(QuestData quest, QuestObjectiveType type, string targetId, int amount)
    {
        // Deliveries must go through the selected objective + inventory transaction.
        if (type == QuestObjectiveType.DeliverItem || type == QuestObjectiveType.Interact ||
            type == QuestObjectiveType.RescueNPC || status != QuestStatus.Active || amount <= 0 ||
            string.IsNullOrWhiteSpace(targetId) || !MatchesDefinition(quest))
            return false;

        bool changed = false;

        foreach (QuestObjectiveData definition in quest.objectives)
        {
            QuestObjectiveProgress progress = GetObjective(definition.objectiveId);
            if (progress.amount >= definition.requiredAmount)
                continue;

            if (definition.objectiveType == type && definition.TargetId == targetId)
            {
                progress.amount += Math.Min(amount, definition.requiredAmount - progress.amount);
                changed = true;
            }

            // An event can advance only the first incomplete sequential objective.
            if (quest.sequentialObjectives)
                break;
        }

        if (changed)
        {
            bool complete = true;
            foreach (QuestObjectiveData definition in quest.objectives)
            {
                if (GetObjective(definition.objectiveId).amount < definition.requiredAmount)
                {
                    complete = false;
                    break;
                }
            }
            if (complete)
                status = QuestStatus.ReadyToTurnIn;
        }

        return changed;
    }
}

[Serializable]
public class QuestProgressData
{
    public List<QuestRecord> records = new List<QuestRecord>();

    // Permanent, personal small-talk reward receipts. No quest journal rows.
    public List<string> smallTalkClaims = new List<string>();

    public bool HasSmallTalkClaim(string key)
    {
        return smallTalkClaims != null && smallTalkClaims.Contains(key);
    }

    public bool TryAddSmallTalkClaim(string key)
    {
        if (!SmallTalkTopic.IsValidClaimKey(key) || HasSmallTalkClaim(key))
            return false;

        if (smallTalkClaims == null)
            smallTalkClaims = new List<string>();
        if (smallTalkClaims.Count >= 512)
            return false;

        smallTalkClaims.Add(key);
        if (!IsStructurallyValid(this))
        {
            smallTalkClaims.RemoveAt(smallTalkClaims.Count - 1);
            return false;
        }
        return true;
    }

    public QuestRecord GetRecord(string id)
    {
        return records.Find(x => x.questId == id);
    }

    public QuestStatus GetStatus(string id)
    {
        QuestRecord record = GetRecord(id);
        return record != null ? record.status : QuestStatus.NotStarted;
    }

    public void Upsert(QuestRecord record)
    {
        int index = records.FindIndex(x => x.questId == record.questId);
        if (index >= 0)
            records[index] = record.Copy();
        else
            records.Add(record.Copy());
    }

    public QuestProgressData Copy()
    {
        return JsonUtility.FromJson<QuestProgressData>(JsonUtility.ToJson(this));
    }

    // Missing field from old saves is an empty quest journal.
    public static bool IsStructurallyValid(QuestProgressData progress)
    {
        if (progress == null)
            return true;
        if (progress.records == null || progress.records.Count > 256)
            return false;

        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (QuestRecord record in progress.records)
        {
            if (record == null || !record.IsStructurallyValid() || !ids.Add(record.questId))
                return false;
        }

        // A missing list is accepted for saves created before Small Talk rewards.
        if (progress.smallTalkClaims != null)
        {
            if (progress.smallTalkClaims.Count > 512)
                return false;
            HashSet<string> claimIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in progress.smallTalkClaims)
                if (!SmallTalkTopic.IsValidClaimKey(key) || !claimIds.Add(key))
                    return false;
        }

        return Encoding.UTF8.GetByteCount(JsonUtility.ToJson(progress)) <= 131072;
    }

    public static bool ValidateDefinitions(QuestProgressData progress, QuestDatabase database,
        bool sharedHub, string destinyId, out string error)
    {
        if (database == null || !IsStructurallyValid(progress))
        {
            error = "Missing database or invalid quest progress.";
            return false;
        }

        if (progress != null)
        {
            if (sharedHub && progress.smallTalkClaims != null && progress.smallTalkClaims.Count > 0)
            {
                error = "Small Talk claims must be stored on the character.";
                return false;
            }

            foreach (QuestRecord record in progress.records)
            {
                QuestData quest = database.GetQuest(record.questId);
                if (quest == null || quest.IsSharedHubQuest != sharedHub ||
                    !record.MatchesDefinition(quest) ||
                    (quest.questType == QuestType.Destiny &&
                     (quest.requiredDestiny == null || quest.requiredDestiny.destinyId != destinyId)))
                {
                    error = "Invalid saved quest: " + record.questId;
                    return false;
                }
            }
        }

        error = null;
        return true;
    }
}
