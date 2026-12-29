using System;
using UnityEngine;

// In-memory tests. Does not touch character/HUB files or spawn objects.
// Open QuestManager -> context menu -> Quest Debug/Test Gameplay Integration.
public static class QuestGameplayIntegrationSelfTest
{
    public static void Run()
    {
        QuestData quest = ScriptableObject.CreateInstance<QuestData>();
        int passed = 0;
        try
        {
            quest.questId = "test_gameplay_events";
            quest.questName = "Gameplay Events Test";
            quest.questType = QuestType.MainStory;

            Check("Normal kill classification", QuestGameplayEvents.TryGetKillType(QuestEnemyRank.Enemy,
                out QuestObjectiveType normal) && normal == QuestObjectiveType.KillEnemy, ref passed);
            Check("Elite kill classification", QuestGameplayEvents.TryGetKillType(QuestEnemyRank.Elite,
                out QuestObjectiveType elite) && elite == QuestObjectiveType.KillElite, ref passed);
            Check("Boss kill classification", QuestGameplayEvents.TryGetKillType(QuestEnemyRank.Boss,
                out QuestObjectiveType boss) && boss == QuestObjectiveType.KillBoss, ref passed);
            Check("Invalid rank rejected", !QuestGameplayEvents.TryGetKillType((QuestEnemyRank)99, out _),
                ref passed);

            quest.sequentialObjectives = true;
            quest.objectives = new[]
            {
                Goal("kill", QuestObjectiveType.KillEnemy, "tree_slam", 2),
                Goal("collect", QuestObjectiveType.CollectItem, "wood", 3),
                Goal("extract", QuestObjectiveType.Extract, "map_forest", 1)
            };
            QuestRecord record = QuestRecord.Create(quest);
            Check("Collect locked before kills", !record.ApplyEvent(quest, QuestObjectiveType.CollectItem,
                "wood", 3), ref passed);
            Check("Wrong rank rejected", !record.ApplyEvent(quest, QuestObjectiveType.KillElite,
                "tree_slam", 1), ref passed);
            Check("Wrong ID rejected", !record.ApplyEvent(quest, QuestObjectiveType.KillEnemy,
                "other_mob", 1), ref passed);
            Check("Actual kill +1", record.ApplyEvent(quest, QuestObjectiveType.KillEnemy, "tree_slam", 1) &&
                record.GetObjective("kill").amount == 1, ref passed);
            Check("Second kill", record.ApplyEvent(quest, QuestObjectiveType.KillEnemy, "tree_slam", 1) &&
                record.GetObjective("kill").amount == 2, ref passed);
            Check("Partial pickup", record.ApplyEvent(quest, QuestObjectiveType.CollectItem, "wood", 2) &&
                record.GetObjective("collect").amount == 2, ref passed);
            Check("Failed/zero pickup rejected", !record.ApplyEvent(quest, QuestObjectiveType.CollectItem,
                "wood", 0), ref passed);
            Check("Extract locked before collect", !QuestGameplayEvents.ApplyExtraction(record, quest,
                "map_forest"), ref passed);
            Check("Collection capped", record.ApplyEvent(quest, QuestObjectiveType.CollectItem, "wood", 100) &&
                record.GetObjective("collect").amount == 3, ref passed);
            Check("Wrong extraction map", !QuestGameplayEvents.ApplyExtraction(record, quest, "map_cave"),
                ref passed);

            QuestRecord staged = record.Copy();
            Check("Stage valid extraction", QuestGameplayEvents.ApplyExtraction(staged, quest, "map_forest") &&
                staged.status == QuestStatus.ReadyToTurnIn && staged.MatchesDefinition(quest), ref passed);
            Check("Staging keeps original unchanged", record.status == QuestStatus.Active &&
                record.GetObjective("extract").amount == 0, ref passed);
            Check("Ready goal cannot be counted again", !QuestGameplayEvents.ApplyExtraction(staged, quest,
                "map_forest"), ref passed);

            quest.objectives = new[]
            {
                Goal("any", QuestObjectiveType.Extract, QuestGameplayEvents.AnyExtraction, 1),
                Goal("specific", QuestObjectiveType.Extract, "map_forest", 1)
            };
            record = QuestRecord.Create(quest);
            Check("Generic extraction accepts map", QuestGameplayEvents.ApplyExtraction(record, quest, "map_cave") &&
                record.GetObjective("any").amount == 1 && record.GetObjective("specific").amount == 0, ref passed);
            record = QuestRecord.Create(quest);
            Check("One sequential goal per extraction", QuestGameplayEvents.ApplyExtraction(record, quest, "map_forest") &&
                record.GetObjective("any").amount == 1 && record.GetObjective("specific").amount == 0, ref passed);
            Check("Second sequential extraction", QuestGameplayEvents.ApplyExtraction(record, quest, "map_forest") &&
                record.status == QuestStatus.ReadyToTurnIn, ref passed);
            quest.sequentialObjectives = false;
            record = QuestRecord.Create(quest);
            Check("Parallel extraction goals advance together", QuestGameplayEvents.ApplyExtraction(record, quest, "map_forest") &&
                record.GetObjective("any").amount == 1 && record.GetObjective("specific").amount == 1 &&
                record.status == QuestStatus.ReadyToTurnIn, ref passed);

            Debug.Log("[QuestGameplayIntegrationSelfTest] PASS: " + passed + " checks.");
        }
        catch (Exception exception)
        {
            Debug.LogError("[QuestGameplayIntegrationSelfTest] FAIL after " + passed + " checks: " + exception);
        }
        finally
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(quest);
            else UnityEngine.Object.DestroyImmediate(quest);
        }
    }

    private static QuestObjectiveData Goal(string id, QuestObjectiveType type, string target, int amount)
    {
        return new QuestObjectiveData
        {
            objectiveId = id,
            objectiveType = type,
            targetId = target,
            requiredAmount = amount
        };
    }

    private static void Check(string name, bool result, ref int passed)
    {
        if (!result) throw new InvalidOperationException(name);
        passed++;
    }
}
