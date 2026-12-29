#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public sealed class ExpeditionScriptUpdater : EditorWindow
{
    private sealed class Change
    {
        public string source, dest;
        public byte[] incoming, original;
        public bool IsNew => original == null;
    }

    private readonly List<Change> changes = new List<Change>();
    private readonly List<string> report = new List<string>();
    private string selectedFolder;
    private Vector2 scroll;
    private bool ready;

    [MenuItem("Tools/Expedition/Script Updater")]
    private static void Open() => GetWindow<ExpeditionScriptUpdater>("Script Updater");

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Expedition Script Updater", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Wskaż rozpakowany katalog z REPLACE i NEW lub sam REPLACE. " +
            "OPTIONAL nigdy nie jest importowany automatycznie.", MessageType.Info);
        if (GUILayout.Button("1. Wybierz folder paczki"))
        {
            string path = EditorUtility.OpenFolderPanel("Wybierz folder paczki", "", "");
            if (!string.IsNullOrEmpty(path))
            {
                selectedFolder = path;
                Preview();
            }
        }

        if (!string.IsNullOrEmpty(selectedFolder))
        {
            EditorGUILayout.LabelField("Folder", selectedFolder);
            if (GUILayout.Button("Odśwież podgląd")) Preview();
        }

        EditorGUILayout.LabelField("Podgląd", EditorStyles.boldLabel);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        foreach (var line in report) EditorGUILayout.SelectableLabel(line, EditorStyles.wordWrappedLabel,
            GUILayout.MinHeight(32));
        EditorGUILayout.EndScrollView();

        int replace = changes.Count(x => !x.IsNew);
        int create = changes.Count(x => x.IsNew);
        EditorGUILayout.LabelField($"Podmień: {replace} | Dodaj: {create}");
        using (new EditorGUI.DisabledScope(!ready || changes.Count == 0 || EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("2. Zastosuj aktualizację")) Apply();
        }
    }

    private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

    private static string Relative(string absolute)
    {
        string prefix = ProjectRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        + Path.DirectorySeparatorChar;
        if (!absolute.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Ścieżka poza projektem: " + absolute);
        return absolute.Substring(prefix.Length).Replace('\\', '/');
    }

    private void Preview()
    {
        ready = false;
        changes.Clear();
        report.Clear();
        try
        {
            string folder = Path.GetFullPath(selectedFolder);
            string replaceDir = Directory.Exists(Path.Combine(folder, "REPLACE"))
                ? Path.Combine(folder, "REPLACE") : null;
            bool onlyReplace = string.Equals(new DirectoryInfo(folder).Name, "REPLACE", StringComparison.OrdinalIgnoreCase);
            if (onlyReplace) replaceDir = folder;
            if (replaceDir == null)
                throw new InvalidOperationException("Wybierz główny folder rozpakowanej paczki lub REPLACE.");

            string newDir = onlyReplace ? null : Path.Combine(folder, "NEW");
            var assetScripts = AssetDatabase.GetAllAssetPaths()
                .Where(x => x.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                    && x.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                .GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);

            var replaceFiles = Directory.GetFiles(replaceDir, "*.cs", SearchOption.AllDirectories);
            var newFiles = newDir != null && Directory.Exists(newDir)
                ? Directory.GetFiles(newDir, "*.cs", SearchOption.AllDirectories) : Array.Empty<string>();
            if (replaceFiles.Length == 0) throw new InvalidOperationException("REPLACE nie zawiera skryptów.");
            bool errors = false;
            var duplicateNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in replaceFiles.Concat(newFiles))
            {
                string name = Path.GetFileName(source);
                if (!seen.Add(name)) duplicateNames.Add(name);
            }
            foreach (string source in replaceFiles)
            {
                string name = Path.GetFileName(source);
                if (duplicateNames.Contains(name))
                { report.Add("BŁĄD – powtórzona nazwa w paczce: " + name); errors = true; continue; }

                if (!assetScripts.TryGetValue(name, out string[] matches) || matches.Length == 0)
                { report.Add("BRAK – " + name + " (nie znaleziono w Assets)"); errors = true; continue; }
                if (matches.Length != 1)
                { report.Add("DUPLIKAT – " + name + ": " + string.Join(", ", matches)); errors = true; continue; }
                string dest = Path.GetFullPath(Path.Combine(ProjectRoot, matches[0]));
                if (string.Equals(dest, Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
                { report.Add("BŁĄD – plik źródłowy jest plikiem projektu: " + name); errors = true; continue; }
                byte[] incoming = File.ReadAllBytes(source);
                byte[] original = File.ReadAllBytes(dest);
                if (incoming.SequenceEqual(original))
                { report.Add("BEZ ZMIAN – " + matches[0]); continue; }
                changes.Add(new Change { source = source, dest = dest, incoming = incoming, original = original });
                report.Add("PODMIEŃ – " + matches[0]);
            }

            foreach (string source in newFiles)
            {
                string name = Path.GetFileName(source);
                if (duplicateNames.Contains(name))
                { report.Add("BŁĄD – powtórzona nazwa w paczce: " + name); errors = true; continue; }
                byte[] incoming = File.ReadAllBytes(source);
                if (assetScripts.TryGetValue(name, out string[] matches))
                {
                    if (matches.Length == 1 && incoming.SequenceEqual(File.ReadAllBytes(Path.Combine(ProjectRoot, matches[0]))))
                    { report.Add("JUŻ ISTNIEJE – " + matches[0]); continue; }
                    report.Add("KONFLIKT – nowy plik " + name + " już istnieje: " + string.Join(", ", matches));
                    errors = true;
                    continue;
                }
                string sub = source.Substring(newDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                // Zachowuje podfolder Editor, by skrypty edytora nie trafiły do buildu.
                string dest = Path.GetFullPath(Path.Combine(Application.dataPath, "scripts", "ExpeditionUpdate", sub));
                if (File.Exists(dest) || File.Exists(dest + ".meta"))
                { report.Add("KONFLIKT – " + Relative(dest)); errors = true; continue; }
                changes.Add(new Change { source = source, dest = dest, incoming = incoming });
                report.Add("DODAJ – " + Relative(dest));
            }

            ready = !errors;
            if (errors) report.Add("Aktualizacja zablokowana do wyjaśnienia braków lub konfliktów.");
            else if (changes.Count == 0) report.Add("Wszystkie pliki są już aktualne.");
            else report.Add("Gotowe. Pliki .meta pozostaną bez zmian.");
        }
        catch (Exception e)
        {
            changes.Clear();
            report.Add("BŁĄD – " + e.Message);
        }
        Repaint();
    }

    private void Apply()
    {
        if (!ready || changes.Count == 0 || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorUtility.DisplayDialog("Aktualizacja skryptów",
                "Podmienić istniejące pliki i dodać nowe? Najpierw zostanie wykonana kopia zapasowa. " +
                "Lokalne zmiany w podmienianych skryptach zostaną zastąpione.", "Zastosuj", "Anuluj"))
            return;

        string backupRoot = Path.Combine(ProjectRoot, "ScriptUpdateBackups",
            DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
        var touched = new List<Change>();
        bool editing = false;
        try
        {
            // Sprawdzenie, że od momentu podglądu nie zmieniło się żadne źródło ani cel.
            foreach (var c in changes)
            {
                if (!File.ReadAllBytes(c.source).SequenceEqual(c.incoming))
                    throw new InvalidOperationException("Źródło zmieniło się po podglądzie: " + c.source);
                if (c.IsNew)
                {
                    if (File.Exists(c.dest) || File.Exists(c.dest + ".meta"))
                        throw new InvalidOperationException("Pojawił się nowy plik: " + c.dest);
                }
                else if (!File.Exists(c.dest) || !File.ReadAllBytes(c.dest).SequenceEqual(c.original))
                    throw new InvalidOperationException("Plik projektu zmienił się po podglądzie: " + c.dest);
            }

            Directory.CreateDirectory(backupRoot);
            foreach (var c in changes.Where(x => !x.IsNew))
            {
                string backup = Path.Combine(backupRoot, Relative(c.dest));
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                File.WriteAllBytes(backup, c.original);
            }
            File.WriteAllLines(Path.Combine(backupRoot, "manifest.txt"), changes.Select(c =>
                (c.IsNew ? "ADDED " : "REPLACED ") + Relative(c.dest)));

            AssetDatabase.StartAssetEditing();
            editing = true;
            foreach (var c in changes)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(c.dest));
                touched.Add(c);
                File.WriteAllBytes(c.dest, c.incoming);
            }
            ready = false;
            Debug.Log("[Expedition Updater] Aktualizacja zakończona: " + touched.Count +
                " plików. Backup: " + backupRoot);
            EditorUtility.DisplayDialog("Zaktualizowano",
                "Pliki: " + touched.Count + "\nKopia zapasowa:\n" + backupRoot +
                "\nPo zamknięciu okna Unity rozpocznie kompilację.", "OK");
        }
        catch (Exception e)
        {
            bool restored = true;
            foreach (var c in touched.AsEnumerable().Reverse())
            {
                try
                {
                    if (c.IsNew) { if (File.Exists(c.dest)) File.Delete(c.dest); }
                    else File.WriteAllBytes(c.dest, c.original);
                }
                catch (Exception rollback)
                { restored = false; Debug.LogError("[Expedition Updater] Błąd przywracania: " + rollback.Message); }
            }
            ready = false;
            Debug.LogError("[Expedition Updater] " + e.Message);
            EditorUtility.DisplayDialog("Aktualizacja przerwana",
                e.Message + "\n" + (restored ? "Dotknięte pliki przywrócono." :
                "Nie udało się przywrócić wszystkich plików. Użyj kopii: " + backupRoot), "OK");
        }
        finally
        {
            if (editing) AssetDatabase.StopAssetEditing();
            AssetDatabase.Refresh();
        }
    }
}
#endif
