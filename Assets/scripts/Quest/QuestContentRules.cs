using System;
using System.Collections.Generic;
using UnityEngine;

public enum QuestGateMatch
{
    All = 0,
    Any = 1
}

[Serializable]
public class QuestContentCondition
{
    public QuestData quest;
    public QuestContentGate gate = QuestContentGate.Active;

    [Tooltip("Optional exact unlocked, incomplete objective ID. Requires Active gate.")]
    public string objectiveId;
}

[Serializable]
public class QuestContentRules
{
    public QuestGateMatch match = QuestGateMatch.All;
    public QuestContentCondition[] conditions = Array.Empty<QuestContentCondition>();

    public bool HasConditions => conditions != null && conditions.Length > 0;
}

// A server-captured snapshot taken BEFORE inventory locks and map loading.
// Never populated from an RPC argument. All content uses the same full roster.
public sealed class QuestExpeditionSnapshot
{
    private readonly QuestDatabase database;
    private readonly List<QuestViewer> viewers;
    private readonly List<QuestParticipant> participants;
    private readonly QuestProgressData hub;

    internal QuestExpeditionSnapshot(QuestDatabase database, List<QuestViewer> source,
        QuestProgressData hubProgress)
    {
        this.database = database;
        hub = hubProgress.Copy();
        viewers = new List<QuestViewer>();
        participants = new List<QuestParticipant>();
        foreach (QuestViewer viewer in source)
        {
            QuestViewer copy = new QuestViewer(viewer.Participant.CharacterId, viewer.Participant.Level,
                viewer.Participant.DestinyId, viewer.Personal.Copy(), hub);
            viewers.Add(copy);
            participants.Add(copy.Participant);
        }
    }

    private QuestStatus HubStatus(QuestData quest) => hub.GetStatus(quest.questId);

    public bool Allows(QuestContentRules rules, out string reason)
    {
        if (rules == null || !rules.HasConditions)
        {
            reason = null;
            return true;
        }

        if (!Enum.IsDefined(typeof(QuestGateMatch), rules.match))
        {
            reason = "Invalid quest rule matching mode.";
            return false;
        }

        // Invalid conditions fail the entire configuration, even in Any mode.
        foreach (QuestContentCondition condition in rules.conditions)
            if (!ValidateCondition(condition, out reason))
                return false;

        bool any = false;
        string firstFailure = null;
        foreach (QuestContentCondition condition in rules.conditions)
        {
            bool allowed = AllowsCondition(condition, out string failure);
            if (allowed)
                any = true;
            else
            {
                if (firstFailure == null) firstFailure = failure;
                if (rules.match == QuestGateMatch.All)
                {
                    reason = failure;
                    return false;
                }
            }
        }

        if (rules.match == QuestGateMatch.Any && !any)
        {
            reason = firstFailure ?? "Quest requirements are not met.";
            return false;
        }

        reason = null;
        return true;
    }

    // Evaluate All/Any separately for each viewer, not once for the group.
    // This does not change the existing content-spawn/quest-room eligibility.
    public bool AllowsStoryMap(QuestContentRules rules, out string reason)
    {
        reason = null;
        if (rules == null || !rules.HasConditions) return true;
        if (!Enum.IsDefined(typeof(QuestGateMatch), rules.match) || viewers.Count == 0)
        {
            reason = "Invalid story map rules or empty party.";
            return false;
        }
        foreach (QuestContentCondition condition in rules.conditions)
            if (!ValidateCondition(condition, out reason)) return false;

        foreach (QuestViewer viewer in viewers)
        {
            bool any = false;
            string firstFailure = null;
            foreach (QuestContentCondition condition in rules.conditions)
            {
                bool allowed = AllowsStoryCondition(condition, viewer, out string failure);
                if (allowed) any = true;
                else
                {
                    if (firstFailure == null) firstFailure = failure;
                    if (rules.match == QuestGateMatch.All)
                    {
                        reason = viewer.Participant.CharacterId + ": " + failure;
                        return false;
                    }
                }
            }
            if (rules.match == QuestGateMatch.Any && !any)
            {
                reason = viewer.Participant.CharacterId + ": " + firstFailure;
                return false;
            }
        }
        return true;
    }

