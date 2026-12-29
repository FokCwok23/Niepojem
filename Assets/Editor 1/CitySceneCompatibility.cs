#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// Narrow migration for existing user scripts. Preserve inventory/crystal code,
// custom changes and .meta files. Unknown source layouts stop before any writes.
public static class CitySceneCompatibility
{
    private sealed class Change
    {
        public string path, before, after;
    }

    private const string Scene = @"(?:UnityEngine\.SceneManagement\.)?SceneManager\.GetActiveScene\(\)\.name";
    private const string NoTravel = @"!DungeonPortal\.EntryInProgress\s*&&\s*!HubReturnPortal\.ReturnInProgress";
    private const string ExtraGuard = @"\s*&&\s*!SafeLocationTravel\.IsLoading";

    [MenuItem("Tools/City/1 Preview compatibility")]
    private static void Preview() => Run(false);

    [MenuItem("Tools/City/2 Apply compatibility")]
    private static void Apply() => Run(true);

    private static void Run(bool apply)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("[City compatibility] Exit Play Mode.");
            return;
        }

        try
        {
            var changes = new List<Change>();
            Change session = Read("SessionManager.cs");
            ReplaceOne(session,
                @"if\s*\(\s*scene\s*!=\s*""MapaHUB""\s*&&\s*(?:scene\s*!=\s*""(?:MapaTEST|DungeonMap)""|!ExpeditionScenes\.IsDungeon\(scene\))\s*\)",
                @"if\s*\(\s*!ExpeditionScenes\.IsGameplay\(scene\)\s*\)",
                "if (!ExpeditionScenes.IsGameplay(scene))", "scene filter");
            ReplaceOne(session,
                @"if\s*\(\s*DungeonPortal\.EntryInProgress\s*\|\|\s*HubReturnPortal\.ReturnInProgress\s*\)",
                @"if\s*\(\s*DungeonPortal\.EntryInProgress\s*\|\|\s*HubReturnPortal\.ReturnInProgress\s*\|\|\s*SafeLocationTravel\.IsLoading\s*\)",
                "if (DungeonPortal.EntryInProgress || HubReturnPortal.ReturnInProgress || SafeLocationTravel.IsLoading)",
                "exit guard");
            changes.Add(session);

            Change disconnect = Read("SafeDisconnect.cs");
            string oldScene = @"\(\s*" + Scene + @"\s*==\s*""MapaHUB""\s*\|\|\s*(?:" + Scene +
                @"\s*==\s*""(?:MapaTEST|DungeonMap)""|ExpeditionScenes\.IsDungeon\(\))\s*\)";
            ReplaceOne(disconnect, oldScene, @"ExpeditionScenes\.IsGameplay\(\)",
                "ExpeditionScenes.IsGameplay()", "safe exit scene filter");
            AddTravelGuard(disconnect);
            changes.Add(disconnect);

            Change multiplayer = Read("MultiplayerManager.cs");
            AddTravelGuard(multiplayer);
            changes.Add(multiplayer);

            Change inventory = Read("PlayerInventory.cs");
            UpdateInventorySwitch(inventory);
            changes.Add(inventory);

            Change tester = Read("ConsumableTester.cs", false);
            if (tester != null)
            {
                ReplaceOne(tester, Scene + @"\s*==\s*""(?:MapaTEST|DungeonMap)""",
                    @"ExpeditionScenes\.IsDungeon\(\)", "ExpeditionScenes.IsDungeon()", "tester scene");
                changes.Add(tester);
            }

            // The replacement already contains the last quest extraction changes.
            // Detect an accidental old PlayerCharacter before modifying other files.
            Change player = Read("PlayerCharacter.cs");
            if (player.before.Contains("\"MapaTEST\"") ||
                !player.before.Contains("StageExtractionQuestProgress()") ||
                !player.before.Contains("ExpeditionScenes.IsSafe()") ||
                !player.before.Contains("SafeLocationTravel.IsLoading"))
                throw new InvalidOperationException("Install the PlayerCharacter.cs from this city package first.");

            var modified = new List<Change>();
            foreach (Change change in changes)
            {
                bool edit = change.before != change.after;
                if (edit) modified.Add(change);
                Debug.Log("[City compatibility] " + (edit ? "UPDATE " : "ALREADY OK ") +
                    Path.GetFileName(change.path));
            }

            if (modified.Count == 0)
            {
                Debug.Log("[City compatibility] All selected scripts are compatible.");
                return;
            }
            if (!apply)
            {
                Debug.Log("[City compatibility] Preview OK: " + modified.Count + " scripts. No files written.");
                return;
            }
            if (!EditorUtility.DisplayDialog("City compatibility",
                "Update " + modified.Count + " existing scripts? Backups will be stored outside Assets. No other code or .meta files will change.",
                "Apply", "Cancel"))
                return;

            string backup = Path.Combine(Path.GetDirectoryName(Application.dataPath),
                "CityCompatibilityBackup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));

            // Validate and back up every source before modifying any of them.
            foreach (Change change in modified)
            {
                if (File.ReadAllText(change.path) != change.before)
                    throw new IOException("Source changed during migration: " + change.path);
                string target = BackupPath(backup, change.path);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(change.path, target, false);
            }

            var written = new List<Change>();
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (Change change in modified)
                {
                    written.Add(change);
                    File.WriteAllText(change.path, change.after, new UTF8Encoding(false));
                }
            }
            catch
            {
                foreach (Change change in written)
                    File.Copy(BackupPath(backup, change.path), change.path, true);
                throw;
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.Refresh();
            }

            Debug.Log("[City compatibility] Applied. Backup: " + backup + ". Wait for compilation.");
        }
        catch (Exception exception)
        {
            Debug.LogError("[City compatibility] Stopped: " + exception.Message +
                ". Do not test city travel until compatibility is applied.");
        }
    }

    private static string BackupPath(string backup, string path) =>
        Path.Combine(backup, path.Substring(Application.dataPath.Length + 1));

    private static Change Read(string name, bool required = true)
    {
        string[] paths = Directory.GetFiles(Application.dataPath, name, SearchOption.AllDirectories);
        if (!required && paths.Length == 0) return null;
        if (paths.Length != 1)
            throw new InvalidOperationException(name + ": expected exactly one file, found " + paths.Length);
        string before = File.ReadAllText(paths[0]);
        return new Change { path = paths[0], before = before, after = before };
    }

    private static void ReplaceOne(Change change, string oldPattern, string newPattern,
        string replacement, string label)
    {
        var old = new Regex(oldPattern);
        var upgraded = new Regex(newPattern);
        int oldCount = old.Matches(change.after).Count;
        int newCount = upgraded.Matches(change.after).Count;
        if (oldCount + newCount != 1)
            throw new InvalidOperationException(Path.GetFileName(change.path) +
                ": expected one " + label + ", found " + oldCount + " old + " + newCount + " upgraded.");
        if (oldCount == 1) change.after = old.Replace(change.after, replacement, 1);
    }

    private static void AddTravelGuard(Change change)
    {
        ReplaceOne(change, NoTravel + @"\s*;", NoTravel + ExtraGuard + @"\s*;",
            "!DungeonPortal.EntryInProgress && !HubReturnPortal.ReturnInProgress && !SafeLocationTravel.IsLoading;",
            "safe travel guard");
    }

    private static void UpdateInventorySwitch(Change change)
    {
        string text = change.after;
        string newline = text.Contains("\r\n") ? "\r\n" : "\n";
        // City is a safe-area location for the existing item usability flags.
        var hubCase = new Regex(@"(?m)^(?<indent>[ \t]*)case ""MapaHUB"":");
        var cityCase = new Regex(@"case ""City"":");
        if (hubCase.Matches(text).Count != 1 || cityCase.Matches(text).Count > 1)
            throw new InvalidOperationException("PlayerInventory.cs: unexpected HUB/City switch.");
        if (cityCase.Matches(text).Count == 0)
            text = hubCase.Replace(text, m => m.Value + newline +
                m.Groups["indent"].Value + "case \"City\":", 1);
        else if (!Regex.IsMatch(text, @"case ""MapaHUB"":\s*case ""City"":"))
            throw new InvalidOperationException("PlayerInventory.cs: City is not next to HUB.");

        var oldDungeon = new Regex(@"case ""MapaTEST"":");
        var dungeon = new Regex(@"(?m)^(?<indent>[ \t]*)case ""DungeonMap"":");
        var encounter = new Regex(@"case ""EncounterMap"":");
        if (oldDungeon.Matches(text).Count + dungeon.Matches(text).Count != 1 ||
            encounter.Matches(text).Count > 1)
            throw new InvalidOperationException("PlayerInventory.cs: unexpected dungeon/encounter switch.");
        text = oldDungeon.Replace(text, "case \"DungeonMap\":", 1);
        if (encounter.Matches(text).Count == 0)
            text = dungeon.Replace(text, m => m.Value + newline +
                m.Groups["indent"].Value + "case \"EncounterMap\":", 1);
        else if (!Regex.IsMatch(text, @"case ""DungeonMap"":\s*case ""EncounterMap"":"))
            throw new InvalidOperationException("PlayerInventory.cs: EncounterMap is not next to DungeonMap.");
        change.after = text;
    }
}
#endif
