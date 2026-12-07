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

    public static bool SaveCharacter(
        CharacterData character,
        CharacterDatabase database)
    {
        if (database == null ||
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

            CharacterData character =
                TryLoadFile(path, characterId, database);

            if (character != null)
                return character;

            character = TryLoadFile(
                path + ".bak",
                characterId,
                database);

            if (character != null)
            {
                Debug.LogWarning(
                    "Character loaded from backup.");
            }

            return character;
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

            if (File.Exists(path))
                File.Delete(path);

            if (File.Exists(path + ".bak"))
                File.Delete(path + ".bak");

            if (File.Exists(path + ".tmp"))
                File.Delete(path + ".tmp");

            Debug.Log("Character deleted.");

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