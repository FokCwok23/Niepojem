using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

public static class CharacterSaveSystem
{
    private const string SaveExtension = ".save";
    private const int CurrentSaveVersion = 1;
    private const long MaxSaveSize = 5 * 1024 * 1024;

    public static string SaveDirectory =>
        Path.Combine(
            Application.persistentDataPath,
            "Characters");

    private static string GetSavePath(string characterId)
    {
        if (!Guid.TryParse(characterId, out Guid id))
        {
            throw new ArgumentException(
                "Invalid character ID.");
        }

        return Path.Combine(
            SaveDirectory,
            id.ToString("D") + SaveExtension);
    }

    // Independent marker: an older .bak cannot undo a dungeon entry.
    public static bool IsDungeonLocked(string characterId)
    {
        return File.Exists(GetSavePath(characterId) + ".dungeon");
    }

    public static bool MarkDungeonEntry(CharacterData character,
        CharacterDatabase database)
    {
        if (character == null || database == null ||
            !database.ValidateCharacter(character) ||
            character.isPermanentlyDead || character.isInDungeon)
            return false;

        try
        {
            Directory.CreateDirectory(SaveDirectory);
            string marker = GetSavePath(character.characterId) + ".dungeon";
            using (var stream = new FileStream(marker, FileMode.CreateNew,
                FileAccess.Write, FileShare.None))
            {
                stream.WriteByte(1);
                stream.Flush(true);
            }
            character.isInDungeon = true;
            return SaveCharacter(character, database);
        }
        catch (Exception exception)
        {
            Debug.LogError("Dungeon lock failed: " + exception.Message);
            return false;
        }
    }

    public static bool CompleteDungeon(CharacterData character, CharacterDatabase database)
    {
        if (character == null || character.isPermanentlyDead || !character.isInDungeon)
            return false;
        try
        {
            string marker = GetSavePath(character.characterId) + ".dungeon";
            if (!File.Exists(marker)) return false;
            character.isInDungeon = false;
            // Write twice so both main and backup represent a safe return.
            if (!SaveCharacter(character, database) || !SaveCharacter(character, database))
            {
                character.isInDungeon = true;
                return false;
            }
            File.Delete(marker);
            return true;
        }
        catch (Exception e)
        {
            character.isInDungeon = true;
            Debug.LogError("Dungeon completion failed: " + e.Message);
            return false;
        }
    }

