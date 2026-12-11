using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

public static class CharacterSaveSystem
{
    private const string SaveExtension = ".save";
    private const int CurrentSaveVersion = 1;
    private const long MaxSaveSize = 5 * 1024 * 1024;

    private static readonly object SaveLock = new();

    public static string SaveDirectory =>
        Path.Combine(
            Application.persistentDataPath,
            "Characters"
        );

    // ==============================
    // SAVE PATH
    // ==============================

    private static string GetSavePath(string characterId)
    {
        if (!Guid.TryParse(characterId, out Guid id) ||
            id == Guid.Empty)
        {
            throw new ArgumentException(
                "Invalid character ID."
            );
        }

        return Path.Combine(
            SaveDirectory,
            id.ToString("D") + SaveExtension
        );
    }

    // ==============================
    // SAVE MARKERS
    // ==============================

    public static bool IsDungeonLocked(
        string characterId)
    {
        return File.Exists(
            GetSavePath(characterId) + ".dungeon"
        );
    }

    public static bool IsDeathLocked(
        string characterId)
    {
        return File.Exists(
            GetSavePath(characterId) + ".dead"
        );
    }

    private static void CreateMarker(
        string path,
        bool overwrite)
    {
        using (FileStream stream = new FileStream(
            path,
            overwrite
                ? FileMode.Create
                : FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None))
        {
            stream.WriteByte(1);
            stream.Flush(true);
        }
    }

    // ==============================
    // CHARACTER VALIDATION
    // ==============================

    private static bool ValidateCharacterSave(
        CharacterData character,
        CharacterDatabase database)
    {
        if (character == null ||
            database == null ||
            character.isPermanentlyDead)
            return false;

        if (!Guid.TryParse(
            character.characterId,
            out Guid characterId))
            return false;

        if (characterId == Guid.Empty)
            return false;

        if (!database.ValidateCharacter(character))
            return false;

        if (!ValidateInventory(character, database))
        {
            Debug.LogWarning(
                "[CharacterSave] Invalid inventory structure."
            );

            return false;
        }

        return true;
    }

    private static bool IsUnsafeSave(CharacterData character)
    {
        return character != null &&
            (character.isInDungeon || character.isPermanentlyDead);
    }

    private static bool ValidateInventory(
        CharacterData character, CharacterDatabase database)
    {
        return character != null && database != null &&
            database.HasValidItemDatabase() &&
            InventorySerializer.ValidateSaveStructure(character.inventorySave) &&
            InventoryLoader.TryLoad(character.inventorySave,
                database.ItemDatabase, out _);
    }

    // ==============================
    // DUNGEON ENTRY
    // ==============================

