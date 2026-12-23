using UnityEngine;
using System;
using System.Collections.Generic;

// In-memory tests. Does not read/write the HUB or character saves.
public static class QuestRuntimeSelfTest
{
    public static void Run()
    {
        QuestData quest = ScriptableObject.CreateInstance<QuestData>();
        ItemData testItem = null;
        QuestDatabase gateDatabase = null;
        DestinyData firstDestiny = null;
        DestinyData secondDestiny = null;
        QuestData secondPathQuest = null;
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
            // Targeted dialogue: multiple objectives may use exactly the same NPC.
            quest.objectives = new[]
            {
                new QuestObjectiveData { objectiveId = "first", objectiveType = QuestObjectiveType.TalkToNPC,
                    targetId = "npc", requiredAmount = 1 },
                new QuestObjectiveData { objectiveId = "second", objectiveType = QuestObjectiveType.TalkToNPC,
                    targetId = "npc", requiredAmount = 2 }
            };
            QuestRecord dialogue = QuestRecord.Create(quest);
            Check("Targeted sequential objective locked",
                !dialogue.ApplyTargetedObjectiveEvent(quest, 1, QuestObjectiveType.TalkToNPC, "npc", 1), ref passed);
            Check("Wrong NPC rejected",
                !dialogue.ApplyTargetedObjectiveEvent(quest, 0, QuestObjectiveType.TalkToNPC, "wrong", 1), ref passed);
            Check("Invalid objective index rejected",
                !dialogue.ApplyTargetedObjectiveEvent(quest, 99, QuestObjectiveType.TalkToNPC, "npc", 1), ref passed);
            Check("Only selected objective advances",
                dialogue.ApplyTargetedObjectiveEvent(quest, 0, QuestObjectiveType.TalkToNPC, "npc", 1) &&
                dialogue.GetObjective("first").amount == 1 && dialogue.GetObjective("second").amount == 0, ref passed);
            Check("Completed conversation cannot advance again",
                !dialogue.ApplyTargetedObjectiveEvent(quest, 0, QuestObjectiveType.TalkToNPC, "npc", 1), ref passed);
            Check("Repeated objective stays active until count reached",
                dialogue.ApplyTargetedObjectiveEvent(quest, 1, QuestObjectiveType.TalkToNPC, "npc", 1) &&
                dialogue.status == QuestStatus.Active && dialogue.GetObjective("second").amount == 1, ref passed);
            Check("Final conversation unlocks turn-in",
                dialogue.ApplyTargetedObjectiveEvent(quest, 1, QuestObjectiveType.TalkToNPC, "npc", 1) &&
                dialogue.status == QuestStatus.ReadyToTurnIn && dialogue.MatchesDefinition(quest), ref passed);

            quest.sequentialObjectives = false;
            dialogue = QuestRecord.Create(quest);
            Check("Parallel objective independent",
                dialogue.ApplyTargetedObjectiveEvent(quest, 1, QuestObjectiveType.TalkToNPC, "npc", 1) &&
                dialogue.GetObjective("first").amount == 0 && dialogue.GetObjective("second").amount == 1, ref passed);
            // Permanent Small Talk receipts are independent from quest records.
            string claim = SmallTalkTopic.ClaimKey("guide", "local_story");
            QuestProgressData receipts = new QuestProgressData();
            receipts.smallTalkClaims = null; // Simulates a legacy character.
            Check("Legacy small-talk receipts accepted",
                QuestProgressData.IsStructurallyValid(receipts), ref passed);
            Check("Permanent small-talk receipt added",
                receipts.TryAddSmallTalkClaim(claim) && receipts.HasSmallTalkClaim(claim), ref passed);
            Check("Permanent reward cannot be registered twice",
                !receipts.TryAddSmallTalkClaim(claim), ref passed);
            Check("Receipt survives save round trip",
                receipts.Copy().HasSmallTalkClaim(claim), ref passed);
            Check("Receipt does not create a quest record",
                receipts.records.Count == 0, ref passed);
            Check("Other NPC's same topic remains independent",
                receipts.TryAddSmallTalkClaim(SmallTalkTopic.ClaimKey("smith", "local_story")), ref passed);
            Check("Composite claims cannot collide",
                SmallTalkTopic.ClaimKey("ab", "c") != SmallTalkTopic.ClaimKey("a", "bc"), ref passed);
            Check("Malformed receipt rejected",
                !receipts.TryAddSmallTalkClaim("bad_key"), ref passed);
            QuestProgressData badReceipts = receipts.Copy();
            badReceipts.smallTalkClaims.Add(claim);
            Check("Duplicate saved small-talk receipts rejected",
                !QuestProgressData.IsStructurallyValid(badReceipts), ref passed);
            SmallTalkTopic testTopic = new SmallTalkTopic
            {
                topicId = "test",
                buttonText = "Tell me a story",
                rewards = new QuestRewardData { experience = 5 }
            };
            Check("Unlimited reward configuration rejected", !testTopic.IsValid(), ref passed);
            testTopic.rewardLimit = SmallTalkRewardLimit.OncePerDungeon;
            Check("Limited reward configuration accepted", testTopic.IsValid(), ref passed);
            // Random reward resolution is pure and can be verified without a network.
            QuestRewardData fixedReward = new QuestRewardData { experience = 25 };
            Check("Old fixed rewards remain valid",
                fixedReward.TryResolve(null, out QuestRewardData fixedResult) &&
                fixedResult.experience == 25 && !fixedResult.HasRandomRewards, ref passed);

            testItem = ScriptableObject.CreateInstance<ItemData>();
            testItem.itemId = "test_random_reward";
            testItem.itemName = "Test loot";
            QuestRewardData randomReward = new QuestRewardData
            {
                experience = 10,
                randomRolls = 2,
                randomPool = new[]
                {
                    new RandomQuestRewardEntry
                    {
                        kind = RandomQuestRewardKind.Item, item = testItem,
                        minAmount = 2, maxAmount = 4, weight = 3
                    },
                    new RandomQuestRewardEntry
                    {
                        kind = RandomQuestRewardKind.Experience,
                        minAmount = 5, maxAmount = 5, weight = 1
                    }
                }
            };
            Check("Random-only rewards counted",
                new QuestRewardData { randomPool = randomReward.randomPool }.HasRewards, ref passed);
            Check("Two distinct entries resolve once each",
                randomReward.TryResolve(new System.Random(7), out QuestRewardData mixed) &&
                mixed.experience == 15 && mixed.items.Length == 1 &&
                mixed.items[0].item == testItem, ref passed);
            Check("Quantity is in configured range",
                mixed.items[0].amount >= 2 && mixed.items[0].amount <= 4, ref passed);
            Check("Resolved rewards contain no random pool", !mixed.HasRandomRewards, ref passed);
            Check("Random asset remains unchanged",
                randomReward.experience == 10 && randomReward.randomPool.Length == 2 &&
                randomReward.randomRolls == 2 && randomReward.items.Length == 0, ref passed);
            randomReward.randomRolls = 3;
            Check("Too many draws without repeat rejected", !randomReward.IsValid(), ref passed);
            randomReward.allowRepeatedEntries = true;
            randomReward.randomPool = new[]
            {
                new RandomQuestRewardEntry
                {
                    kind = RandomQuestRewardKind.Experience,
                    minAmount = 2, maxAmount = 2, weight = 1
                }
            };
            Check("Repeated draw option works",
                randomReward.TryResolve(new System.Random(9), out QuestRewardData repeated) &&
                repeated.experience == 16, ref passed);
            randomReward.randomPool[0].weight = 0;
            Check("Zero weight rejected", !randomReward.IsValid(), ref passed);
            randomReward.randomPool[0].weight = 1;
            randomReward.randomPool[0].maxAmount = 1;
            Check("Invalid quantity range rejected", !randomReward.IsValid(), ref passed);
            randomReward.randomPool[0].maxAmount = 2;
            randomReward.experience = int.MaxValue;
            Check("XP overflow rejected", !randomReward.IsValid(), ref passed);
            randomReward.experience = 10;
            randomReward.randomRolls = 0;
            Check("Disabled pool preserves fixed rewards",
                randomReward.TryResolve(null, out QuestRewardData disabled) &&
                disabled.experience == 10 && !disabled.HasRandomRewards, ref passed);
            // Delivery definition, sequencing, and targeted progress.
            quest.turnInNpcId = "receiver";
            quest.sequentialObjectives = true;
            quest.objectives = new[]
            {
                new QuestObjectiveData
                {
                    objectiveId = "meet", objectiveType = QuestObjectiveType.TalkToNPC,
                    targetId = "guide", requiredAmount = 1
                },
                new QuestObjectiveData
                {
                    objectiveId = "delivery", objectiveType = QuestObjectiveType.DeliverItem,
                    deliveryItem = testItem, requiredAmount = 5
                },
                new QuestObjectiveData
                {
                    objectiveId = "second_delivery", objectiveType = QuestObjectiveType.DeliverItem,
                    targetId = testItem.itemId, deliveryNpcId = "other_receiver", requiredAmount = 2
                }
            };
            QuestRecord delivery = QuestRecord.Create(quest);
            Check("Delivery asset ID and default receiver valid",
                quest.IsValid(out _) && quest.objectives[1].TargetId == testItem.itemId &&
                quest.objectives[1].GetDeliveryNpcId(quest) == "receiver", ref passed);
            quest.turnInNpcId = "";
            Check("Delivery with no receiver rejected", !quest.IsValid(out _), ref passed);
            quest.turnInNpcId = "receiver";
            Check("Delivery is locked behind previous objective",
                !delivery.CanDeliverObjective(quest, 1, "receiver"), ref passed);
            Check("Previous objective completed",
                delivery.ApplyTargetedObjectiveEvent(quest, 0, QuestObjectiveType.TalkToNPC, "guide", 1), ref passed);
            Check("Delivery requires correct NPC and amount",
                delivery.CanDeliverObjective(quest, 1, "receiver") &&
                !delivery.CanDeliverObjective(quest, 1, "other_receiver") &&
                delivery.RemainingObjectiveAmount(quest, 1) == 5, ref passed);
            Check("Generic event cannot advance delivery",
                !delivery.ApplyEvent(quest, QuestObjectiveType.DeliverItem, testItem.itemId, 5), ref passed);
            Check("Wrong item cannot advance delivery",
                !delivery.ApplyTargetedObjectiveEvent(quest, 1, QuestObjectiveType.DeliverItem, "wrong", 5), ref passed);
            Check("Delivery advances one selected objective",
                delivery.ApplyTargetedObjectiveEvent(quest, 1, QuestObjectiveType.DeliverItem, testItem.itemId, 5) &&
                delivery.GetObjective("delivery").amount == 5 &&
                delivery.GetObjective("second_delivery").amount == 0 &&
                delivery.status == QuestStatus.Active, ref passed);
            Check("Completed delivery cannot be repeated",
                !delivery.CanDeliverObjective(quest, 1, "receiver"), ref passed);
            Check("Second receiver uses own NPC and legacy item ID",
                delivery.CanDeliverObjective(quest, 2, "other_receiver") &&
                !delivery.CanDeliverObjective(quest, 2, "receiver"), ref passed);
            Check("Last delivery unlocks turn-in",
                delivery.ApplyTargetedObjectiveEvent(quest, 2, QuestObjectiveType.DeliverItem, testItem.itemId, 2) &&
                delivery.status == QuestStatus.ReadyToTurnIn && delivery.MatchesDefinition(quest), ref passed);
            // One-shot world objectives, board repeatability and rescue state.
            quest.objectives = new[]
            {
                new QuestObjectiveData
                {
                    objectiveId = "enter", objectiveType = QuestObjectiveType.EnterLocation,
                    targetId = "ruins", requiredAmount = 1
                },
                new QuestObjectiveData
                {
                    objectiveId = "explore", objectiveType = QuestObjectiveType.ExploreRoom,
                    targetId = "shrine", requiredAmount = 1
                },
                new QuestObjectiveData
                {
                    objectiveId = "lever", objectiveType = QuestObjectiveType.Interact,
                    targetId = "lever_a", requiredAmount = 1
                },
                new QuestObjectiveData
                {
                    objectiveId = "rescue", objectiveType = QuestObjectiveType.RescueNPC,
                    targetId = "npc_smith", requiredAmount = 1
                }
            };
            quest.sequentialObjectives = true;
            Check("World objectives definition valid", quest.IsValid(out _), ref passed);
            quest.objectives[0].requiredAmount = 2;
            Check("Repeated count on one world target rejected", !quest.IsValid(out _), ref passed);
            quest.objectives[0].requiredAmount = 1;
            QuestObjectiveType oldType = quest.objectives[1].objectiveType;
            quest.objectives[1].objectiveType = QuestObjectiveType.EnterLocation;
            quest.objectives[1].targetId = "ruins";
            Check("Duplicate world target rejected", !quest.IsValid(out _), ref passed);
            quest.objectives[1].objectiveType = oldType;
            quest.objectives[1].targetId = "shrine";

            QuestRecord world = QuestRecord.Create(quest);
            Check("Explore locked until entering location",
                !world.ApplyEvent(quest, QuestObjectiveType.ExploreRoom, "shrine", 1), ref passed);
            Check("Wrong location does not advance",
                !world.ApplyEvent(quest, QuestObjectiveType.EnterLocation, "wrong", 1), ref passed);
            Check("Location entry advances once",
                world.ApplyEvent(quest, QuestObjectiveType.EnterLocation, "ruins", 1) &&
                !world.ApplyEvent(quest, QuestObjectiveType.EnterLocation, "ruins", 1), ref passed);
            Check("Room exploration advances once",
                world.ApplyEvent(quest, QuestObjectiveType.ExploreRoom, "shrine", 1) &&
                !world.ApplyEvent(quest, QuestObjectiveType.ExploreRoom, "shrine", 1), ref passed);
            Check("Generic events cannot interact or rescue",
                !world.ApplyEvent(quest, QuestObjectiveType.Interact, "lever_a", 1) &&
                !world.ApplyEvent(quest, QuestObjectiveType.RescueNPC, "npc_smith", 1), ref passed);
            Check("Rescue locked behind lever",
                !world.CanAdvanceObjective(quest, 3, QuestObjectiveType.RescueNPC, "npc_smith"), ref passed);
            Check("Wrong interaction target rejected",
                !world.ApplyTargetedObjectiveEvent(quest, 2, QuestObjectiveType.Interact, "wrong", 1), ref passed);
            Check("Interact only selected objective",
                world.ApplyTargetedObjectiveEvent(quest, 2, QuestObjectiveType.Interact, "lever_a", 1) &&
                world.GetObjective("rescue").amount == 0, ref passed);
            Check("Rescue advances once and exposes rescue receipt",
                world.ApplyTargetedObjectiveEvent(quest, 3, QuestObjectiveType.RescueNPC, "npc_smith", 1) &&
                world.HasCompletedTarget(quest, QuestObjectiveType.RescueNPC, "npc_smith") &&
                !world.CanAdvanceObjective(quest, 3, QuestObjectiveType.RescueNPC, "npc_smith") &&
                world.status == QuestStatus.ReadyToTurnIn, ref passed);
            Check("Rescue survives save copy",
                world.Copy().HasCompletedTarget(quest, QuestObjectiveType.RescueNPC, "npc_smith") &&
                !world.HasCompletedTarget(quest, QuestObjectiveType.RescueNPC, "other_npc"), ref passed);

            quest.questType = QuestType.Board;
            QuestParticipant completedPlayer = new QuestParticipant("board_test", 1, "",
                q => QuestStatus.Completed);
            quest.repeatableBoardQuest = true;
            Check("Repeatable Board quest can be accepted again",
                QuestRequirements.CanAccept(quest, completedPlayer, q => QuestStatus.Completed, out _),
                ref passed);
            quest.repeatableBoardQuest = false;
            Check("One-time Board quest cannot be repeated",
                !QuestRequirements.CanAccept(quest, completedPlayer, q => QuestStatus.Completed, out _),
                ref passed);
            // The expedition snapshot enforces the full party and exact stage.
            quest.questType = QuestType.MainStory;
            gateDatabase = ScriptableObject.CreateInstance<QuestDatabase>();
            gateDatabase.quests = new[] { quest };
            QuestProgressData emptyHub = new QuestProgressData();
            QuestRecord currentStage = QuestRecord.Create(quest);
            currentStage.ApplyEvent(quest, QuestObjectiveType.EnterLocation, "ruins", 1);
            QuestRecord behindStage = QuestRecord.Create(quest);
            QuestRecord aheadStage = world.Copy();
            aheadStage.status = QuestStatus.Completed;

            QuestContentCondition exploreCondition = new QuestContentCondition
            {
                quest = quest, gate = QuestContentGate.Active, objectiveId = "explore"
            };
            QuestContentRules exploreRule = new QuestContentRules
            {
                conditions = new[] { exploreCondition }
            };
            QuestViewer readyViewer = GateViewer("ready", "", currentStage, emptyHub);
            QuestViewer behindViewer = GateViewer("behind", "", behindStage, emptyHub);
            QuestViewer aheadViewer = GateViewer("ahead", "", aheadStage, emptyHub);
            QuestViewer missingViewer = GateViewer("missing", "", null, emptyHub);

            Check("Solo active exact objective permits content",
                GateSnapshot(gateDatabase, emptyHub, readyViewer).Allows(exploreRule, out _), ref passed);
            Check("Main Story party member behind exact objective blocks",
                !GateSnapshot(gateDatabase, emptyHub, readyViewer, behindViewer).Allows(exploreRule, out _), ref passed);
            Check("Main Story unaccepted party member blocks",
                !GateSnapshot(gateDatabase, emptyHub, readyViewer, missingViewer).Allows(exploreRule, out _), ref passed);
            Check("Main Story completed member does not block",
                GateSnapshot(gateDatabase, emptyHub, readyViewer, aheadViewer).Allows(exploreRule, out _), ref passed);
            Check("No content when nobody needs the step",
                !GateSnapshot(gateDatabase, emptyHub, aheadViewer).Allows(exploreRule, out _), ref passed);
            QuestExpeditionSnapshot frozen = GateSnapshot(gateDatabase, emptyHub, readyViewer);
            readyViewer.Personal.Upsert(aheadStage.Copy());
            Check("Expedition eligibility uses the captured snapshot",
                frozen.Allows(exploreRule, out _), ref passed);
            readyViewer = GateViewer("ready", "", currentStage, emptyHub);
            exploreCondition.gate = QuestContentGate.Unlocked;
            Check("An exact objective requires Active gate",
                !GateSnapshot(gateDatabase, emptyHub, readyViewer).Allows(exploreRule, out _), ref passed);
            exploreCondition.gate = QuestContentGate.Active;
            exploreCondition.objectiveId = "missing_objective";
            Check("Unknown objective fails closed",
                !GateSnapshot(gateDatabase, emptyHub, readyViewer).Allows(exploreRule, out _), ref passed);
            exploreCondition.objectiveId = "explore";

            quest.questType = QuestType.Board;
            Check("Unrelated Board participants do not block",
                GateSnapshot(gateDatabase, emptyHub, readyViewer, missingViewer).Allows(exploreRule, out _), ref passed);

            firstDestiny = ScriptableObject.CreateInstance<DestinyData>();
            firstDestiny.destinyId = "path_a";
            firstDestiny.destinyName = "Path A";
            secondDestiny = ScriptableObject.CreateInstance<DestinyData>();
            secondDestiny.destinyId = "path_b";
            secondDestiny.destinyName = "Path B";
            quest.questType = QuestType.Destiny;
            quest.requiredDestiny = firstDestiny;

            QuestViewer pathA = GateViewer("p_a", "path_a", currentStage, emptyHub);
            QuestViewer pathANotReady = GateViewer("p_a_behind", "path_a", behindStage, emptyHub);
            QuestViewer pathBNoQuest = GateViewer("p_b", "path_b", null, emptyHub);
            Check("Different Destiny does not block active path",
                GateSnapshot(gateDatabase, emptyHub, pathA, pathBNoQuest).Allows(exploreRule, out _), ref passed);
            Check("Same Destiny behind exact objective blocks",
                !GateSnapshot(gateDatabase, emptyHub, pathA, pathANotReady).Allows(exploreRule, out _), ref passed);
            Check("Party without the required Destiny cannot spawn content",
                !GateSnapshot(gateDatabase, emptyHub, pathBNoQuest).Allows(exploreRule, out _), ref passed);

            secondPathQuest = UnityEngine.Object.Instantiate(quest);
            secondPathQuest.questId = "test_path_b";
            secondPathQuest.questName = "Test Path B";
            secondPathQuest.requiredDestiny = secondDestiny;
            gateDatabase.quests = new[] { quest, secondPathQuest };
            QuestRecord secondPathRecord = QuestRecord.Create(secondPathQuest);
            secondPathRecord.ApplyEvent(secondPathQuest, QuestObjectiveType.EnterLocation, "ruins", 1);
            QuestViewer pathB = GateViewer("p_b", "path_b", secondPathRecord, emptyHub);
            QuestContentCondition secondCondition = new QuestContentCondition
            {
                quest = secondPathQuest, gate = QuestContentGate.Active, objectiveId = "explore"
            };
            QuestContentRules bothPaths = new QuestContentRules
            {
                conditions = new[] { exploreCondition, secondCondition }, match = QuestGateMatch.All
            };
            Check("Two distinct Destiny paths can coexist",
                GateSnapshot(gateDatabase, emptyHub, pathA, pathB).Allows(bothPaths, out _), ref passed);
            Check("All requires both configured path conditions",
                !GateSnapshot(gateDatabase, emptyHub, pathA).Allows(bothPaths, out _), ref passed);
            bothPaths.match = QuestGateMatch.Any;
            Check("Any accepts either configured path condition",
                GateSnapshot(gateDatabase, emptyHub, pathA).Allows(bothPaths, out _), ref passed);
            secondCondition.objectiveId = "invalid_objective";
            Check("Invalid Any condition is not silently ignored",
                !GateSnapshot(gateDatabase, emptyHub, pathA).Allows(bothPaths, out _), ref passed);

            quest.requiredDestiny = null;
            quest.questType = QuestType.Hub;
            QuestProgressData activeHub = new QuestProgressData();
            activeHub.Upsert(currentStage.Copy());
            Check("Shared HUB objective uses host progress",
                GateSnapshot(gateDatabase, activeHub, missingViewer).Allows(exploreRule, out _), ref passed);
            Check("Missing shared HUB progress blocks content",
                !GateSnapshot(gateDatabase, emptyHub, readyViewer).Allows(exploreRule, out _), ref passed);
            Check("Empty portal rules preserve ordinary map entry",
                GateSnapshot(gateDatabase, emptyHub, missingViewer).Allows(new QuestContentRules(), out _), ref passed);

            // Individual city NPC visibility uses each viewer, never the party gate.
            quest.questType = QuestType.MainStory;
            QuestNpcVisibilityCondition npcCondition = new QuestNpcVisibilityCondition
            {
                quest = quest, gate = QuestNpcVisibilityGate.StatusAtLeast, status = QuestStatus.Completed
            };
            QuestNpcVisibilityRules npcRules = new QuestNpcVisibilityRules
            {
                conditions = new[] { npcCondition }
            };
            Check("Completed player sees NPC", npcRules.Allows(aheadViewer, gateDatabase), ref passed);
            Check("Behind player cannot see the same NPC", !npcRules.Allows(behindViewer, gateDatabase), ref passed);
            npcCondition.gate = QuestNpcVisibilityGate.ExactStatus;
            npcCondition.status = QuestStatus.Active;
            Check("Exact Active excludes completed player", npcRules.Allows(readyViewer, gateDatabase) &&
                !npcRules.Allows(aheadViewer, gateDatabase), ref passed);
            npcCondition.gate = QuestNpcVisibilityGate.ObjectiveActive;
            npcCondition.objectiveId = "explore";
            Check("NPC visible at exact unlocked objective", npcRules.Allows(readyViewer, gateDatabase), ref passed);
            Check("NPC hidden before required objective", !npcRules.Allows(behindViewer, gateDatabase), ref passed);
            npcCondition.gate = QuestNpcVisibilityGate.ObjectiveCompleted;
            Check("Objective-completed NPC remains visible after quest completion",
                npcRules.Allows(aheadViewer, gateDatabase) && !npcRules.Allows(readyViewer, gateDatabase), ref passed);
            npcCondition.gate = QuestNpcVisibilityGate.RescuedNpc;
            npcCondition.rescuedNpcId = "npc_smith";
            Check("Personal rescue unlocks city NPC for rescuer only",
                npcRules.Allows(aheadViewer, gateDatabase) && !npcRules.Allows(missingViewer, gateDatabase), ref passed);
            npcCondition.rescuedNpcId = "wrong_target";
            Check("Invalid rescue condition fails closed", !npcRules.Allows(aheadViewer, gateDatabase), ref passed);
            npcCondition.rescuedNpcId = "npc_smith";
            QuestNpcVisibilityCondition npcDestiny = new QuestNpcVisibilityCondition
            {
                gate = QuestNpcVisibilityGate.Destiny, destiny = firstDestiny
            };
            npcRules.conditions = new[] { npcCondition, npcDestiny };
            QuestViewer rescuerPathA = GateViewer("rescuer_a", "path_a", aheadStage, emptyHub);
            Check("All requires both rescue and matching Destiny",
                npcRules.Allows(rescuerPathA, gateDatabase) && !npcRules.Allows(aheadViewer, gateDatabase), ref passed);
            npcRules.match = QuestGateMatch.Any;
            Check("Any accepts either rescue or matching Destiny",
                npcRules.Allows(aheadViewer, gateDatabase) && npcRules.Allows(pathA, gateDatabase) &&
                !npcRules.Allows(missingViewer, gateDatabase), ref passed);
            npcDestiny.destiny = null;
            Check("Invalid Any visibility condition fails closed", !npcRules.Allows(aheadViewer, gateDatabase), ref passed);
            npcRules.conditions = new[] { npcCondition };
            quest.questType = QuestType.Hub;
            QuestProgressData rescuedHub = new QuestProgressData();
            rescuedHub.Upsert(aheadStage.Copy());
            QuestViewer hubGuest = GateViewer("guest", "", null, rescuedHub);
            Check("Shared HUB rescue visible to a guest without personal progress",
                npcRules.Allows(hubGuest, gateDatabase) && !npcRules.Allows(aheadViewer, gateDatabase), ref passed);
            Check("Empty visibility rules preserve ordinary NPCs",
                new QuestNpcVisibilityRules().Allows(missingViewer, gateDatabase), ref passed);

            Debug.Log("[QuestRuntimeSelfTest] PASS: " + passed + " checks.");
        }
        catch (Exception exception)
        {
            Debug.LogError("[QuestRuntimeSelfTest] FAIL: " + exception.Message);
        }
        finally
        {
            ReleaseTestAsset(secondPathQuest);
            ReleaseTestAsset(secondDestiny);
            ReleaseTestAsset(firstDestiny);
            ReleaseTestAsset(gateDatabase);

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(quest);
                if (testItem != null) UnityEngine.Object.Destroy(testItem);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(quest);
                if (testItem != null) UnityEngine.Object.DestroyImmediate(testItem);
            }
        }
    }

    private static void ReleaseTestAsset(UnityEngine.Object asset)
    {
        if (asset == null) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(asset);
        else UnityEngine.Object.DestroyImmediate(asset);
    }

    private static QuestViewer GateViewer(string id, string destiny, QuestRecord record,
        QuestProgressData hub)
    {
        QuestProgressData personal = new QuestProgressData();
        if (record != null) personal.Upsert(record.Copy());
        return new QuestViewer(id, 1, destiny, personal, hub);
    }

    private static QuestExpeditionSnapshot GateSnapshot(QuestDatabase db, QuestProgressData hub,
        params QuestViewer[] viewers)
    {
        return new QuestExpeditionSnapshot(db, new List<QuestViewer>(viewers), hub);
    }

    private static void Check(string name, bool result, ref int passed)
    {
        if (!result)
            throw new InvalidOperationException(name);
        passed++;
    }
}
