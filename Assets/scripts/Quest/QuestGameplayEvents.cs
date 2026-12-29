using UnityEngine;
using UnityEngine.SceneManagement;

public enum QuestEnemyRank
{
    Enemy = 0,
    Elite = 1,
    Boss = 2
}

// Event definitions shared by the authoritative runtime and the in-memory tests.
// IDs are stable asset IDs, not names of scene objects or prefab clones.
public static class QuestGameplayEvents
{
    public const string AnyExtraction = "any_extraction";

    public static bool TryGetKillType(QuestEnemyRank rank, out QuestObjectiveType type)
    {
        switch (rank)
        {
            case QuestEnemyRank.Enemy: type = QuestObjectiveType.KillEnemy; return true;
            case QuestEnemyRank.Elite: type = QuestObjectiveType.KillElite; return true;
            case QuestEnemyRank.Boss: type = QuestObjectiveType.KillBoss; return true;
            default: type = default; return false;
        }
    }

    // Only the last floor is the extraction location. Earlier floors and
    // transitions to an encounter or another dungeon never count as extraction.
    internal static bool TryGetExtractionSource(out ExpeditionSessionState session)
    {
        session = default;
        string scene = SceneManager.GetActiveScene().name;
        if (scene == ExpeditionScenes.Dungeon)
        {
            RoomManager room = RoomManager.Instance;
            if (room == null || !room.IsServer || !room.GenerationComplete)
                return false;
            session = room.CurrentExpedition;
        }
        else if (scene == ExpeditionScenes.Encounter)
        {
            EncounterMapGenerator encounter = EncounterMapGenerator.Instance;
            if (encounter == null || !encounter.IsServer || !encounter.ArrivalConfirmed)
                return false;
            session = encounter.CurrentExpedition;
        }
        return session.IsValid;
    }

    // One extraction can advance the first eligible sequential objective,
    // or all matching parallel objectives. A generic goal and a map-specific
    // goal cannot both advance in a single sequential event.
    internal static bool ApplyExtraction(QuestRecord record, QuestData quest, string profileId)
    {
        if (record == null || quest == null || !record.MatchesDefinition(quest) ||
            record.status != QuestStatus.Active)
            return false;

        bool changed = false;
        for (int i = 0; i < quest.objectives.Length; i++)
        {
            QuestObjectiveData objective = quest.objectives[i];
            if (objective.objectiveType != QuestObjectiveType.Extract ||
                (objective.TargetId != AnyExtraction && objective.TargetId != profileId))
                continue;

            if (!record.ApplyTargetedObjectiveEvent(quest, i, QuestObjectiveType.Extract,
                    objective.TargetId, 1))
                continue;
            changed = true;
            if (quest.sequentialObjectives)
                break;
        }
        return changed;
    }
}
