using System;
using System.Collections.Generic;
using UnityEngine;

public enum QuestDialogueSpeaker
{
    NPC = 0,
    Player = 1
}

[Serializable]
public class QuestOfferDialogueLine
{
    public QuestDialogueSpeaker speaker;
    [TextArea(2, 8)] public string text;

    [Tooltip("Optional sprite for this dialogue page, regardless of who is speaking.")]
    public Sprite portraitOverride;

    [Tooltip("If no override is assigned, retain the previous page's portrait in this conversation. Otherwise use the NPC's default portrait.")]
    public bool keepPreviousPortrait;
}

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

    [Header("Quest Offer Dialogue")]
    [Tooltip("Conversation shown after the NPC greeting and before the quest can be accepted.")]
    public QuestOfferDialogueLine[] offerDialogue = new QuestOfferDialogueLine[0];

    [Tooltip("Optional portrait on the Accept/Decline page. Empty = last dialogue page's portrait, or NPC default.")]
    public Sprite offerReviewPortrait;

    [Header("Quest Completion Dialogue")]
    [Tooltip("Conversation shown before turning in a quest with complete objectives.")]
    public QuestOfferDialogueLine[] completionDialogue = new QuestOfferDialogueLine[0];

    [Header("Custom Quest Button Texts (Optional)")]
    [Tooltip("Empty = use the global Canvas text. Token: {quest}.")]
    public string offerButtonText;
    [Tooltip("Empty = use the global Canvas text. Token: {quest}.")]
    public string acceptButtonText;
    [Tooltip("Empty = use the global Canvas text. Token: {quest}.")]
    public string declineButtonText;
    [Tooltip("Empty = use the global Canvas text. Token: {quest}.")]
    public string turnInButtonText;
    [Tooltip("Empty = use the global Canvas text. Token: {quest}.")]
    public string completeButtonText;

    [Header("Rewards")]
    public QuestRewardData rewards = new QuestRewardData();

    [Header("Quest Board")]
    [Tooltip("If enabled, a completed Board quest can be accepted again.")]
    public bool repeatableBoardQuest = true;

    public bool IsSharedHubQuest => questType == QuestType.Hub;
    public bool IsRepeatable => questType == QuestType.Board && repeatableBoardQuest;

    public bool IsValid(out string error)
    {
        if (string.IsNullOrWhiteSpace(questId) || questId != questId.Trim() ||
            System.Text.Encoding.UTF8.GetByteCount(questId) > 125)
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

        if ((!string.IsNullOrEmpty(giverNpcId) &&
             (giverNpcId != giverNpcId.Trim() || System.Text.Encoding.UTF8.GetByteCount(giverNpcId) > 125)) ||
            (!string.IsNullOrEmpty(turnInNpcId) &&
             (turnInNpcId != turnInNpcId.Trim() || System.Text.Encoding.UTF8.GetByteCount(turnInNpcId) > 125)))
        {
            error = "Invalid NPC ID.";
            return false;
        }

        if (rewards != null && (!rewards.IsValid() || (IsSharedHubQuest && rewards.HasRewards)))
        {
            error = "Invalid rewards. HUB quests use shared unlocks, not personal rewards.";
            return false;
        }

        if (objectives == null || objectives.Length == 0)
        {
            error = "Quest requires at least one objective.";
            return false;
        }

        HashSet<string> objectiveIds = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> oneShotTargets = new HashSet<string>(StringComparer.Ordinal);

        foreach (QuestObjectiveData objective in objectives)
        {
            if (objective == null || !objective.IsValid())
            {
                error = "Missing or invalid objective.";
                return false;
            }

            if (objective.objectiveType == QuestObjectiveType.DeliverItem &&
                !ItemDatabase.IsValidItemId(objective.GetDeliveryNpcId(this)))
            {
                error = "Delivery objective needs a receiving NPC ID: " + objective.objectiveId;
                return false;
            }

            if (objective.IsOneShotWorldObjective &&
                !oneShotTargets.Add((int)objective.objectiveType + ":" + objective.TargetId))
            {
                error = "Duplicate one-time world objective target: " + objective.TargetId;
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