    public static bool SaveCharacter(
        CharacterData character,
        CharacterDatabase database)
    {
        if (character == null || character.isPermanentlyDead || database == null ||
            !database.ValidateCharacter(character))
        {
            Debug.LogError(
                "Cannot save invalid character!");

            return false;
        }

        string tempPath = null;

        try
        {
            Directory.CreateDirectory(SaveDirectory);

            string path =
                GetSavePath(character.characterId);

            if (File.Exists(path + ".dead")) return false;
            tempPath = path + ".tmp";
            string backupPath = path + ".bak";

            character.saveVersion = CurrentSaveVersion;

            character.lastPlayedDate =
                DateTime.UtcNow.ToString("O");

            string json =
                JsonUtility.ToJson(character);

            byte[] encryptedData =
                SaveEncryption.Encrypt(json);

            if (encryptedData.Length > MaxSaveSize)
            {
                throw new IOException(
                    "Save file is too large.");
            }

            File.WriteAllBytes(
                tempPath, encryptedData);

            if (File.Exists(path))
            {
                File.Replace(
                    tempPath, path, backupPath);
            }
            else
            {
                File.Move(tempPath, path);
            }

            Debug.Log(
                "Character saved: " +
                character.characterName);

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "Save failed: " + exception.Message);

            return false;
        }
        finally
        {
            if (tempPath != null &&
                File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (Exception exception)
                {
                    Debug.LogWarning(exception.Message);
                }
            }
        }
    }

    public static CharacterData LoadCharacter(
        string characterId,
        CharacterDatabase database)
    {
        if (database == null)
            return null;

        try
        {
            string path = GetSavePath(characterId);

            if (File.Exists(path + ".dead") || IsDungeonLocked(characterId))
            {
                // Never purge an active expedition from an in-game menu.
                if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Menu" &&
                    (Unity.Netcode.NetworkManager.Singleton == null ||
                     !Unity.Netcode.NetworkManager.Singleton.IsListening))
                    DeleteCharacter(characterId);
                return null;
            }

            CharacterData character =
                TryLoadFile(path, characterId, database);

            if (character != null)
                {
                if (character.isInDungeon || character.isPermanentlyDead)
                {
                    if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Menu" &&
                        (Unity.Netcode.NetworkManager.Singleton == null || !Unity.Netcode.NetworkManager.Singleton.IsListening))
                        DeleteCharacter(characterId);
                    return null;
                }
                return character;
            }

            character = TryLoadFile(
                path + ".bak",
                characterId,
                database);

            if (character != null)
            {
                Debug.LogWarning(
                    "Character loaded from backup.");
            }

            return character != null &&
                !character.isInDungeon && !character.isPermanentlyDead
                ? character : null;
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "Load failed: " + exception.Message);

            return null;
        }
    }

    private static CharacterData TryLoadFile(
        string path,
        string expectedId,
        CharacterDatabase database)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            if (new FileInfo(path).Length > MaxSaveSize)
            {
                throw new IOException(
                    "Save file is too large.");
            }

            byte[] encryptedData =
                File.ReadAllBytes(path);

            string json =
                SaveEncryption.Decrypt(encryptedData);

            CharacterData character =
                JsonUtility.FromJson<CharacterData>(json);

            if (character == null)
                throw new Exception("Invalid character data.");

            if (character.saveVersion != CurrentSaveVersion)
                throw new Exception("Unsupported save version.");

            if (!Guid.TryParse(
                character.characterId, out Guid actualId) ||
                !Guid.TryParse(
                expectedId, out Guid requiredId) ||
                actualId != requiredId)
            {
                throw new Exception("Character ID mismatch.");
            }

            if (!database.ValidateCharacter(character))
            {
                throw new Exception(
                    "Character validation failed.");
            }

            return character;
        }
        catch (Exception exception)
        {
            Debug.LogWarning(
                "Cannot load save: " +
                Path.GetFileName(path) + " | " +
                exception.Message);

            return null;
        }
    }

    public static List<CharacterData> LoadAllCharacters(
        CharacterDatabase database)
    {
        List<CharacterData> characters =
            new List<CharacterData>();

        if (!Directory.Exists(SaveDirectory))
            return characters;

        HashSet<string> ids = new HashSet<string>();

        foreach (string file in Directory.GetFiles(
            SaveDirectory, "*" + SaveExtension))
        {
            ids.Add(
                Path.GetFileNameWithoutExtension(file));
        }

        foreach (string file in Directory.GetFiles(
            SaveDirectory, "*" + SaveExtension + ".bak"))
        {
            string fileName =
                Path.GetFileNameWithoutExtension(file);

            ids.Add(
                Path.GetFileNameWithoutExtension(fileName));
        }

        foreach (string suffix in new[] { ".dungeon", ".dead" })
        {
            foreach (string file in Directory.GetFiles(SaveDirectory, "*.save" + suffix))
                ids.Add(Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(file)));
        }

        foreach (string characterId in ids)
        {
            CharacterData character =
                LoadCharacter(characterId, database);

            if (character != null)
                characters.Add(character);
        }

        characters.Sort((a, b) =>
            string.CompareOrdinal(
                b.lastPlayedDate,
                a.lastPlayedDate));

        return characters;
    }

    public static bool DeleteCharacter(string characterId)
    {
        try
        {
            string path = GetSavePath(characterId);

            // Keep a durable tombstone until all recoverable files are gone.
            Directory.CreateDirectory(SaveDirectory);
            using (var stream = new FileStream(path + ".dead", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.WriteByte(1);
                stream.Flush(true);
            }
            if (File.Exists(path))
                File.Delete(path);

            if (File.Exists(path + ".bak"))
                File.Delete(path + ".bak");

            if (File.Exists(path + ".tmp"))
                File.Delete(path + ".tmp");

            File.Delete(path + ".dungeon");
            File.Delete(path + ".dead");
            Debug.Log("[Permadeath] Character deleted: " + characterId);

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "Delete failed: " + exception.Message);

            return false;
        }
    }
}