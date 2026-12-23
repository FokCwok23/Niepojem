using UnityEngine;
using System;

// In-memory tests. Does not read/write the HUB or character saves.
public static class QuestRuntimeSelfTest
{
    public static void Run()
    {
        QuestData quest = ScriptableObject.CreateInstance<QuestData>();
        try
        {
            quest.questId = "test_runtime";
            quest.questName = "Test Runtime";
            quest.questType = QuestType.MainStory;
            quest.sequentialObjectives = true;
            quest.objectives = new[]
            {
                new QuestObjectiveData
                {
                    objectiveId = "kill",
                    objectiveType = QuestObjectiveType.KillEnemy,
                    targetId = "enemy",
                    requiredAmount = 2
                },
                new QuestObjectiveData
                {
                    objectiveId = "talk",
                    objectiveType = QuestObjectiveType.TalkToNPC,
                    targetId = "npc",
                    requiredAmount = 1
                }
            };

            int passed = 0;
            QuestProgressData journal = new QuestProgressData();
            Check("New journal: not started", journal.GetStatus(quest.questId) == QuestStatus.NotStarted, ref passed);

            QuestRecord record = QuestRecord.Create(quest);
            journal.Upsert(record);
            Check("Accepted record valid", record.MatchesDefinition(quest) && journal.GetStatus(quest.questId) == QuestStatus.Active, ref passed);
            Check("Sequential objective locked", !record.ApplyEvent(quest, QuestObjectiveType.TalkToNPC, "npc", 1), ref passed);
            Check("Wrong enemy ignored", !record.ApplyEvent(quest, QuestObjectiveType.KillEnemy, "wrong", 1), ref passed);
            Check("First kill", record.ApplyEvent(quest, QuestObjectiveType.KillEnemy, "enemy", 1) &&
                record.GetObjective("kill").amount == 1, ref passed);
            Check("Progress capped", record.ApplyEvent(quest, QuestObjectiveType.KillEnemy, "enemy", int.MaxValue) &&
                record.GetObjective("kill").amount == 2, ref passed);
            Check("Last objective unlocked", record.ApplyEvent(quest, QuestObjectiveType.TalkToNPC, "npc", 1) &&
                record.status == QuestStatus.ReadyToTurnIn, ref passed);
            Check("Finished objective cannot be repeated", !record.ApplyEvent(quest, QuestObjectiveType.TalkToNPC, "npc", 1), ref passed);
            record.status = QuestStatus.Completed;
            journal.Upsert(record);
            Check("Completed state valid", record.MatchesDefinition(quest) &&
                journal.GetStatus(quest.questId) == QuestStatus.Completed, ref passed);
            QuestProgressData copy = journal.Copy();
            Check("JSON round trip", QuestProgressData.IsStructurallyValid(copy) &&
                copy.GetStatus(quest.questId) == QuestStatus.Completed &&
                copy.GetRecord(quest.questId).GetObjective("kill").amount == 2, ref passed);
            copy.GetRecord(quest.questId).GetObjective("kill").amount = 999;
            Check("Impossible progress rejected", !copy.GetRecord(quest.questId).MatchesDefinition(quest), ref passed);
            Check("Original unchanged", journal.GetRecord(quest.questId).GetObjective("kill").amount == 2, ref passed);
            copy.records.Add(copy.records[0].Copy());
            Check("Duplicate saved quest rejected", !QuestProgressData.IsStructurallyValid(copy), ref passed);
            Check("Old saves compatible", QuestProgressData.IsStructurallyValid(null), ref passed);
            Debug.Log("[QuestRuntimeSelfTest] PASS: " + passed + " checks.");
        }
        catch (Exception exception)
        {
            Debug.LogError("[QuestRuntimeSelfTest] FAIL: " + exception.Message);
        }
        finally
        {
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(quest);
            else
                UnityEngine.Object.DestroyImmediate(quest);
        }
    }

    private static void Check(string name, bool result, ref int passed)
    {
        if (!result)
            throw new InvalidOperationException(name);
        passed++;
    }
}
