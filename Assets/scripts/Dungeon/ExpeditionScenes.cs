using UnityEngine.SceneManagement;

public static class ExpeditionScenes
{
    public const string Hub = "MapaHUB";
    public const string Dungeon = "DungeonMap";
    public const string Encounter = "EncounterMap";

    public static bool IsDungeon(string sceneName) =>
        sceneName == Dungeon || sceneName == Encounter;

    public static bool IsDungeon() => IsDungeon(SceneManager.GetActiveScene().name);

    public static bool IsGenerationReady(string sceneName)
    {
        if (sceneName == Encounter)
            return EncounterMapGenerator.Instance != null &&
                EncounterMapGenerator.Instance.GenerationComplete;
        return RoomManager.Instance != null && RoomManager.Instance.GenerationComplete;
    }

    public static bool IsInBuild(string sceneName)
    {
        int count = 0;
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            if (System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i)) == sceneName)
                count++;
        return count == 1;
    }
}
