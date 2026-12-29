#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public static class ExpeditionGameplaySetup
{
    [MenuItem("Tools/Expedition/1 Create Gameplay Catalog")]
    private static void CreateCatalog()
    {
        const string path = "Assets/Resources/ExpeditionGameplayCatalog.asset";
        var existing = AssetDatabase.LoadAssetAtPath<ExpeditionGameplayCatalog>(path);
        if (existing != null) { Selection.activeObject = existing; return; }
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");
        var asset = ScriptableObject.CreateInstance<ExpeditionGameplayCatalog>();
        AssetDatabase.CreateAsset(asset, path);
        AssetDatabase.SaveAssets();
        Selection.activeObject = asset;
        EditorGUIUtility.PingObject(asset);
    }

    [MenuItem("Tools/Expedition/2 Setup Open DungeonMap")]
    private static void SetupDungeon()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.name != ExpeditionScenes.Dungeon || Application.isPlaying)
        { Debug.LogError("[Expedition] Open DungeonMap in Edit Mode first."); return; }
        var rooms = Object.FindFirstObjectByType<RoomManager>();
        if (rooms == null || rooms.gameObject.scene != scene)
        { Debug.LogError("[Expedition] Missing RoomManager in DungeonMap."); return; }
        if (rooms.GetComponent<DungeonObjectiveDirector>() == null)
            Undo.AddComponent<DungeonObjectiveDirector>(rooms.gameObject);
        if (Object.FindFirstObjectByType<ExpeditionEnvironmentVisuals>() == null)
        {
            var environment = new GameObject("Expedition Environment Visuals");
            Undo.RegisterCreatedObjectUndo(environment, "Create expedition visuals");
            Undo.AddComponent<ExpeditionEnvironmentVisuals>(environment);
        }
        if (Object.FindFirstObjectByType<DungeonObjectiveHUD>() == null)
        {
            var hud = new GameObject("Dungeon Objective Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            Undo.RegisterCreatedObjectUndo(hud, "Create dungeon objective HUD");
            var canvas = hud.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            var scaler = hud.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080);
            var view = Undo.AddComponent<DungeonObjectiveHUD>(hud);
            var label = new GameObject("Objective Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            label.transform.SetParent(hud.transform, false);
            var rect = label.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0,1);
            rect.pivot = new Vector2(0,1); rect.anchoredPosition = new Vector2(24,-80);
            rect.sizeDelta = new Vector2(720,100);
            var tmp = label.GetComponent<TextMeshProUGUI>();
            tmp.fontSize = 26; tmp.color = Color.white; tmp.raycastTarget = false;
            tmp.text = "";
            var serialized = new SerializedObject(view);
            serialized.FindProperty("objectiveText").objectReferenceValue = tmp;
            serialized.ApplyModifiedProperties();
        }
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[Expedition] DungeonMap components added. Save the scene; configure markers, prefabs, and catalog.");
    }

    [MenuItem("Tools/Expedition/3 Run Gameplay Smoke Checks")]
    private static void SmokeChecks()
    {
        int count = 0;
        void Check(bool result, string title)
        {
            if (!result) throw new System.Exception("[Expedition Test] " + title);
            count++;
        }
        var state = new ExpeditionSessionState
        {
            runId = System.Guid.NewGuid().ToString("N"),
            floorId = System.Guid.NewGuid().ToString("N"),
            profileId = "map_forest",
            tier = DungeonTier.T1, startingTier = DungeonTier.T1,
            mode = ExpeditionMode.Normal, depth = 1,
            timeOfDay = ExpeditionTimeOfDay.Day, weatherIndex = -1
        };
        Check(state.IsValid, "Basic normal state");
        Check(state.timeOfDay == ExpeditionTimeOfDay.Day && state.weatherIndex == -1, "Default day, clear");
        Check(state.DepthStreak == 0 && state.ScalingDepth == 0, "Normal depth identity");
        state.timeOfDay = ExpeditionTimeOfDay.Night;
        Check(state.IsValid, "Night serializable");
        var json = JsonUtility.ToJson(state);
        var roundTrip = JsonUtility.FromJson<ExpeditionSessionState>(json);
        Check(roundTrip.timeOfDay == ExpeditionTimeOfDay.Night && roundTrip.floorId == state.floorId, "Night state round-trip");
        Check(DepthScalingSnapshot.Identity.WithNight(null).HealthMultiplier > 1f, "Night HP multiplier");
        Check(Mathf.Approximately(DepthScalingSnapshot.Identity.WithNight(null).DropAmountMultiplier,1.2f), "Night loot quantity");
        Check(Mathf.Approximately(DepthScalingSnapshot.Identity.WithNight(null).DropChanceMultiplier,1f), "Night does not double scale chance");
        var depth = DepthScalingSnapshot.Calculate(4);
        Check(Mathf.Approximately(depth.WithNight(null).HealthMultiplier, depth.HealthMultiplier * 1.2f), "Night + Depth composition");
        Check(ExpeditionGameplayCatalog.Matches(ExpeditionTimeFilter.Night, ExpeditionTimeOfDay.Night) &&
            !ExpeditionGameplayCatalog.Matches(ExpeditionTimeFilter.Night,ExpeditionTimeOfDay.Day), "Weather time filter");
        Check(ExpeditionGameplayCatalog.SafeMultiplier(float.NaN) == 1, "Malformed multiplier");
        Debug.Log("[Expedition Test] " + count + " smoke assertions passed. Multiplayer play mode tests still required.");
    }
}
#endif
