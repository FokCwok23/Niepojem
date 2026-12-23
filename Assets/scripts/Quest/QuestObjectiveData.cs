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

    public bool IsValid()
    {
        return !string.IsNullOrWhiteSpace(objectiveId) &&
            objectiveId == objectiveId.Trim() &&
            !string.IsNullOrWhiteSpace(targetId) &&
            targetId == targetId.Trim() &&
            requiredAmount > 0 &&
            Enum.IsDefined(typeof(QuestObjectiveType), objectiveType);
    }
}
