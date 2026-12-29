using UnityEngine.SceneManagement;

public static class ExpeditionScenes
{
    public const string Hub = "MapaHUB";
    public const string City = "City";

    public static bool IsSafe(string sceneName) => sceneName == Hub || sceneName == City;
    public static bool IsSafe() => IsSafe(SceneManager.GetActiveScene().name);
    public static bool IsGameplay(string sceneName) => IsSafe(sceneName) || IsDungeon(sceneName);
    public static bool IsGameplay() => IsGameplay(SceneManager.GetActiveScene().name);

    public static bool TryGetSafeDestination(string source, out string destination)
    {
        destination = source == Hub ? City : source == City ? Hub : null;
        return destination != null;
    }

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