    public static bool MarkDungeonEntry(
        CharacterData character,
        CharacterDatabase database)
    {
        lock (SaveLock)
        {
            if (!ValidateCharacterSave(character, database) ||
                character.isInDungeon)
                return false;

            try
            {
                Directory.CreateDirectory(SaveDirectory);

                string path =
                    GetSavePath(character.characterId);

                if (File.Exists(path + ".dead") ||
                    File.Exists(path + ".dungeon"))
                    return false;

                CreateMarker(
                    path + ".dungeon",
                    false
                );

                character.isInDungeon = true;

                if (!SaveCharacterInternal(
                    character,
                    database,
                    true))
                {
                    Debug.LogError(
                        "[CharacterSave] Dungeon entry save failed. " +
                        "Dungeon marker retained."
                    );

                    return false;
                }

                Debug.Log(
                    "[CharacterSave] Dungeon entry locked."
                );

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "Dungeon lock failed: " +
                    exception.Message
                );

                return false;
            }
        }
    }

    // ==============================
    // COMPLETE DUNGEON
    // ==============================

    public static bool CompleteDungeon(
        CharacterData character,
        CharacterDatabase database)
    {
        lock (SaveLock)
        {
            if (!ValidateCharacterSave(character, database) ||
                !character.isInDungeon)
                return false;

            if (UnityEngine.SceneManagement.SceneManager
                .GetActiveScene().name != "MapaHUB")
                return false;

            try
            {
                string path =
                    GetSavePath(character.characterId);

                string marker =
                    path + ".dungeon";

                if (!File.Exists(marker) ||
                    File.Exists(path + ".dead"))
                    return false;

                CharacterData pendingSave =
                    CloneCharacter(character);

                if (pendingSave == null)
                    return false;

                pendingSave.isInDungeon = false;

                // Both files must represent a completed
                // expedition before removing the marker.

                if (!SaveCharacterInternal(
                    pendingSave,
                    database,
                    true))
                    return false;

                if (!SaveCharacterInternal(
                    pendingSave,
                    database,
                    true))
                    return false;

                CharacterData mainSave =
                    TryLoadFile(
                        path,
                        character.characterId,
                        database
                    );

                CharacterData backupSave =
                    TryLoadFile(
                        path + ".bak",
                        character.characterId,
                        database
                    );

                if (!IsSafeCompletedSave(
                    mainSave,
                    pendingSave))
                    return false;

                if (!IsSafeCompletedSave(
                    backupSave,
                    pendingSave))
                    return false;

                if (File.Exists(path + ".dead"))
                    return false;

                File.Delete(marker);

                character.isInDungeon = false;

                character.saveVersion =
                    pendingSave.saveVersion;

                character.lastPlayedDate =
                    pendingSave.lastPlayedDate;

                Debug.Log(
                    "[CharacterSave] Dungeon completed safely."
                );

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "Dungeon completion failed: " +
                    exception.Message
                );

                return false;
            }
        }
    }

    private static bool IsSafeCompletedSave(
        CharacterData savedCharacter,
        CharacterData expectedCharacter)
    {
        if (savedCharacter == null ||
            expectedCharacter == null ||
            savedCharacter.isInDungeon ||
            savedCharacter.isPermanentlyDead)
            return false;

        // The two writes may have different timestamps.
        // Compare all remaining serialized character data.

        savedCharacter.lastPlayedDate =
            expectedCharacter.lastPlayedDate;

        return JsonUtility.ToJson(savedCharacter) ==
               JsonUtility.ToJson(expectedCharacter);
    }

    // ==============================
    // PUBLIC SAVE
    // ==============================

    public static bool SaveCharacter(
        CharacterData character,
        CharacterDatabase database)
    {
        lock (SaveLock)
        {
            return SaveCharacterInternal(
                character,
                database,
                false
            );
        }
    }

    // ==============================
    // INTERNAL SAFE SAVE
    // ==============================

    private static bool SaveCharacterInternal(
        CharacterData character,
        CharacterDatabase database,
        bool allowDungeonTransition)
    {
        if (!ValidateCharacterSave(
            character,
            database))
        {
            Debug.LogError(
                "[CharacterSave] Cannot save invalid character."
            );

            return false;
        }

        string tempPath = null;
        string backupTempPath = null;

        try
        {
            Directory.CreateDirectory(SaveDirectory);

            string path =
                GetSavePath(character.characterId);

            string backupPath =
                path + ".bak";

            tempPath =
                path + ".tmp";

            backupTempPath =
                path + ".bak.tmp";

            if (File.Exists(path + ".dead"))
                return false;

            bool dungeonLocked =
                File.Exists(path + ".dungeon");

            if (!allowDungeonTransition &&
                (dungeonLocked || character.isInDungeon))
            {
                Debug.LogWarning(
                    "[CharacterSave] Regular save blocked " +
                    "during active expedition."
                );

                return false;
            }

            if (allowDungeonTransition &&
                !dungeonLocked)
                return false;

            if (!allowDungeonTransition)
            {
                CharacterData existing = TryLoadFile(path,
                    character.characterId, database, true);
                CharacterData existingBackup = TryLoadFile(backupPath,
                    character.characterId, database, true);
                if (IsUnsafeSave(existing) || IsUnsafeSave(existingBackup))
                    return false;
            }

            CharacterData pendingSave =
                CloneCharacter(character);

            if (pendingSave == null)
                return false;

            pendingSave.saveVersion =
                CurrentSaveVersion;

            pendingSave.lastPlayedDate =
                DateTime.UtcNow.ToString("O");

            string json =
                JsonUtility.ToJson(pendingSave);

            byte[] encryptedData =
                SaveEncryption.Encrypt(json);

            if (encryptedData == null ||
                encryptedData.Length == 0 ||
                encryptedData.Length > MaxSaveSize)
            {
                throw new IOException(
                    "Invalid encrypted save size."
                );
            }

            // Write and flush the temporary save.

            WriteDurableFile(
                tempPath,
                encryptedData
            );

            // Verify that the temporary file can
            // actually be decrypted and loaded.

            CharacterData verifiedSave =
                TryLoadFile(
                    tempPath,
                    character.characterId,
                    database
                );

            if (verifiedSave == null ||
                JsonUtility.ToJson(verifiedSave) != json)
            {
                throw new IOException(
                    "Temporary save verification failed."
                );
            }

            // Check the previous main save before
            // replacing the existing backup.

            CharacterData previousMain =
                TryLoadFile(
                    path,
                    character.characterId,
                    database
                );

            CharacterData previousBackup =
                TryLoadFile(
                    backupPath,
                    character.characterId,
                    database
                );

            bool mainIsValid =
                previousMain != null &&
                !previousMain.isPermanentlyDead &&
                (!previousMain.isInDungeon ||
                    allowDungeonTransition);

            bool backupIsValid =
                previousBackup != null &&
                !previousBackup.isPermanentlyDead &&
                (!previousBackup.isInDungeon ||
                    allowDungeonTransition);

            // Never replace a valid backup with
            // a corrupted main file.

            if (mainIsValid)
            {
                byte[] previousMainBytes =
                    File.ReadAllBytes(path);

                WriteDurableFile(
                    backupTempPath,
                    previousMainBytes
                );

                CharacterData verifiedBackup =
                    TryLoadFile(
                        backupTempPath,
                        character.characterId,
                        database
                    );

                if (verifiedBackup == null ||
                    JsonUtility.ToJson(verifiedBackup) !=
                    JsonUtility.ToJson(previousMain))
                {
                    throw new IOException(
                        "Backup verification failed."
                    );
                }

                ReplaceFile(
                    backupTempPath,
                    backupPath
                );
            }
            else if (!backupIsValid)
            {
                // First save, or no valid previous copy.
                // Create a verified backup from the new save.

                WriteDurableFile(
                    backupTempPath,
                    encryptedData
                );

                CharacterData verifiedBackup =
                    TryLoadFile(
                        backupTempPath,
                        character.characterId,
                        database
                    );

                if (verifiedBackup == null ||
                    JsonUtility.ToJson(verifiedBackup) != json)
                {
                    throw new IOException(
                        "New backup verification failed."
                    );
                }

                ReplaceFile(
                    backupTempPath,
                    backupPath
                );
            }
            else
            {
                Debug.LogWarning(
                    "[CharacterSave] Main save invalid or missing. " +
                    "Existing valid backup preserved."
                );
            }

            if (File.Exists(path + ".dead"))
                return false;

            // Commit the verified main save.
            // The backup was handled separately.

            ReplaceFile(
                tempPath,
                path
            );

            CharacterData committedSave =
                TryLoadFile(
                    path,
                    character.characterId,
                    database
                );

            if (committedSave == null ||
                JsonUtility.ToJson(committedSave) != json)
            {
                throw new IOException(
                    "Committed save verification failed."
                );
            }

            // Update in-memory metadata only after
            // the disk save has been verified.

            character.saveVersion =
                pendingSave.saveVersion;

            character.lastPlayedDate =
                pendingSave.lastPlayedDate;

            Debug.Log(
                "[CharacterSave] Character saved: " +
                character.characterName
            );

            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError(
                "[CharacterSave] Save failed: " +
                exception.Message
            );

            return false;
        }
        finally
        {
            TryDeleteTemporaryFile(tempPath);
            TryDeleteTemporaryFile(backupTempPath);
        }
    }

    // ==============================
    // DURABLE FILE WRITE
    // ==============================

    private static void WriteDurableFile(
        string path,
        byte[] data)
    {
        if (data == null ||
            data.Length == 0 ||
            data.Length > MaxSaveSize)
        {
            throw new IOException(
                "Invalid file data."
            );
        }

        using (FileStream stream = new FileStream(
            path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None))
        {
            stream.Write(
                data,
                0,
                data.Length
            );

            stream.Flush(true);
        }
    }

    // ==============================
    // FILE REPLACEMENT
    // ==============================

    private static void ReplaceFile(
        string source,
        string destination)
    {
        if (File.Exists(destination))
        {
            File.Replace(
                source,
                destination,
                null
            );
        }
        else
        {
            File.Move(
                source,
                destination
            );
        }
    }

    // ==============================
    // CHARACTER CLONE
    // ==============================

    private static CharacterData CloneCharacter(
        CharacterData character)
    {
        if (character == null)
            return null;

        return JsonUtility.FromJson<CharacterData>(
            JsonUtility.ToJson(character)
        );
    }

    // ==============================
    // TEMPORARY FILE CLEANUP
    // ==============================

    private static void TryDeleteTemporaryFile(
        string path)
    {
        if (string.IsNullOrEmpty(path))
            return;

        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception exception)
        {
            Debug.LogWarning(
                "[CharacterSave] Temporary file cleanup failed: " +
                exception.Message
            );
        }
    }

    // ==============================
    // LOAD CHARACTER
    // ==============================

    public static CharacterData LoadCharacter(
        string characterId,
        CharacterDatabase database)
    {
        lock (SaveLock)
        {
            if (database == null || !database.HasValidItemDatabase())
                return null;

            try
            {
                string path =
                    GetSavePath(characterId);

                if (File.Exists(path + ".dead"))
                    return null;

                if (File.Exists(path + ".dungeon"))
                {
                    if (CanPurgeCharacter())
                    {
                        DeleteCharacter(characterId);
                    }

                    return null;
                }

                CharacterData character =
                    TryLoadFile(
                        path,
                        characterId,
                        database,
                        true
                    );

                if (character != null)
                {
                    CharacterData backupFlags = TryLoadFile(path + ".bak",
                        characterId, database, true);
                    if (IsUnsafeSave(backupFlags) || character.isInDungeon ||
                        character.isPermanentlyDead)
                    {
                        if (CanPurgeCharacter())
                        {
                            DeleteCharacter(characterId);
                        }

                        return null;
                    }

                    if (File.Exists(path + ".dead") ||
                        File.Exists(path + ".dungeon"))
                        return null;

                    return character;
                }

                // Main save invalid or missing.
                // Attempt recovery from the backup.

                character =
                    TryLoadFile(
                        path + ".bak",
                        characterId,
                        database,
                        true
                    );

                if (character == null)
                    return null;

                if (character.isInDungeon ||
                    character.isPermanentlyDead)
                {
                    if (CanPurgeCharacter())
                    {
                        DeleteCharacter(characterId);
                    }

                    return null;
                }

                if (File.Exists(path + ".dead") ||
                    File.Exists(path + ".dungeon"))
                    return null;

                Debug.LogWarning(
                    "[CharacterSave] Character loaded " +
                    "from last valid backup."
                );

                return character;
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[CharacterSave] Load failed: " +
                    exception.Message
                );

                return null;
            }
        }
    }

    private static bool CanPurgeCharacter()
    {
        var manager =
            Unity.Netcode.NetworkManager.Singleton;

        return UnityEngine.SceneManagement.SceneManager
                   .GetActiveScene().name == "Menu" &&
               (manager == null || !manager.IsListening);
    }

    // ==============================
    // FILE VALIDATION AND LOADING
    // ==============================

    private static CharacterData TryLoadFile(
        string path,
        string expectedId,
        CharacterDatabase database,
        bool preserveUnsafeFlags = false)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            long fileSize =
                new FileInfo(path).Length;

            if (fileSize <= 0 ||
                fileSize > MaxSaveSize)
            {
                throw new IOException(
                    "Invalid save file size."
                );
            }

            byte[] encryptedData =
                File.ReadAllBytes(path);

            if (encryptedData.Length == 0 ||
                encryptedData.Length > MaxSaveSize)
            {
                throw new IOException(
                    "Invalid encrypted data size."
                );
            }

            string json =
                SaveEncryption.Decrypt(
                    encryptedData
                );

            if (string.IsNullOrWhiteSpace(json))
            {
                throw new IOException(
                    "Empty decrypted save."
                );
            }

            CharacterData character =
                JsonUtility.FromJson<CharacterData>(
                    json
                );

            if (character == null)
            {
                throw new Exception(
                    "Invalid character data."
                );
            }

            if (!Guid.TryParse(
                character.characterId,
                out Guid actualId) ||
                !Guid.TryParse(
                    expectedId,
                    out Guid requiredId) ||
                actualId != requiredId ||
                actualId == Guid.Empty)
            {
                throw new Exception(
                    "Character ID mismatch."
                );
            }

            // Preserve death and expedition flags
            // for the caller's permadeath checks.

            if (preserveUnsafeFlags &&
                (character.isPermanentlyDead || character.isInDungeon))
                return character;

            if (character.isPermanentlyDead)
                return null;

            if (character.saveVersion !=
                CurrentSaveVersion)
            {
                throw new Exception(
                    "Unsupported save version."
                );
            }

            if (!database.ValidateCharacter(character))
            {
                throw new Exception(
                    "Character validation failed."
                );
            }

            if (!ValidateInventory(character, database))
            {
                throw new Exception(
                    "Inventory validation failed."
                );
            }

            return character;
        }
        catch (Exception exception)
        {
            Debug.LogWarning(
                "[CharacterSave] Cannot load save: " +
                Path.GetFileName(path) + " | " +
                exception.Message
            );

            return null;
        }
    }

    // ==============================
    // LOAD ALL CHARACTERS
    // ==============================

    public static List<CharacterData> LoadAllCharacters(
        CharacterDatabase database)
    {
        lock (SaveLock)
        {
            List<CharacterData> characters = new();

            if (database == null || !database.HasValidItemDatabase() ||
                !Directory.Exists(SaveDirectory))
                return characters;

            try
            {
                HashSet<string> ids =
                    new(StringComparer.OrdinalIgnoreCase);

                foreach (string file in Directory.GetFiles(
                    SaveDirectory,
                    "*" + SaveExtension))
                {
                    ids.Add(
                        Path.GetFileNameWithoutExtension(file)
                    );
                }

                foreach (string file in Directory.GetFiles(
                    SaveDirectory,
                    "*" + SaveExtension + ".bak"))
                {
                    string fileName =
                        Path.GetFileNameWithoutExtension(file);

                    ids.Add(
                        Path.GetFileNameWithoutExtension(
                            fileName
                        )
                    );
                }

                foreach (string suffix in new[]
                {
                    ".dungeon",
                    ".dead"
                })
                {
                    foreach (string file in Directory.GetFiles(
                        SaveDirectory,
                        "*.save" + suffix))
                    {
                        ids.Add(
                            Path.GetFileNameWithoutExtension(
                                Path.GetFileNameWithoutExtension(
                                    file
                                )
                            )
                        );
                    }
                }

                foreach (string characterId in ids)
                {
                    if (!Guid.TryParse(
                        characterId,
                        out Guid id))
                        continue;

                    CharacterData character =
                        LoadCharacter(
                            id.ToString("D"),
                            database
                        );

                    if (character != null)
                        characters.Add(character);
                }

                characters.Sort((a, b) =>
                    string.CompareOrdinal(
                        b.lastPlayedDate,
                        a.lastPlayedDate
                    )
                );
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[CharacterSave] Character list loading failed: " +
                    exception.Message
                );
            }

            return characters;
        }
    }

    // ==============================
    // PERMANENT CHARACTER DELETION
    // ==============================

    public static bool DeleteCharacter(
        string characterId)
    {
        lock (SaveLock)
        {
            try
            {
                string path =
                    GetSavePath(characterId);

                Directory.CreateDirectory(
                    SaveDirectory
                );

                // Permanent death tombstone.
                // Keep it even after deleting the save.

                if (!File.Exists(path + ".dead"))
                {
                    CreateMarker(
                        path + ".dead",
                        false
                    );
                }

                DeleteFileIfExists(path);

                DeleteFileIfExists(
                    path + ".bak"
                );

                DeleteFileIfExists(
                    path + ".tmp"
                );

                DeleteFileIfExists(
                    path + ".bak.tmp"
                );

                DeleteFileIfExists(
                    path + ".dungeon"
                );

                // Do not delete the .dead marker.

                Debug.Log(
                    "[Permadeath] Character deleted: " +
                    characterId
                );

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[CharacterSave] Delete failed: " +
                    exception.Message
                );

                return false;
            }
        }
    }

    private static void DeleteFileIfExists(
        string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }
}