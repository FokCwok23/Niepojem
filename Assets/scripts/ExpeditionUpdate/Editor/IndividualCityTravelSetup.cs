#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

// Narrow source migration: preserve customized quest UI and the latest combat scripts.
// Preview is read-only. Apply verifies every input and backs up all changed sources.
public static class IndividualCityTravelSetup
{
    private sealed class Change
    {
        public string path, before, after;
        public bool crlf;
    }

    [MenuItem("Tools/City/4 Preview individual travel compatibility")]
    private static void Preview() => Migrate(false);

    [MenuItem("Tools/City/5 Apply individual travel compatibility")]
    private static void Apply() => Migrate(true);

    private static Change Read(string name)
    {
        var paths = Directory.GetFiles(Application.dataPath, name, SearchOption.AllDirectories)
            .Where(p => Path.GetFileName(p) == name).ToArray();
        if (paths.Length != 1)
            throw new InvalidOperationException(name + ": expected exactly one script, found " + paths.Length);
        string before = File.ReadAllText(paths[0]);
        return new Change { path = paths[0], before = before, after = before.Replace("\r\n", "\n"), crlf = before.Contains("\r\n") };
    }

    private static void Replace(Change c, string before, string after, int count = 1)
    {
        int matches = Regex.Matches(c.after, Regex.Escape(before)).Count;
        int already = Regex.Matches(c.after, Regex.Escape(after)).Count;
        if (already == count && (matches == 0 || (after.Contains(before) && matches == count))) return;
        if (matches != count || already != 0)
            throw new InvalidOperationException(Path.GetFileName(c.path) +
                ": unexpected version for " + before.Replace("\n"," ") + " (found " + matches + ", expected " + count + "). No scripts changed.");
        c.after = c.after.Replace(before, after);
    }

