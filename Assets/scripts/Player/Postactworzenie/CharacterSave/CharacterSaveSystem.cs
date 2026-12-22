
using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

public static class CharacterSaveSystem
{
    private const string SaveExtension = ".save";
    private const int CurrentSaveVersion = 1;
    private const long MaxSaveSize = 5 * 1024 * 1024;

    private const string DungeonExtension = ".dungeon";
    private const string DownedExtension = ".downed";
    private const string DeathExtension = ".dead";

    private static readonly object SaveLock = new();

    // Old v1 character saves used Luck as the fifth stat.
    // Preserve spent points by migrating them into Precision.
    // This DTO is only used to read old saves and is never written.
    [Serializable]
    private sealed class LegacyAllocation
    {
        public int luck;
    }

    [Serializable]
    private sealed class LegacyCharacter
    {
        public LegacyAllocation allocatedStats;
    }

    private static void MigrateLegacyStats(
        CharacterData character,
        string json)
    {
        if (character == null ||
            character.allocatedStats == null ||
            character.allocatedStats.precision != 0 ||
            json.IndexOf("\"luck\"", StringComparison.Ordinal) < 0)
            return;

        LegacyCharacter legacy =
            JsonUtility.FromJson<LegacyCharacter>(json);

        if (legacy?.allocatedStats != null)
        {
            character.allocatedStats.precision =
                legacy.allocatedStats.luck;
        }
    }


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

    public static bool IsDungeonLocked(string characterId)
    {
        return File.Exists(
            GetSavePath(characterId) + DungeonExtension
        );
    }

    public static bool IsDownedLocked(string characterId)
    {
        return File.Exists(
            GetSavePath(characterId) + DownedExtension
        );
    }

