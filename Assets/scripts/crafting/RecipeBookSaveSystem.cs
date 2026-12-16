using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

public static class RecipeBookSaveSystem
{
    private static readonly object SaveLock = new();

    public static string SavePath =>
        Path.Combine(
            Application.persistentDataPath,
            "HUB",
            "recipe_book.json"
        );

    public static bool TryLoad(
        out RecipeBookSaveData data)
    {
        lock (SaveLock)
        {
            data = null;

            if (!File.Exists(SavePath))
            {
                data = new RecipeBookSaveData();
                return true;
            }

            try
            {
                FileInfo info = new FileInfo(SavePath);

                if (info.Length > 1024 * 1024)
                    return false;

                string json =
                    File.ReadAllText(SavePath);

                RecipeBookSaveData loaded =
                    JsonUtility.FromJson<RecipeBookSaveData>(
                        json
                    );

                if (!IsValid(loaded))
                    return false;

                data = loaded;
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return false;
            }
        }
    }

    public static bool Save(
        RecipeBookSaveData data)
    {
        if (!IsValid(data))
            return false;

        lock (SaveLock)
        {
            string temporaryPath = SavePath + ".tmp";

            try
            {
                Directory.CreateDirectory(
                    Path.GetDirectoryName(SavePath)
                );

                string json =
                    JsonUtility.ToJson(data, true);

                File.WriteAllText(
                    temporaryPath,
                    json
                );

                if (File.Exists(SavePath))
                {
                    File.Replace(
                        temporaryPath,
                        SavePath,
                        SavePath + ".bak"
                    );
                }
                else
                {
                    File.Move(
                        temporaryPath,
                        SavePath
                    );
                }

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return false;
            }
        }
    }

    public static bool IsValid(
        RecipeBookSaveData data)
    {
        if (data == null ||
            data.saveVersion != 1 ||
            data.discoveredRecipes == null ||
            data.discoveredRecipes.Count > 10000)
            return false;

        HashSet<string> ids =
            new(StringComparer.Ordinal);

        foreach (string id in data.discoveredRecipes)
        {
            if (!ItemDatabase.IsValidItemId(id) ||
                !ids.Add(id))
                return false;
        }

        return true;
    }
}