    private static void Migrate(bool apply)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("[IndividualCity] Exit Play Mode.");
            return;
        }
        try
        {
            var changes = new List<Change>();
            Change c = Read("PlayerCharacter.cs");
            Replace(c, "               SafeLocationTravel.IsLoading;", "               SafeLocationTravel.IsPlayerTraveling(OwnerClientId);");
            Replace(c, "        if (IsServer)\n            QuestRewardRevision.Value = 0;",
                "        if (IsServer)\n        {\n            QuestRewardRevision.Value = 0;\n            SafeAreaLocation.Value = 0;\n        }");
            changes.Add(c);

            c = Read("PlayerCharacter.QuestDialogue.cs");
            Replace(c, "npc.gameObject.scene != SceneManager.GetActiveScene()", "npc.gameObject.scene != SafeLocationTravel.SceneForPlayer(this)");
            changes.Add(c);

            c = Read("QuestUI.cs");
            Replace(c, "npc.gameObject.scene == SceneManager.GetActiveScene()", "npc.gameObject.scene == SafeLocationTravel.GetLocalGameplayScene()");
            changes.Add(c);

            c = Read("QuestUI.Markers.cs");
            Replace(c, "npc.gameObject.scene != SceneManager.GetActiveScene()", "npc.gameObject.scene != SafeLocationTravel.GetLocalGameplayScene()");
            Replace(c, "npc.gameObject.scene == SceneManager.GetActiveScene()", "npc.gameObject.scene == SafeLocationTravel.GetLocalGameplayScene()");
            changes.Add(c);

            c = Read("QuestManager.cs");
            Replace(c, "source.gameObject.scene != SceneManager.GetActiveScene()", "source.gameObject.scene != SafeLocationTravel.SceneForPlayer(player)");
            Replace(c, "zone.gameObject.scene != SceneManager.GetActiveScene()", "!SafeLocationTravel.IsWorldSceneLoaded(zone.gameObject.scene)");
            Replace(c, "                !zone.Contains(player.transform.position))",
                "                zone.gameObject.scene != SafeLocationTravel.SceneForPlayer(player) ||\n                !zone.Contains(player.transform.position))");
            changes.Add(c);

            // Per-player lock already protects the traveling player's own combat.
            // Other owners may still fight their dummy or change skills at their location.
            c = Read("PlayerCombat2D.cs");
            Replace(c, "SafeLocationTravel.IsLoading || (SessionManager.Instance != null && SessionManager.Instance.IsLeaving)",
                "SafeLocationTravel.IsPlayerTraveling(OwnerClientId) || (SessionManager.Instance != null && SessionManager.Instance.IsLeaving)");
            changes.Add(c);

            c = Read("DungeonPortal.cs");
            Replace(c, "        if (EntryInProgress ||\n            HubReturnPortal.ReturnInProgress ||\n            phase != EntryPhase.Idle ||",
                "        if (EntryInProgress ||\n            HubReturnPortal.ReturnInProgress ||\n            SafeLocationTravel.IsLoading ||\n            phase != EntryPhase.Idle ||");
            changes.Add(c);

            // Quest UI closes an old conversation when the player leaves its NPC range.
            // Reset its local scene-dependent marker state at that location change.
            c = changes.First(x => Path.GetFileName(x.path) == "QuestUI.cs");
            const string update = "    private void Update()\n    {\n        PlayerCharacter local = FindLocalPlayer();";
            const string newUpdate = "    private int individualCityViewScene = -1;\n\n    private void Update()\n    {\n        int locationHandle = SafeLocationTravel.GetLocalGameplayScene().handle;\n        if (individualCityViewScene != locationHandle)\n        {\n            individualCityViewScene = locationHandle;\n            ClearQuestIndicators();\n            Close();\n            nextRefresh = 0f;\n        }\n        PlayerCharacter local = FindLocalPlayer();";
            Replace(c, update, newUpdate);

            // The original infinite parallax recycles only one tile per frame.
            // Recenter after a multi-thousand-unit scene offset instead of waiting hundreds of frames.
            var parallaxPaths = Directory.GetFiles(Application.dataPath, "ParallaxLayer.cs", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(Application.dataPath, "InfiniteParallaxLayer.cs", SearchOption.AllDirectories)).ToArray();
            if (parallaxPaths.Length == 1)
            {
                c = Read(Path.GetFileName(parallaxPaths[0]));
                const string jumpAnchor = "        Vector3 delta = cameraTransform.position - lastCameraPos;";
                const string jumpPatch = "        Vector3 delta = cameraTransform.position - lastCameraPos;\n        if (delta.sqrMagnitude > 40000f)\n        {\n            transform.position = new Vector3(cameraTransform.position.x, transform.position.y, transform.position.z);\n            RecalculateTileLayout();\n            lastCameraPos = cameraTransform.position;\n            return;\n        }";
                if (c.after.Contains(jumpAnchor) && c.after.Contains("RecalculateTileLayout()"))
                {
                    Replace(c, jumpAnchor, jumpPatch);
                    changes.Add(c);
                }
                else Debug.LogWarning("[IndividualCity] Custom parallax not patched. Use separate local backgrounds and verify large camera warps.");
            }

            foreach (var item in changes)
                if (item.crlf) item.after = item.after.Replace("\n", "\r\n");
            var modified = changes.Where(x => x.before != x.after).ToList();
            foreach (var item in changes)
                Debug.Log("[IndividualCity] " + (item.before == item.after ? "ALREADY OK " : "UPDATE ") + Path.GetFileName(item.path));
            if (!apply)
            {
                Debug.Log("[IndividualCity] Preview OK: " + modified.Count + " scripts. No files written.");
                return;
            }
            if (modified.Count == 0 || !EditorUtility.DisplayDialog("Individual City travel",
                "Update " + modified.Count + " existing scripts? Backups outside Assets; keep all .meta files.",
                "Apply", "Cancel")) return;

            string backup = Path.Combine(Path.GetDirectoryName(Application.dataPath),
                "IndividualCityTravelBackup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            foreach (var item in modified)
            {
                if (File.ReadAllText(item.path) != item.before) throw new IOException("Source changed during preview: " + item.path);
                string relative = item.path.Substring(Application.dataPath.Length).TrimStart('/', '\\');
                string target = Path.Combine(backup, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(item.path, target, false);
            }
            var written = new List<Change>();
            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (var item in modified)
                {
                    written.Add(item);
                    File.WriteAllText(item.path, item.after, new UTF8Encoding(false));
                }
            }
            catch
            {
                foreach (var item in written) File.WriteAllText(item.path, item.before, new UTF8Encoding(false));
                throw;
            }
            finally { AssetDatabase.StopAssetEditing(); AssetDatabase.Refresh(); }
            Debug.Log("[IndividualCity] Applied. Source backup: " + backup);
        }
        catch (Exception exception)
        {
            Debug.LogError("[IndividualCity] Stopped: " + exception.Message);
        }
    }

    [MenuItem("Tools/City/6 Prepare open City for additive travel")]
    private static void PrepareCity()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Scene scene = SceneManager.GetActiveScene();
        if (scene.name != ExpeditionScenes.City)
        {
            Debug.LogError("[IndividualCity] Open City.unity in Edit Mode first.");
            return;
        }
        var portals = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<CityPortal>(true)).ToArray();
        if (portals.Length != 1)
        {
            Debug.LogError("[IndividualCity] City requires exactly one CityPortal.");
            return;
        }
        var portal = portals[0];
        var so = new SerializedObject(portal);
        var prepared = so.FindProperty("cityLayoutPrepared");
        if (prepared == null) return;
        if (!EditorUtility.DisplayDialog("Prepare City",
            prepared.boolValue
                ? "City already offset. Check/disable duplicate City cameras, spawner and screen UI; keep the existing offset."
                : "Shift all City world roots so its portal is at X=10000. Disable duplicate City cameras, Cinemachine rigs, AudioListeners, screen-space Canvases, EventSystems and PlayerSpawner. HUB camera/UI will be shared. Undo and commit backup are available.",
            "Prepare", "Cancel")) return;

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Prepare individual City scene");
        try
        {
            if (!prepared.boolValue)
            {
                float dx = 10000f - portal.transform.position.x;
                foreach (var root in scene.GetRootGameObjects())
                {
                    Undo.RecordObject(root.transform, "Offset City root");
                    root.transform.position += new Vector3(dx, 0, 0);
                }
                Undo.RecordObject(portal, "Mark City prepared");
                prepared.boolValue = true;
                so.ApplyModifiedProperties();
            }
            foreach (var root in scene.GetRootGameObjects())
            {
                Disable(root.GetComponentsInChildren<Camera>(true));
                Disable(root.GetComponentsInChildren<CinemachineCamera>(true));
                Disable(root.GetComponentsInChildren<CinemachineBrain>(true));
                Disable(root.GetComponentsInChildren<AudioListener>(true));
                Disable(root.GetComponentsInChildren<EventSystem>(true));
                Disable(root.GetComponentsInChildren<PlayerSpawner>(true));
                foreach (var canvas in root.GetComponentsInChildren<Canvas>(true))
                    if (canvas.renderMode != RenderMode.WorldSpace)
                    {
                        Undo.RecordObject(canvas, "Disable duplicate screen canvas");
                        canvas.enabled = false;
                    }
            }
            ConfigureParallaxRoots(portal, scene, true);
            EnsureArrival(portal);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = portal.gameObject;
            Debug.Log("[IndividualCity] City prepared. Position Arrival Point safely above ground; assign local background/music roots; save City.");
        }
        finally { Undo.CollapseUndoOperations(group); }
    }

    [MenuItem("Tools/City/7 Prepare open HUB for additive travel")]
    private static void PrepareHub()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Scene scene = SceneManager.GetActiveScene();
        if (scene.name != ExpeditionScenes.Hub)
        {
            Debug.LogError("[IndividualCity] Open MapaHUB.unity in Edit Mode first.");
            return;
        }
        var portals = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<CityPortal>(true)).ToArray();
        if (portals.Length != 1)
        {
            Debug.LogError("[IndividualCity] HUB requires exactly one CityPortal.");
            return;
        }
        if (!EditorUtility.DisplayDialog("Enable City streaming",
            "Have you completed Tools/City/6 and saved the City scene? Only enable this after City is offset and its duplicate camera/spawner are disabled.",
            "Yes, enable", "Cancel")) return;
        var portal = portals[0];
        ConfigureParallaxRoots(portal, scene, false);
        EnsureArrival(portal);
        var so = new SerializedObject(portal);
        Undo.RecordObject(portal, "Enable City streaming");
        so.FindProperty("enableCityStreaming").boolValue = true;
        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = portal.gameObject;
        Debug.Log("[IndividualCity] HUB prepared. Adjust Arrival Point, save scene, start from Menu.");
    }

    private static void Disable<T>(T[] components) where T : Behaviour
    {
        foreach (var component in components)
        {
            if (component == null || !component.enabled) continue;
            Undo.RecordObject(component, "Disable duplicate City component");
            component.enabled = false;
        }
    }

    private static void ConfigureParallaxRoots(CityPortal portal, Scene scene, bool clearCityCamera)
    {
        var so = new SerializedObject(portal);
        var property = so.FindProperty("localPresentationRoots");
        if (property == null) return;
        var roots = new List<GameObject>();
        for (int i = 0; i < property.arraySize; i++)
            if (property.GetArrayElementAtIndex(i).objectReferenceValue is GameObject go && !roots.Contains(go))
                roots.Add(go);

        foreach (var root in scene.GetRootGameObjects())
        foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null || behaviour.GetType().Name != "InfiniteParallaxLayer") continue;
            var go = behaviour.gameObject;
            if (go.GetComponentInChildren<Unity.Netcode.NetworkObject>(true) != null ||
                go.GetComponentInChildren<Collider2D>(true) != null ||
                go.GetComponentInChildren<Camera>(true) != null || portal.transform.IsChildOf(go.transform)) continue;
            if (!roots.Contains(go)) roots.Add(go);
            if (clearCityCamera)
            {
                var layer = new SerializedObject(behaviour);
                Undo.RecordObject(behaviour, "Use shared HUB camera");
                var camera = layer.FindProperty("targetCamera");
                var target = layer.FindProperty("cameraTransform");
                if (camera != null) camera.objectReferenceValue = null;
                if (target != null) target.objectReferenceValue = null;
                layer.ApplyModifiedProperties();
            }
        }

        Undo.RecordObject(portal, "Assign local background roots");
        property.arraySize = roots.Count;
        for (int i = 0; i < roots.Count; i++)
            property.GetArrayElementAtIndex(i).objectReferenceValue = roots[i];
        so.ApplyModifiedProperties();
    }

    private static void EnsureArrival(CityPortal portal)
    {
        if (portal.ArrivalPoint != null) return;
        var marker = new GameObject("ArrivalPoint");
        Undo.RegisterCreatedObjectUndo(marker, "Create individual arrival marker");
        Undo.SetTransformParent(marker.transform, portal.transform, "Parent arrival marker");
        marker.transform.position = portal.transform.position + new Vector3(3f, .5f, 0f);
        Undo.RecordObject(portal, "Assign arrival marker");
        var so = new SerializedObject(portal);
        so.FindProperty("arrivalPoint").objectReferenceValue = marker.transform;
        so.ApplyModifiedProperties();
    }
}
#endif