    public static bool IsDeathLocked(string characterId)
    {
        return File.Exists(
            GetSavePath(characterId) + DeathExtension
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
    // DOWNED STATE
    // ==============================

    public static bool MarkDowned(string characterId)
    {
        lock (SaveLock)
        {
            try
            {
                Directory.CreateDirectory(SaveDirectory);

                string path = GetSavePath(characterId);

                if (File.Exists(path + DeathExtension))
                    return false;

                string marker = path + DownedExtension;

                if (!File.Exists(marker))
                {
                    CreateMarker(marker, false);
                }

                Debug.Log(
                    "[CharacterSave] Character marked as downed: " +
                    characterId
                );

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[CharacterSave] Downed marker failed: " +
                    exception.Message
                );

                return false;
            }
        }
    }

    // ==============================
    // REVIVE STATE
    // ==============================

    public static bool ClearDowned(string characterId)
    {
        lock (SaveLock)
        {
            try
            {
                string path = GetSavePath(characterId);

                if (File.Exists(path + DeathExtension))
                    return false;

                DeleteFileIfExists(
                    path + DownedExtension
                );

                Debug.Log(
                    "[CharacterSave] Downed marker cleared: " +
                    characterId
                );

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[CharacterSave] Cannot clear downed marker: " +
                    exception.Message
                );

                return false;
            }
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
               (character.isInDungeon ||
                character.isPermanentlyDead);
    }

private static bool ValidateInventory(
    CharacterData character,
    CharacterDatabase database)
{
    if (character == null ||
        database == null ||
        !database.HasValidItemDatabase())
        return false;

    ItemDatabase itemDatabase =
        database.ItemDatabase;

    if (!InventorySerializer.ValidateSaveStructure(
        character.inventorySave))
        return false;

    if (!InventoryLoader.TryLoad(
        character.inventorySave,
        itemDatabase,
        out _))
        return false;

    if (!EquipmentSerializer.ValidateSaveStructure(
        character.equipmentSave))
        return false;

    if (!EquipmentSerializer.TryLoad(
        character.equipmentSave,
        itemDatabase,
        out _))
        return false;

    if (!EquipmentSerializer.ValidateCombinedSave(
        character.inventorySave,
        character.equipmentSave,
        itemDatabase))
        return false;

    return true;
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

                if (File.Exists(path + DeathExtension) ||
                    File.Exists(path + DownedExtension) ||
                    File.Exists(path + DungeonExtension))
                    return false;

                CreateMarker(
                    path + DungeonExtension,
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
                    "[CharacterSave] Dungeon lock failed: " +
                    exception.Message
                );

                return false;
            }
        }
    }

    // ==============================
    // DUNGEON CHECKPOINT
    // ==============================

    public static bool SaveDungeonProgress(
        CharacterData character,
        CharacterDatabase database)
    {
        lock (SaveLock)
        {
            if (!ValidateCharacterSave(character, database) ||
                !character.isInDungeon)
                return false;

            try
            {
                string path =
                    GetSavePath(character.characterId);

                if (!File.Exists(path + DungeonExtension) ||
                    File.Exists(path + DownedExtension) ||
                    File.Exists(path + DeathExtension))
                    return false;

                if (character.hasSavedResources &&
                    character.savedHealth <= 0)
                    return false;

                return SaveCharacterInternal(
                    character,
                    database,
                    true
                );
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[CharacterSave] Dungeon progress save failed: " +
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
        if (UnityEngine.SceneManagement.SceneManager
            .GetActiveScene().name != "MapaHUB")
            return false;

        return FinalizeDungeonSave(
            character,
            database
        );
    }

    // ==============================
    // SAVE DUNGEON EXIT
    // ==============================

    public static bool SaveDungeonExit(
        CharacterData character,
        CharacterDatabase database)
    {
        return FinalizeDungeonSave(
            character,
            database
        );
    }

    // ==============================
    // FINALIZE DUNGEON SAVE
    // ==============================

    private static bool FinalizeDungeonSave(
        CharacterData character,
        CharacterDatabase database)
    {
        lock (SaveLock)
        {
            if (!ValidateCharacterSave(character, database) ||
                !character.isInDungeon)
                return false;

            if (character.hasSavedResources &&
                character.savedHealth <= 0)
                return false;

            try
            {
                string path =
                    GetSavePath(character.characterId);

                string marker =
                    path + DungeonExtension;

                if (!File.Exists(marker) ||
                    File.Exists(path + DeathExtension) ||
                    File.Exists(path + DownedExtension))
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

                if (File.Exists(path + DeathExtension) ||
                    File.Exists(path + DownedExtension))
                    return false;

                File.Delete(marker);

                character.isInDungeon = false;

                character.saveVersion =
                    pendingSave.saveVersion;

                character.lastPlayedDate =
                    pendingSave.lastPlayedDate;

                Debug.Log(
                    "[CharacterSave] Dungeon save finalized safely."
                );

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[CharacterSave] Dungeon finalization failed: " +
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

            if (File.Exists(path + DeathExtension) ||
                File.Exists(path + DownedExtension))
                return false;

            bool dungeonLocked =
                File.Exists(path + DungeonExtension);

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

            CharacterData existing = TryLoadFile(
                path,
                character.characterId,
                database,
                true
            );

            CharacterData existingBackup = TryLoadFile(
                backupPath,
                character.characterId,
                database,
                true
            );

            if ((existing != null &&
                 existing.isPermanentlyDead) ||
                (existingBackup != null &&
                 existingBackup.isPermanentlyDead))
                return false;

            if (!allowDungeonTransition)
            {
                if (IsUnsafeSave(existing) ||
                    IsUnsafeSave(existingBackup))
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

            // Write and verify temporary save.

            WriteDurableFile(
                tempPath,
                encryptedData
            );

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

            // Validate previous saves.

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

            // Never replace a valid backup
            // with a corrupted main file.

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

            if (File.Exists(path + DeathExtension) ||
                File.Exists(path + DownedExtension))
                return false;

            // Commit verified main save.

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
            if (database == null ||
                !database.HasValidItemDatabase())
                return null;

            try
            {
                string path =
                    GetSavePath(characterId);

                // Permanently dead character.

                if (File.Exists(path + DeathExtension))
                    return null;

                // Downed character left the session.

                if (File.Exists(path + DownedExtension))
                {
                    if (CanPurgeCharacter())
                    {
                        Debug.LogWarning(
                            "[Permadeath] Character left while downed: " +
                            characterId
                        );

                        DeleteCharacter(characterId);
                    }

                    return null;
                }

                CharacterData mainSave =
                    TryLoadFile(
                        path,
                        characterId,
                        database,
                        true
                    );

                CharacterData backupSave =
                    TryLoadFile(
                        path + ".bak",
                        characterId,
                        database,
                        true
                    );

                // Death flags cannot be bypassed
                // by loading an older backup.

                if ((mainSave != null &&
                     mainSave.isPermanentlyDead) ||
                    (backupSave != null &&
                     backupSave.isPermanentlyDead))
                {
                    if (CanPurgeCharacter())
                        DeleteCharacter(characterId);

                    return null;
                }

                CharacterData character =
                    mainSave ?? backupSave;

                if (character == null)
                    return null;

                if (!ValidateCharacterSave(
                    character,
                    database))
                    return null;

                // Recover an interrupted expedition
                // instead of deleting a living character.

                bool interruptedDungeon =
                    File.Exists(path + DungeonExtension) ||
                    character.isInDungeon ||
                    (backupSave != null &&
                     backupSave.isInDungeon);

                if (interruptedDungeon)
                {
                    if (!CanPurgeCharacter())
                        return null;

                    return RecoverDungeonCharacter(
                        character,
                        database
                    );
                }

                if (mainSave == null)
                {
                    Debug.LogWarning(
                        "[CharacterSave] Character loaded " +
                        "from last valid backup."
                    );
                }

                if (File.Exists(path + DeathExtension) ||
                    File.Exists(path + DownedExtension) ||
                    File.Exists(path + DungeonExtension))
                    return null;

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

    // ==============================
    // RECOVER INTERRUPTED DUNGEON
    // ==============================

    private static CharacterData RecoverDungeonCharacter(
        CharacterData character,
        CharacterDatabase database)
    {
        lock (SaveLock)
        {
            if (!CanPurgeCharacter() ||
                !ValidateCharacterSave(character, database))
                return null;

            try
            {
                string path =
                    GetSavePath(character.characterId);

                if (File.Exists(path + DeathExtension) ||
                    File.Exists(path + DownedExtension))
                    return null;

                string marker =
                    path + DungeonExtension;

                // Restore missing expedition marker
                // before performing recovery.

                if (!File.Exists(marker))
                {
                    CreateMarker(marker, false);
                }

                CharacterData pendingSave =
                    CloneCharacter(character);

                if (pendingSave == null)
                    return null;

                pendingSave.isInDungeon = true;

                if (!FinalizeDungeonSave(
                    pendingSave,
                    database))
                {
                    Debug.LogError(
                        "[CharacterSave] Dungeon recovery failed. " +
                        "Existing saves retained where possible."
                    );

                    return null;
                }

                Debug.Log(
                    "[CharacterSave] Interrupted dungeon recovered: " +
                    pendingSave.characterName
                );

                return pendingSave;
            }
            catch (Exception exception)
            {
                Debug.LogError(
                    "[CharacterSave] Dungeon recovery failed: " +
                    exception.Message
                );

                return null;
            }
        }
    }

    // ==============================
    // OFFLINE VALIDATION
    // ==============================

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

            // Preserve permanent death information.

            if (preserveUnsafeFlags &&
                character.isPermanentlyDead)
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

            MigrateLegacyStats(character, json);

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

            if (database == null ||
                !database.HasValidItemDatabase() ||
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
                    DungeonExtension,
                    DownedExtension,
                    DeathExtension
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

                // Create permanent death tombstone
                // before deleting any save files.

                if (!File.Exists(path + DeathExtension))
                {
                    CreateMarker(
                        path + DeathExtension,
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
                    path + DungeonExtension
                );

                DeleteFileIfExists(
                    path + DownedExtension
                );

                // Never delete the permanent death marker.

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