    private bool AllowsStoryCondition(QuestContentCondition condition, QuestViewer viewer,
        out string reason)
    {
        QuestData quest = condition.quest;
        if (!QuestRequirements.CanAccessStoryMap(quest, viewer.Participant, HubStatus,
            condition.gate, out reason)) return false;
        if (string.IsNullOrEmpty(condition.objectiveId)) return true;

        int index = Array.FindIndex(quest.objectives, x => x.objectiveId == condition.objectiveId);
        QuestObjectiveData objective = quest.objectives[index];
        QuestRecord record = quest.IsSharedHubQuest ? hub.GetRecord(quest.questId)
            : viewer.Personal.GetRecord(quest.questId);
        QuestObjectiveProgress progress = record?.GetObjective(objective.objectiveId);
        bool active = record != null && record.CanAdvanceObjective(quest, index,
            objective.objectiveType, objective.TargetId);
        bool ahead = record != null && (record.status == QuestStatus.Completed ||
            record.status == QuestStatus.ReadyToTurnIn ||
            (progress != null && progress.amount >= objective.requiredAmount));
        if (!active && !ahead)
        {
            reason = quest.questName + ": required objective has not been reached.";
            return false;
        }
        reason = null;
        return true;
    }

    private bool ValidateCondition(QuestContentCondition condition, out string reason)
    {
        if (condition == null || condition.quest == null ||
            database == null || database.GetQuest(condition.quest.questId) != condition.quest ||
            !Enum.IsDefined(typeof(QuestContentGate), condition.gate))
        {
            reason = "Invalid or unregistered quest condition.";
            return false;
        }

        if (!condition.quest.IsValid(out reason))
            return false;

        if (!string.IsNullOrEmpty(condition.objectiveId) &&
            (condition.gate != QuestContentGate.Active ||
                Array.FindIndex(condition.quest.objectives, x => x != null &&
                    x.objectiveId == condition.objectiveId) < 0))
        {
            reason = "Invalid Active objective gate: " + condition.objectiveId;
            return false;
        }

        reason = null;
        return true;
    }

    private bool AllowsCondition(QuestContentCondition condition, out string reason)
    {
        QuestData quest = condition.quest;
        if (!QuestRequirements.CanGenerateContent(quest, participants, HubStatus, condition.gate, out reason))
        {
            reason = quest.questName + ": " + reason;
            return false;
        }

        if (string.IsNullOrEmpty(condition.objectiveId))
            return true;

        int index = Array.FindIndex(quest.objectives, x => x.objectiveId == condition.objectiveId);
        QuestObjectiveData objective = quest.objectives[index];

        if (quest.IsSharedHubQuest)
        {
            QuestRecord record = hub.GetRecord(quest.questId);
            bool active = record != null && record.CanAdvanceObjective(quest, index,
                objective.objectiveType, objective.TargetId);
            reason = active ? null : quest.questName + ": required HUB objective is not active.";
            return active;
        }

        bool anyNeeds = false;
        foreach (QuestViewer viewer in viewers)
        {
            if (quest.questType == QuestType.Destiny &&
                viewer.Participant.DestinyId != quest.requiredDestiny.destinyId)
                continue;

            QuestRecord record = viewer.Personal.GetRecord(quest.questId);
            bool active = record != null && record.CanAdvanceObjective(quest, index,
                objective.objectiveType, objective.TargetId);

            if (quest.questType == QuestType.Board)
            {
                // Ineligible personal Board players never block another player.
                if (active && QuestRequirements.CanGenerateContent(quest,
                    new[] { viewer.Participant }, HubStatus, QuestContentGate.Active, out _))
                    anyNeeds = true;
                continue;
            }

            // Main/Destiny: any relevant player behind this exact step blocks
            // the content. Players who already finished the step do not block.
            QuestObjectiveProgress progress = record?.GetObjective(objective.objectiveId);
            bool ahead = progress != null && progress.amount >= objective.requiredAmount;
            if (!active && !ahead)
            {
                reason = "Character " + viewer.Participant.CharacterId +
                    " is behind objective " + objective.objectiveId + ".";
                return false;
            }
            if (active) anyNeeds = true;
        }

        reason = anyNeeds ? null : quest.questName + ": nobody needs this objective.";
        return anyNeeds;
    }
}
