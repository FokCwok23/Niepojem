public enum QuestType
{
    MainStory = 0,
    Destiny = 1,
    Hub = 2,
    Board = 3
}

public enum QuestObjectiveType
{
    TalkToNPC = 0,
    KillEnemy = 1,
    KillElite = 2,
    KillBoss = 3,
    RescueNPC = 4,
    CollectItem = 5,
    DeliverItem = 6,
    EnterLocation = 7,
    Interact = 8,
    Extract = 9,
    ExploreRoom = 10
}

public enum QuestStatus
{
    NotStarted = 0,
    Active = 1,
    ReadyToTurnIn = 2,
    Completed = 3
}

// Unlocked: for discoveries and quest givers.
// Active: for encounters and quest maps that require an accepted quest.
public enum QuestContentGate
{
    Unlocked = 0,
    Active = 1
}
