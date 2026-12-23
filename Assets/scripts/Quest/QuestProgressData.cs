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

    // Only server game events may call this on an authoritative record.
    public bool ApplyEvent(QuestData quest, QuestObjectiveType type, string targetId, int amount)
    {
        if (status != QuestStatus.Active || amount <= 0 ||
            string.IsNullOrWhiteSpace(targetId) || !MatchesDefinition(quest))
            return false;

        bool changed = false;

        foreach (QuestObjectiveData definition in quest.objectives)
        {
            QuestObjectiveProgress progress = GetObjective(definition.objectiveId);
            if (progress.amount >= definition.requiredAmount)
                continue;

            if (definition.objectiveType == type && definition.targetId == targetId)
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
