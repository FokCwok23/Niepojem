#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class DungeonSceneRenameTool
{
    // Split the old name so the migration never rewrites its own source.
    private const string OldName = "Mapa" + "TEST";
    private const string NewName = "DungeonMap";
    private static readonly Regex Token = new Regex(
        @"(?<![A-Za-z0-9_])" + Regex.Escape(OldName) + @"(?![A-Za-z0-9_])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> YamlExtensions = new HashSet<string>(
        StringComparer.OrdinalIgnoreCase)
    {
        ".unity", ".prefab", ".asset", ".controller", ".overrideController",
        ".anim", ".playable", ".mat", ".preset"
    };
    private static readonly HashSet<string> TextExtensions = new HashSet<string>(
        StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".json", ".uxml", ".uss"
    };

    private sealed class Plan
    {
        public string OldPath;
        public string NewPath;
        public string SceneGuid;
        public readonly Dictionary<string, int> Changes = new Dictionary<string, int>();
        public readonly List<string> Skipped = new List<string>();
    }

    private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
    private static string FullPath(string relative) => Path.Combine(ProjectRoot, relative);

    [MenuItem("Tools/Project/Rename Dungeon Scene/1 - Preview")]
    private static void Preview()
    {
        try
        {
            Plan plan = MakePlan();
            PrintPlan(plan);
            EditorUtility.DisplayDialog("Dungeon scene rename",
                "Preview only. " + plan.Changes.Count + " text files reference the old name.\n" +
                "Review the Console before applying. No files were changed.", "OK");
        }
        catch (Exception ex) { Debug.LogError("[Dungeon rename] " + ex.Message); }
    }

    [MenuItem("Tools/Project/Rename Dungeon Scene/2 - Apply")]
    private static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
            EditorApplication.isUpdating)
        {
            Debug.LogError("[Dungeon rename] Stop Play Mode and wait for compilation/import to finish.");
            return;
        }

        if (EditorSettings.serializationMode != SerializationMode.ForceText)
        {
            Debug.LogError("[Dungeon rename] Set Project Settings > Editor > Asset Serialization > Mode to Force Text first.");
            return;
        }

        Plan plan;
        try
        {
            plan = MakePlan();
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).path == plan.OldPath)
                    throw new InvalidOperationException("Open Menu or MapaHUB and close the dungeon scene before applying.");

            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            AssetDatabase.SaveAssets();
            plan = MakePlan();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                string openPath = SceneManager.GetSceneAt(i).path;
                if (plan.Changes.ContainsKey(openPath))
                    throw new InvalidOperationException("An open scene needs updating: " + openPath +
                        ". Open a new empty scene (no need to save it) before applying.");
            }
            PrintPlan(plan);
        }
        catch (Exception ex)
        {
            Debug.LogError("[Dungeon rename] " + ex.Message);
            return;
        }

        if (!EditorUtility.DisplayDialog("Rename dungeon scene?",
            "Rename " + plan.OldPath + " to " + plan.NewPath + "?\n\n" +
            "Update " + plan.Changes.Count + " text files that reference the old name.\n" +
            "Backups will be stored outside Assets. Commit your project first.\n" +
            "Binary/non-text assets are not modified; review the skipped list in Console.",
            "Rename and update", "Cancel"))
            return;

        string backupRoot = Path.Combine(ProjectRoot, "MigrationBackups",
            "DungeonRename_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
        var backupFiles = new HashSet<string>(plan.Changes.Keys, StringComparer.Ordinal);
        backupFiles.Add(plan.OldPath);
        backupFiles.Add(plan.OldPath + ".meta");
        const string BuildSettingsPath = "ProjectSettings/EditorBuildSettings.asset";
        backupFiles.Add(BuildSettingsPath);

        // Build Profiles can be affected by the scene move, even if they only store a GUID.
        foreach (string guid in AssetDatabase.FindAssets("t:BuildProfile", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (File.Exists(FullPath(path))) backupFiles.Add(path);
        }

        try
        {
            Directory.CreateDirectory(backupRoot);
            foreach (string path in backupFiles)
            {
                if (!File.Exists(FullPath(path))) continue;
                string copy = Path.Combine(backupRoot, path);
                Directory.CreateDirectory(Path.GetDirectoryName(copy));
                File.Copy(FullPath(path), copy, false);
            }
            File.WriteAllText(Path.Combine(backupRoot, "RESTORE.txt"),
                "Restore with Unity closed or revert your Git commit.\n" +
                "Original scene: " + plan.OldPath + "\nRenamed scene: " + plan.NewPath + "\n" +
                "If the scene was moved, move it and its .meta back before copying backed up files.\n" +
                "Copy the backed up Assets and ProjectSettings trees into the project root.\n");
        }
        catch (Exception ex)
        {
            Debug.LogError("[Dungeon rename] Backup failed. Nothing migrated. " + ex.Message);
            return;
        }

        bool editing = false;
        bool autoRefreshDisabled = false;
        bool moved = false;
        try
        {
            AssetDatabase.DisallowAutoRefresh();
            autoRefreshDisabled = true;
            AssetDatabase.StartAssetEditing();
            editing = true;

            string error = AssetDatabase.MoveAsset(plan.OldPath, plan.NewPath);
            if (!string.IsNullOrEmpty(error)) throw new IOException(error);
            moved = true;

            // Update current scene paths, preserving the original enabled states/order.
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            bool buildChanged = false;
            for (int i = 0; i < scenes.Length; i++)
            {
                if (string.Equals(scenes[i].path, plan.OldPath, StringComparison.OrdinalIgnoreCase))
                {
                    scenes[i] = new EditorBuildSettingsScene(plan.NewPath, scenes[i].enabled);
                    buildChanged = true;
                }
            }
            if (buildChanged) EditorBuildSettings.scenes = scenes;

            foreach (string originalPath in plan.Changes.Keys)
            {
                string path = originalPath == plan.OldPath ? plan.NewPath : originalPath;
                if (!TryRead(path, out string text, out bool bom))
                    throw new IOException("Cannot read " + path + " during migration.");
                string updated = Token.Replace(text, NewName);
                if (text == updated) continue;
                File.WriteAllText(FullPath(path), updated, new UTF8Encoding(bom, true));
                Debug.Log("[Dungeon rename] Updated " + path);
            }
        }
        catch (Exception ex)
        {
            Debug.LogError("[Dungeon rename] Migration interrupted. Do NOT enter Play Mode. " +
                "Restore your Git commit or backup with Unity closed. Scene moved: " + moved +
                ". Backup: " + backupRoot + "\n" + ex);
            return;
        }
        finally
        {
            if (editing) AssetDatabase.StopAssetEditing();
            if (autoRefreshDisabled) AssetDatabase.AllowAutoRefresh();
            AssetDatabase.Refresh();
        }

        string guidAfter = AssetDatabase.AssetPathToGUID(plan.NewPath);
        if (!string.Equals(guidAfter, plan.SceneGuid, StringComparison.Ordinal))
            Debug.LogError("[Dungeon rename] Scene GUID differs. Restore backup before testing.");

        Debug.Log("[Dungeon rename] Finished. Backup: " + backupRoot +
            "\nVerify the active Build Profile includes the renamed scene, portal Dungeon Scene is correct, " +
            "and all scripts compile before Play Mode. Rebuild host and client.");
    }

    private static Plan MakePlan()
    {
        string[] scenePaths = AssetDatabase.FindAssets("t:Scene", new[] { "Assets" })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => string.Equals(Path.GetExtension(p), ".unity", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        string[] matches = scenePaths.Where(p =>
            string.Equals(Path.GetFileNameWithoutExtension(p), OldName, StringComparison.OrdinalIgnoreCase)).ToArray();

        if (matches.Length != 1)
            throw new InvalidOperationException("Expected exactly one scene named " + OldName +
                ". Found " + matches.Length + ". Do not rename manually first.");
        if (scenePaths.Any(p => string.Equals(Path.GetFileNameWithoutExtension(p),
                NewName, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("A scene named " + NewName + " already exists.");

        string oldPath = matches[0];
        string newPath = Path.GetDirectoryName(oldPath).Replace('\\', '/') + "/" + NewName + ".unity";
        if (File.Exists(FullPath(newPath)) || File.Exists(FullPath(newPath + ".meta")))
            throw new IOException("Destination or its meta already exists.");

        var plan = new Plan { OldPath = oldPath, NewPath = newPath,
            SceneGuid = AssetDatabase.AssetPathToGUID(oldPath) };

        foreach (string path in AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/")))
        {
            string ext = Path.GetExtension(path);
            if (!YamlExtensions.Contains(ext) && !TextExtensions.Contains(ext)) continue;
            if (!File.Exists(FullPath(path))) continue;
            if (!TryRead(path, out string text, out _))
            {
                if (string.Equals(ext, ".cs", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Cannot safely scan C# file: " + path + ". Save it as UTF-8 first.");
                plan.Skipped.Add(path);
                continue;
            }
            int count = Token.Matches(text).Count;
            if (count > 0) plan.Changes[path] = count;
        }
        if (plan.Skipped.Contains(oldPath))
            throw new IOException("Dungeon scene is not text serialized. Save it as Force Text before applying.");
        return plan;
    }

    private static bool TryRead(string path, out string text, out bool bom)
    {
        text = null;
        bom = false;
        byte[] bytes = File.ReadAllBytes(FullPath(path));
        bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        int offset = bom ? 3 : 0;
        // Only modify Unity YAML assets, never binary serialized data.
        if (YamlExtensions.Contains(Path.GetExtension(path)))
        {
            if (bytes.Length - offset < 5 ||
                Encoding.ASCII.GetString(bytes, offset, 5) != "%YAML") return false;
        }

        if (Array.IndexOf(bytes, (byte)0, offset) >= 0) return false;
        try
        {
            text = new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
            return true;
        }
        catch (DecoderFallbackException) { return false; }
    }

    private static void PrintPlan(Plan plan)
    {
        var log = new StringBuilder("[Dungeon rename] Preview: ");
        log.AppendLine(plan.OldPath + " -> " + plan.NewPath);
        foreach (var item in plan.Changes.OrderBy(p => p.Key))
            log.AppendLine(item.Key + " (" + item.Value + " references)");
        if (plan.Skipped.Count > 0)
        {
            log.AppendLine("Skipped non-text or binary assets (not modified):");
            foreach (string path in plan.Skipped) log.AppendLine(path);
        }
        Debug.Log(log.ToString());
    }
}
#endif
