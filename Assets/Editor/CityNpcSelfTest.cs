#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// Does not load scenes, touch disk saves or spawn game objects.
public static class CityNpcSelfTest
{
    [MenuItem("Tools/City/4 Test scene routing and NPC visibility")]
    private static void Run()
    {
        int passed = 0;
        QuestData quest = ScriptableObject.CreateInstance<QuestData>();
        QuestDatabase db = ScriptableObject.CreateInstance<QuestDatabase>();
        try
        {
            Check("HUB to City", ExpeditionScenes.TryGetSafeDestination(ExpeditionScenes.Hub, out string city) &&
                city == ExpeditionScenes.City, ref passed);
            Check("City to HUB", ExpeditionScenes.TryGetSafeDestination(ExpeditionScenes.City, out string hub) &&
                hub == ExpeditionScenes.Hub, ref passed);
            Check("Dungeon cannot use safe portal", !ExpeditionScenes.TryGetSafeDestination(ExpeditionScenes.Dungeon, out _),
                ref passed);
            Check("Encounter cannot use safe portal", !ExpeditionScenes.TryGetSafeDestination(ExpeditionScenes.Encounter, out _),
                ref passed);
            Check("City is safe, not a dungeon", ExpeditionScenes.IsSafe(ExpeditionScenes.City) &&
                !ExpeditionScenes.IsDungeon(ExpeditionScenes.City), ref passed);
            Check("Encounter and dungeon remain gameplay", ExpeditionScenes.IsGameplay(ExpeditionScenes.Encounter) &&
                ExpeditionScenes.IsGameplay(ExpeditionScenes.Dungeon), ref passed);
            Check("Menu excluded from gameplay", !ExpeditionScenes.IsGameplay("Menu"), ref passed);

            quest.questId = "test_city_rescue";
            quest.questName = "Rescue the traveller";
            quest.questType = QuestType.MainStory;
            quest.minimumLevel = 1;
            quest.giverNpcId = "guide";
            quest.turnInNpcId = "guide";
            quest.objectives = new[]
            {
                new QuestObjectiveData
                {
                    objectiveId = "rescue",
                    objectiveType = QuestObjectiveType.RescueNPC,
                    targetId = "traveller",
                    requiredAmount = 1
                }
            };
            db.quests = new[] { quest };
            Check("Valid rescue definition", db.ValidateDatabase(out _), ref passed);

            QuestRecord rescued = QuestRecord.Create(quest);
            Check("Rescue objective can be completed", rescued.ApplyTargetedObjectiveEvent(quest, 0,
                QuestObjectiveType.RescueNPC, "traveller", 1), ref passed);

            var personalA = new QuestProgressData();
            personalA.Upsert(rescued);
            var personalB = new QuestProgressData();
            personalB.Upsert(QuestRecord.Create(quest));
            var shared = new QuestProgressData();
            var a = new QuestViewer("player_a", 1, "", personalA, shared);
            var b = new QuestViewer("player_b", 1, "", personalB, shared);
            var condition = new QuestNpcVisibilityCondition
            {
                quest = quest, gate = QuestNpcVisibilityGate.RescuedNpc, rescuedNpcId = "traveller"
            };
            var rules = new QuestNpcVisibilityRules { conditions = new[] { condition } };

            Check("Rescuer sees NPC before turn-in", rules.Allows(a, db), ref passed);
            Check("Other player does not see NPC", !rules.Allows(b, db), ref passed);

            condition.gate = QuestNpcVisibilityGate.StatusAtLeast;
            condition.status = QuestStatus.Completed;
            Check("Completed-only NPC still hidden before turn-in", !rules.Allows(a, db), ref passed);
            rescued.status = QuestStatus.Completed;
            personalA.Upsert(rescued);
            Check("Turn-in unlocks completed-only NPC", rules.Allows(a, db), ref passed);
            Check("Other player remains locked", !rules.Allows(b, db), ref passed);

            condition.gate = QuestNpcVisibilityGate.RescuedNpc;
            condition.rescuedNpcId = "wrong_id";
            Check("Wrong rescue target rejected", !rules.Allows(a, db), ref passed);
            condition.rescuedNpcId = "traveller";
            quest.questType = QuestType.Hub;
            shared.Upsert(rescued);
            Check("Shared rescue visible to both players", rules.Allows(a, db) && rules.Allows(b, db), ref passed);

            Debug.Log("[CityNpcSelfTest] PASS: " + passed + " checks.");
        }
        catch (Exception exception)
        {
            Debug.LogError("[CityNpcSelfTest] FAIL after " + passed + " checks: " + exception);
        }
        finally
        {
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(quest);
                UnityEngine.Object.Destroy(db);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(quest);
                UnityEngine.Object.DestroyImmediate(db);
            }
        }
    }

    private static void Check(string name, bool result, ref int passed)
    {
        if (!result) throw new InvalidOperationException(name);
        passed++;
    }
}
#endif
