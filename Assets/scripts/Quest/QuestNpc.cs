using System;
using System.Text;
using UnityEngine;

public enum QuestNpcAction
{
    Talk = 0,
    Accept = 1,
    Complete = 2,
    FinishObjective = 3,
    ClaimSmallTalk = 4,
    DeliverItem = 5,
    InteractObjective = 6,
    RescueObjective = 7
}

public enum QuestInteractionKind
{
    NPC = 0,
    Board = 1,
    QuestObject = 2
}

// An independent view for the local owner or for the authoritative host.
public sealed class QuestViewer
{
    public readonly QuestParticipant Participant;
    public readonly QuestProgressData Personal;
    public readonly QuestProgressData Hub;

    public QuestViewer(string characterId, int level, string destinyId,
        QuestProgressData personal, QuestProgressData hub)
    {
        Personal = personal;
        Hub = hub;
        Participant = new QuestParticipant(characterId, level, destinyId,
            quest => Personal.GetStatus(quest.questId));
    }

    public QuestStatus Status(QuestData quest)
    {
        return quest.IsSharedHubQuest ? Hub.GetStatus(quest.questId) : Personal.GetStatus(quest.questId);
    }

    public bool CanAccept(QuestData quest)
    {
        return QuestRequirements.CanAccept(quest, Participant, q => Hub.GetStatus(q.questId), out _);
    }
}

// Scene-placed non-combat NPC. Root stays active on every peer.
// Only the child containing visuals is toggled per local player.
[DisallowMultipleComponent]
public class QuestNpc : MonoBehaviour
{
    [Header("Identity")]
    public string npcId;
    public string npcName;
    public GameObject visualRoot;
    [Min(0.5f)] public float interactionRange = 2.5f;

    [Header("Interaction Kind")]
    public QuestInteractionKind interactionKind = QuestInteractionKind.NPC;
    [Tooltip("Allow RescueNPC objectives targeting this NPC's ID.")]
    public bool rescueTarget;
    [Tooltip("Optional: hide this target after the matching RescueNPC objective in Visibility Quest is finished. Turn the quest in at another NPC.")]
    public bool hideAfterRescue;

    public bool IsBoard => interactionKind == QuestInteractionKind.Board;
    public bool IsQuestObject => interactionKind == QuestInteractionKind.QuestObject;
    public bool IsNormalNpc => interactionKind == QuestInteractionKind.NPC;

    public bool SupportsQuest(QuestData quest)
    {
        return quest != null && (IsNormalNpc || (IsBoard && quest.questType == QuestType.Board));
    }

    public bool SupportsObjective(QuestObjectiveType type)
    {
        switch (type)
        {
            case QuestObjectiveType.TalkToNPC: return IsNormalNpc;
            case QuestObjectiveType.Interact: return IsQuestObject;
            case QuestObjectiveType.RescueNPC: return IsNormalNpc && rescueTarget;
            default: return false;
        }
    }

    public bool CanOffer(QuestData quest) => SupportsQuest(quest) && quest.giverNpcId == npcId;
    public bool CanTurnIn(QuestData quest) => SupportsQuest(quest) && quest.turnInNpcId == npcId;

    [Header("Interaction Prompt")]
    [Tooltip("Optional empty Transform placed above this NPC's head.")]
    public Transform promptAnchor;

    [Tooltip("World-space offset used if Prompt Anchor is not assigned.")]
    public Vector2 promptOffset = new Vector2(0f, 1.8f);

    public Vector3 GetPromptWorldPosition()
    {
        return promptAnchor != null
            ? promptAnchor.position
            : transform.position + new Vector3(promptOffset.x, promptOffset.y, 0f);
    }

    [Header("Personal visibility")]
    public DestinyData requiredDestiny;
    public QuestData visibilityQuest;
    public QuestStatus visibleFrom = QuestStatus.Completed;
    public bool hideAfterCompleted;

    [Header("Additional visibility conditions")]
    [Tooltip("Evaluated per viewer on client AND server. Existing conditions above are also required.")]
    public QuestNpcVisibilityRules visibilityRules = new QuestNpcVisibilityRules();

    [Header("Dialogue")]
    [Tooltip("Optional full-body portrait shown in the dialogue Canvas.")]
    public Sprite dialoguePortrait;

    [TextArea(2, 6)] public string idleDialogue = "Greetings.";

    [Header("Small Talk")]
    [Tooltip("Each entry creates a separate button in the Talk menu.")]
    public SmallTalkTopic[] smallTalkTopics = new SmallTalkTopic[0];

    // Preserve old Inspector data. Used only as a fallback if no topics exist.
    [HideInInspector]
    public QuestOfferDialogueLine[] smallTalkDialogue = new QuestOfferDialogueLine[0];

    public SmallTalkTopic GetSmallTalkTopic(string id)
    {
        if (!SmallTalkTopic.IsValidId(id) || smallTalkTopics == null)
            return null;

        SmallTalkTopic found = null;
        foreach (SmallTalkTopic topic in smallTalkTopics)
        {
            if (topic == null || topic.topicId != id)
                continue;
            if (found != null || !topic.IsValid())
                return null;
            found = topic;
        }
        return found;
    }

    private void Awake()
    {
        SetLocalVisibility(false);
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(npcId) && npcId == npcId.Trim() &&
        Encoding.UTF8.GetByteCount(npcId) <= 125 &&
        !string.IsNullOrWhiteSpace(npcName) &&
        visualRoot != null && visualRoot != gameObject &&
        visualRoot.transform.IsChildOf(transform) &&
        interactionRange >= 0.5f &&
        Enum.IsDefined(typeof(QuestInteractionKind), interactionKind) &&
        Enum.IsDefined(typeof(QuestStatus), visibleFrom);

    public bool CanSee(QuestViewer viewer)
    {
        if (!IsConfigured || viewer == null)
            return false;

        if (requiredDestiny != null && viewer.Participant.DestinyId != requiredDestiny.destinyId)
            return false;

        if (visibilityQuest != null)
        {
            QuestStatus status = viewer.Status(visibilityQuest);
            if ((int)status < (int)visibleFrom ||
                (hideAfterCompleted && status == QuestStatus.Completed))
                return false;
        }
        if (IsNormalNpc && rescueTarget && hideAfterRescue && visibilityQuest != null)
        {
            QuestRecord record = (visibilityQuest.IsSharedHubQuest ? viewer.Hub : viewer.Personal)
                .GetRecord(visibilityQuest.questId);
            if (record != null && record.HasCompletedTarget(visibilityQuest, QuestObjectiveType.RescueNPC, npcId))
                return false;
        }

        QuestDatabase database = QuestManager.Instance != null ? QuestManager.Instance.Database : null;
        return visibilityRules == null || visibilityRules.Allows(viewer, database);
    }

    public bool IsInRange(Transform player)
    {
        return player != null && Vector2.Distance(transform.position, player.position) <= interactionRange;
    }

    public void SetLocalVisibility(bool visible)
    {
        if (visualRoot != null && visualRoot != gameObject && visualRoot.activeSelf != visible)
            visualRoot.SetActive(visible);
    }
}
