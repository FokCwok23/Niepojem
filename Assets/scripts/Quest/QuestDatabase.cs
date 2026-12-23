using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "QuestDatabase", menuName = "Quests/Database")]
public class QuestDatabase : ScriptableObject
{
    public QuestData[] quests = new QuestData[0];

    public QuestData GetQuest(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || quests == null)
            return null;

        QuestData found = null;

        foreach (QuestData quest in quests)
        {
            if (quest == null || quest.questId != id)
                continue;

            if (found != null)
                return null;

            found = quest;
        }

        return found;
    }

    public bool ValidateDatabase(out string error)
    {
        if (quests == null || quests.Length == 0)
        {
            error = "Quest database is empty.";
            return false;
        }

        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (QuestData quest in quests)
        {
            if (quest == null)
            {
                error = "Missing quest asset.";
                return false;
            }

            if (!quest.IsValid(out string questError))
            {
                error = quest.name + ": " + questError;
                return false;
            }

            if (!ids.Add(quest.questId))
            {
                error = "Duplicate quest ID: " + quest.questId;
                return false;
            }
        }

        foreach (QuestData quest in quests)
        {
            if (quest.prerequisiteQuests == null)
                continue;

            foreach (QuestData prerequisite in quest.prerequisiteQuests)
            {
                if (GetQuest(prerequisite.questId) != prerequisite)
                {
                    error = quest.questId + ": prerequisite not registered: " +
                        prerequisite.questId;
                    return false;
                }
            }
        }

        HashSet<QuestData> visiting = new HashSet<QuestData>();
        HashSet<QuestData> checkedQuests = new HashSet<QuestData>();

        foreach (QuestData quest in quests)
        {
            if (HasCycle(quest, visiting, checkedQuests))
            {
                error = "Circular prerequisites involving: " + quest.questId;
                return false;
            }
        }

        error = null;
        return true;
    }

    private static bool HasCycle(
        QuestData quest,
        HashSet<QuestData> visiting,
        HashSet<QuestData> checkedQuests)
    {
        if (checkedQuests.Contains(quest))
            return false;

        if (!visiting.Add(quest))
            return true;

        if (quest.prerequisiteQuests != null)
        {
            foreach (QuestData prerequisite in quest.prerequisiteQuests)
            {
                if (HasCycle(prerequisite, visiting, checkedQuests))
                    return true;
            }
        }

        visiting.Remove(quest);
        checkedQuests.Add(quest);
        return false;
    }

    [ContextMenu("Test Quest Rules")]
    public void TestQuestRules()
    {
        QuestRulesSelfTest.Run();
    }

    [ContextMenu("Validate Quest Database")]
    public void ValidateInInspector()
    {
        if (ValidateDatabase(out string error))
            Debug.Log("[QuestDatabase] All quests are valid: " + quests.Length, this);
        else
            Debug.LogError("[QuestDatabase] " + error, this);
    }
}
