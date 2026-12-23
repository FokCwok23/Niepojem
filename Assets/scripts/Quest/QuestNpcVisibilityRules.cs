using System;
using UnityEngine;

public enum QuestNpcVisibilityGate
{
    StatusAtLeast = 0,
    ExactStatus = 1,
    ObjectiveActive = 2,
    ObjectiveCompleted = 3,
    RescuedNpc = 4,
    Destiny = 5
}

[Serializable]
public class QuestNpcVisibilityCondition
{
    public QuestNpcVisibilityGate gate = QuestNpcVisibilityGate.StatusAtLeast;
    [Tooltip("Used for all gates except Destiny. Register this quest in QuestDatabase.")]
    public QuestData quest;
    [Tooltip("Used by StatusAtLeast and ExactStatus.")]
    public QuestStatus status = QuestStatus.Completed;
    [Tooltip("For ObjectiveActive/ObjectiveCompleted only: the objective ID, not Target ID.")]
    public string objectiveId;
    [Tooltip("For RescuedNpc: the RescueNPC objective's Target ID.")]
    public string rescuedNpcId;
    [Tooltip("For Destiny only.")]
    public DestinyData destiny;
}

[Serializable]
public class QuestNpcVisibilityRules
{
    public QuestGateMatch match = QuestGateMatch.All;
    public QuestNpcVisibilityCondition[] conditions = Array.Empty<QuestNpcVisibilityCondition>();

    public bool Allows(QuestViewer viewer, QuestDatabase database)
    {
        if (viewer == null || viewer.Participant == null || !viewer.Participant.IsValid)
            return false;
        if (conditions == null || conditions.Length == 0)
            return true;
        if (!Enum.IsDefined(typeof(QuestGateMatch), match))
            return false;

        // Validate ALL conditions, including optional Any branches.
        foreach (QuestNpcVisibilityCondition condition in conditions)
            if (!IsValid(condition, database))
                return false;

        bool any = false;
        foreach (QuestNpcVisibilityCondition condition in conditions)
        {
            bool allowed = Matches(condition, viewer);
            if (match == QuestGateMatch.All && !allowed)
                return false;
            any |= allowed;
        }
        return match == QuestGateMatch.All || any;
    }

    private static bool IsValid(QuestNpcVisibilityCondition condition, QuestDatabase database)
    {
        if (condition == null || !Enum.IsDefined(typeof(QuestNpcVisibilityGate), condition.gate))
            return false;

        if (condition.gate == QuestNpcVisibilityGate.Destiny)
            return condition.destiny != null && condition.destiny.IsValid();

        QuestData quest = condition.quest;
        if (quest == null || database == null || database.GetQuest(quest.questId) != quest ||
            !quest.IsValid(out _))
            return false;

        switch (condition.gate)
        {
            case QuestNpcVisibilityGate.StatusAtLeast:
            case QuestNpcVisibilityGate.ExactStatus:
                return Enum.IsDefined(typeof(QuestStatus), condition.status);
            case QuestNpcVisibilityGate.ObjectiveActive:
            case QuestNpcVisibilityGate.ObjectiveCompleted:
                return Array.FindIndex(quest.objectives, x => x.objectiveId == condition.objectiveId) >= 0;
            case QuestNpcVisibilityGate.RescuedNpc:
                return !string.IsNullOrWhiteSpace(condition.rescuedNpcId) &&
                    Array.Exists(quest.objectives, x => x.objectiveType == QuestObjectiveType.RescueNPC &&
                        x.TargetId == condition.rescuedNpcId);
            default:
                return false;
        }
    }

    private static bool Matches(QuestNpcVisibilityCondition condition, QuestViewer viewer)
    {
        if (condition.gate == QuestNpcVisibilityGate.Destiny)
            return viewer.Participant.DestinyId == condition.destiny.destinyId;

        QuestData quest = condition.quest;
        if (quest.questType == QuestType.Destiny &&
            viewer.Participant.DestinyId != quest.requiredDestiny.destinyId)
            return false;

        QuestRecord record = (quest.IsSharedHubQuest ? viewer.Hub : viewer.Personal)
            .GetRecord(quest.questId);
        if (record != null && !record.MatchesDefinition(quest))
            return false;

        QuestStatus status = viewer.Status(quest);
        switch (condition.gate)
        {
            case QuestNpcVisibilityGate.StatusAtLeast:
                return (int)status >= (int)condition.status;
            case QuestNpcVisibilityGate.ExactStatus:
                return status == condition.status;
            case QuestNpcVisibilityGate.RescuedNpc:
                return record != null && record.HasCompletedTarget(quest,
                    QuestObjectiveType.RescueNPC, condition.rescuedNpcId);
            case QuestNpcVisibilityGate.ObjectiveActive:
            case QuestNpcVisibilityGate.ObjectiveCompleted:
                if (record == null) return false;
                int index = Array.FindIndex(quest.objectives, x => x.objectiveId == condition.objectiveId);
                QuestObjectiveData objective = quest.objectives[index];
                return condition.gate == QuestNpcVisibilityGate.ObjectiveActive
                    ? record.CanAdvanceObjective(quest, index, objective.objectiveType, objective.TargetId)
                    : record.GetObjective(objective.objectiveId).amount >= objective.requiredAmount;
            default:
                return false;
        }
    }
}
