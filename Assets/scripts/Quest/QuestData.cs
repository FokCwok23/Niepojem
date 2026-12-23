using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NewQuest", menuName = "Quests/Quest")]
public class QuestData : ScriptableObject
{
    [Header("General")]
    [Tooltip("Unique, permanent ID. Never change after releasing a quest.")]
    public string questId;
    public string questName;
    public QuestType questType;

    [TextArea(3, 8)]
    public string description;

    [Header("Requirements")]
    [Tooltip("Required only for Destiny quests.")]
    public DestinyData requiredDestiny;

    [Min(1)]
    public int minimumLevel = 1;

    [Tooltip("All listed quests must be completed.")]
    public QuestData[] prerequisiteQuests = new QuestData[0];

    [Header("Objectives")]
    [Tooltip("If enabled, objectives unlock in list order.")]
    public bool sequentialObjectives = true;

    public QuestObjectiveData[] objectives = new QuestObjectiveData[0];

    [Header("NPCs")]
    [Tooltip("Optional NPC ID used to accept the quest.")]
    public string giverNpcId;

    [Tooltip("Optional NPC ID used to turn in the quest.")]
    public string turnInNpcId;

    public bool IsSharedHubQuest => questType == QuestType.Hub;
    public bool IsRepeatable => questType == QuestType.Board;

    public bool IsValid(out string error)
    {
        if (string.IsNullOrWhiteSpace(questId) || questId != questId.Trim())
        {
            error = "Missing or invalid quest ID.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(questName))
        {
            error = "Missing quest name.";
            return false;
        }

        if (!Enum.IsDefined(typeof(QuestType), questType) || minimumLevel < 1)
        {
            error = "Invalid quest type or minimum level.";
            return false;
        }

        if (questType == QuestType.Destiny)
        {
            if (requiredDestiny == null || !requiredDestiny.IsValid())
            {
                error = "Destiny quest needs a valid Destiny asset.";
                return false;
            }
        }
        else if (requiredDestiny != null)
        {
            error = "Required Destiny is only used for Destiny quests.";
            return false;
        }

        // HUB progression must remain independent of character death.
        if (IsSharedHubQuest && minimumLevel != 1)
        {
            error = "HUB quests must use minimum level 1.";
            return false;
        }

        if (objectives == null || objectives.Length == 0)
        {
            error = "Quest requires at least one objective.";
            return false;
        }

        HashSet<string> objectiveIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (QuestObjectiveData objective in objectives)
        {
            if (objective == null || !objective.IsValid())
            {
                error = "Missing or invalid objective.";
                return false;
            }

            if (!objectiveIds.Add(objective.objectiveId))
            {
                error = "Duplicate objective ID: " + objective.objectiveId;
                return false;
            }
        }

        HashSet<string> prerequisiteIds = new HashSet<string>(StringComparer.Ordinal);

        if (prerequisiteQuests != null)
        {
            foreach (QuestData prerequisite in prerequisiteQuests)
            {
                if (prerequisite == null ||
                    string.IsNullOrWhiteSpace(prerequisite.questId) ||
                    prerequisite == this || prerequisite.questId == questId)
                {
                    error = "Invalid or self-referencing prerequisite.";
                    return false;
                }

                if (!prerequisiteIds.Add(prerequisite.questId))
                {
                    error = "Duplicate prerequisite: " + prerequisite.questId;
                    return false;
                }

                if (prerequisite.IsRepeatable)
                {
                    error = "Repeatable Board quests cannot be prerequisites.";
                    return false;
                }

                if (IsSharedHubQuest && !prerequisite.IsSharedHubQuest)
                {
                    error = "HUB quests can only require other HUB quests.";
                    return false;
                }

                if (prerequisite.questType == QuestType.Destiny &&
                    questType != QuestType.Board &&
                    (questType != QuestType.Destiny ||
                     prerequisite.requiredDestiny != requiredDestiny))
                {
                    error = "This quest requires an incompatible Destiny path.";
                    return false;
                }
            }
        }

        error = null;
        return true;
    }
}
