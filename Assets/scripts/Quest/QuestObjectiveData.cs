using System;
using UnityEngine;

[Serializable]
public class QuestObjectiveData
{
    [Tooltip("Stable ID unique within this quest.")]
    public string objectiveId;

    public QuestObjectiveType objectiveType;

    [Tooltip("ID of the NPC, enemy, item, location or interaction.")]
    public string targetId;

    [Min(1)]
    public int requiredAmount = 1;

    [TextArea(1, 4)]
    public string description;

    [Header("Delivery (DeliverItem only)")]
    [Tooltip("Item to consume. If assigned, its ID takes priority over Target Id.")]
    public ItemData deliveryItem;

    [Tooltip("NPC receiving these items. Empty = quest Turn In Npc Id.")]
    public string deliveryNpcId;

    public string TargetId => objectiveType == QuestObjectiveType.DeliverItem && deliveryItem != null
        ? deliveryItem.itemId : targetId;

    public string GetDeliveryNpcId(QuestData quest)
    {
        return string.IsNullOrEmpty(deliveryNpcId) ? quest?.turnInNpcId : deliveryNpcId;
    }

    // These are unique world events, not repeatable counters.
    public bool IsOneShotWorldObjective =>
        objectiveType == QuestObjectiveType.Interact ||
        objectiveType == QuestObjectiveType.RescueNPC ||
        objectiveType == QuestObjectiveType.EnterLocation ||
        objectiveType == QuestObjectiveType.ExploreRoom;

    [Header("Objective Dialogue (TalkToNPC / DeliverItem / Interact / RescueNPC)")]
    [Tooltip("Optional conversation with the target or receiving NPC.")]
    public QuestOfferDialogueLine[] objectiveDialogue = new QuestOfferDialogueLine[0];

    [Tooltip("Optional objective menu button. Empty = Canvas text. Tokens: {quest}, {objective}, and for delivery {item}, {amount}.")]
    public string menuButtonText;

    [Tooltip("Optional final dialogue button label. Empty = Canvas text. Tokens: {quest}, {objective}, and for delivery {item}, {amount}.")]
    public string finishButtonText;

    public bool IsValid()
    {
        return !string.IsNullOrWhiteSpace(objectiveId) &&
            objectiveId == objectiveId.Trim() &&
            !string.IsNullOrWhiteSpace(TargetId) &&
            TargetId == TargetId.Trim() &&
            (objectiveType != QuestObjectiveType.DeliverItem ||
                (ItemDatabase.IsValidItemId(TargetId) &&
                 requiredAmount <= 10000 &&
                 (string.IsNullOrEmpty(deliveryNpcId) ||
                  ItemDatabase.IsValidItemId(deliveryNpcId)))) &&
            requiredAmount > 0 &&
            (!IsOneShotWorldObjective || (requiredAmount == 1 && ItemDatabase.IsValidItemId(TargetId))) &&
            Enum.IsDefined(typeof(QuestObjectiveType), objectiveType);
    }
}
