using System;
using System.Collections.Generic;
using UnityEngine;

// Small editor-friendly smoke test, without UnityEditor or external packages.
// Creates only temporary in-memory ScriptableObjects.
public static class QuestRulesSelfTest
{
    public static void Run()
    {
        List<UnityEngine.Object> temporary = new List<UnityEngine.Object>();

        try
        {
            DestinyData exile = CreateDestiny("test_exile", temporary);
            DestinyData seeker = CreateDestiny("test_seeker", temporary);
            QuestData main = CreateQuest("main_test", QuestType.MainStory, null, temporary);
            QuestData side = CreateQuest("side_test", QuestType.Destiny, exile, temporary);
            QuestData otherSide = CreateQuest("other_side_test", QuestType.Destiny, seeker, temporary);
            QuestData hub = CreateQuest("hub_test", QuestType.Hub, null, temporary);
            QuestData board = CreateQuest("board_test", QuestType.Board, null, temporary);
            QuestData prior = CreateQuest("prior_test", QuestType.MainStory, null, temporary);
            main.prerequisiteQuests = new[] { prior };

            QuestParticipant active = new QuestParticipant("a", 10, exile.destinyId,
                q => q == prior ? QuestStatus.Completed : QuestStatus.Active);

            QuestParticipant behind = new QuestParticipant("b", 10, exile.destinyId,
                q => QuestStatus.NotStarted);

            QuestParticipant sameReady = new QuestParticipant("c", 10, exile.destinyId,
                q => QuestStatus.Completed);

            QuestParticipant different = new QuestParticipant("d", 10, seeker.destinyId,
                q => q == otherSide ? QuestStatus.Active : QuestStatus.NotStarted);

            QuestParticipant unlocked = new QuestParticipant("e", 10, exile.destinyId,
                q => q == prior ? QuestStatus.Completed : QuestStatus.NotStarted);

            Func<QuestData, QuestStatus> hostActive = q => QuestStatus.Active;
            Func<QuestData, QuestStatus> hostNotStarted = q => QuestStatus.NotStarted;

            int passed = 0;

            Check("Main behind blocks", !CanGenerate(main, active, behind, hostActive), ref passed);
            Check("Main completed does not block", CanGenerate(main, active, sameReady, hostActive), ref passed);
            Check("Main not accepted blocks active content", !CanGenerate(main, active, unlocked, hostActive), ref passed);
            Check("Main unlocked content is discoverable",
                QuestRequirements.CanGenerateContent(main, new[] { active, unlocked }, hostActive,
                    QuestContentGate.Unlocked, out _), ref passed);
            Check("Different Destiny does not block", CanGenerate(side, active, different, hostActive), ref passed);
            Check("Same Destiny behind blocks", !CanGenerate(side, active, behind, hostActive), ref passed);
            Check("Two distinct paths eligible in same party",
                CanGenerate(side, active, different, hostActive) &&
                CanGenerate(otherSide, active, different, hostActive), ref passed);
            Check("Completed-only party does not spawn active content",
                !QuestRequirements.CanGenerateContent(main, new[] { sameReady }, hostActive,
                    QuestContentGate.Active, out _), ref passed);
            Check("HUB uses host progress", CanGenerate(hub, behind, different, hostActive), ref passed);
            Check("HUB cannot spawn before acceptance",
                !CanGenerate(hub, active, behind, hostNotStarted), ref passed);
            Check("Board does not block other players", CanGenerate(board, active, behind, hostActive), ref passed);
            Check("Cannot accept without prerequisites",
                !QuestRequirements.CanAccept(main, behind, hostActive, out _), ref passed);
            Check("Can accept unlocked main",
                QuestRequirements.CanAccept(main, unlocked, hostActive, out _), ref passed);
            Check("Wrong Destiny cannot accept",
                !QuestRequirements.CanAccept(side, different, hostActive, out _), ref passed);
            Check("Board repeatable after completion",
                QuestRequirements.CanAccept(board, sameReady, hostActive, out _), ref passed);
            Check("Incomplete party fails closed",
                !CanGenerate(side, active, null, hostActive), ref passed);

            QuestDatabase database = ScriptableObject.CreateInstance<QuestDatabase>();
            temporary.Add(database);
            database.quests = new[] { main, side, otherSide, hub, board, prior };

            Check("Valid database", database.ValidateDatabase(out _), ref passed);
            prior.prerequisiteQuests = new[] { main };
            Check("Circular prerequisites rejected", !database.ValidateDatabase(out _), ref passed);
            prior.prerequisiteQuests = new QuestData[0];
            board.questId = main.questId;
            Check("Duplicate quest ID rejected", !database.ValidateDatabase(out _), ref passed);

            Debug.Log("[QuestRulesSelfTest] PASS: " + passed + " checks.");
        }
        catch (Exception exception)
        {
            Debug.LogError("[QuestRulesSelfTest] FAIL: " + exception.Message);
        }
        finally
        {
            foreach (UnityEngine.Object obj in temporary)
            {
                if (obj == null)
                    continue;

                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(obj);
                else
                    UnityEngine.Object.DestroyImmediate(obj);
            }
        }
    }

    private static bool CanGenerate(QuestData quest, QuestParticipant a,
        QuestParticipant b, Func<QuestData, QuestStatus> hubStatus)
    {
        return QuestRequirements.CanGenerateContent(quest, new[] { a, b },
            hubStatus, QuestContentGate.Active, out _);
    }

    private static DestinyData CreateDestiny(string id, List<UnityEngine.Object> temporary)
    {
        DestinyData destiny = ScriptableObject.CreateInstance<DestinyData>();
        temporary.Add(destiny);
        destiny.destinyId = id;
        destiny.destinyName = id;
        return destiny;
    }

    private static QuestData CreateQuest(string id, QuestType type,
        DestinyData destiny, List<UnityEngine.Object> temporary)
    {
        QuestData quest = ScriptableObject.CreateInstance<QuestData>();
        temporary.Add(quest);
        quest.questId = id;
        quest.questName = id;
        quest.questType = type;
        quest.requiredDestiny = destiny;
        quest.objectives = new[]
        {
            new QuestObjectiveData
            {
                objectiveId = "test_objective",
                objectiveType = QuestObjectiveType.KillEnemy,
                targetId = "test_enemy",
                requiredAmount = 1
            }
        };
        return quest;
    }

    private static void Check(string name, bool result, ref int passed)
    {
        if (!result)
            throw new InvalidOperationException(name);

        passed++;
    }
}
