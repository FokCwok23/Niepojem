using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public class HUBConstructionRecipeGenerator : EditorWindow
{
    private const string RootPath =
        "Assets/ScriptableObjects/HUB";

    private const string RecipePath =
        RootPath + "/Recipes";

    private const string DatabasePath =
        RootPath + "/Databases";

    private ItemDatabase itemDatabase;

    private HUBStructureData[] structures =
        new HUBStructureData[5];

    private ItemData[] materials =
        new ItemData[16];

    private Vector2 scrollPosition;

    private readonly string[] stationNames =
    {
        "Essence Extractor",
        "Essence Forge",
        "Alchemy Table",
        "Upgrade Station",
        "Construction Table"
    };

    private readonly string[] materialNames =
    {
        "Ore",
        "Wood",
        "Plant",
        "Trophy"
    };

    private readonly int[,] amounts =
    {
        { 20, 30, 10, 10 },
        { 40, 50, 20, 20 },
        { 60, 75, 30, 30 },
        { 100, 120, 50, 50 }
    };

    [MenuItem("Tools/HUB/Generate Construction Recipes")]
    public static void OpenWindow()
    {
        HUBConstructionRecipeGenerator window =
            GetWindow<HUBConstructionRecipeGenerator>();

        window.titleContent =
            new GUIContent("HUB Recipes");

        window.minSize = new Vector2(420f, 550f);
    }

    private void OnGUI()
    {
        scrollPosition =
            EditorGUILayout.BeginScrollView(scrollPosition);

        EditorGUILayout.LabelField(
            "HUB Construction Generator",
            EditorStyles.boldLabel
        );

        EditorGUILayout.HelpBox(
            "Generates restoration and upgrade recipes " +
            "for all five HUB stations. Existing recipes " +
            "are preserved.",
            MessageType.Info
        );

        itemDatabase = (ItemDatabase)
            EditorGUILayout.ObjectField(
                "Item Database",
                itemDatabase,
                typeof(ItemDatabase),
                false
            );

        EditorGUILayout.Space(10);

        if (GUILayout.Button("Auto Find Structures"))
        {
            AutoFindStructures();
        }

        EditorGUILayout.LabelField(
            "Structures",
            EditorStyles.boldLabel
        );

        for (int i = 0; i < structures.Length; i++)
        {
            structures[i] = (HUBStructureData)
                EditorGUILayout.ObjectField(
                    stationNames[i],
                    structures[i],
                    typeof(HUBStructureData),
                    false
                );
        }

        EditorGUILayout.Space(10);

        for (int tier = 0; tier < 4; tier++)
        {
            EditorGUILayout.LabelField(
                $"Tier {tier + 1} Materials",
                EditorStyles.boldLabel
            );

            for (int category = 0; category < 4; category++)
            {
                int index = tier * 4 + category;

                materials[index] = (ItemData)
                    EditorGUILayout.ObjectField(
                        materialNames[category],
                        materials[index],
                        typeof(ItemData),
                        false
                    );
            }

            EditorGUILayout.Space(8);
        }

        if (GUILayout.Button(
            "Generate Recipes And Database",
            GUILayout.Height(40)))
        {
            Generate();
        }

        EditorGUILayout.EndScrollView();
    }

    private void AutoFindStructures()
    {
        string[] guids =
            AssetDatabase.FindAssets("t:HUBStructureData");

        foreach (string guid in guids)
        {
            string path =
                AssetDatabase.GUIDToAssetPath(guid);

            HUBStructureData structure =
                AssetDatabase.LoadAssetAtPath<
                    HUBStructureData
                >(path);

            if (structure == null ||
                !structure.IsCraftingStation)
                continue;

            int index = (int)structure.StationType;

            if (index >= 0 &&
                index < structures.Length)
            {
                structures[index] = structure;
            }
        }
    }

    private bool ValidateInput()
    {
        if (itemDatabase == null ||
            !itemDatabase.IsDatabaseValid())
        {
            Debug.LogError("Invalid ItemDatabase.");
            return false;
        }

        HashSet<string> structureIds =
            new HashSet<string>();

        for (int i = 0; i < structures.Length; i++)
        {
            HUBStructureData structure = structures[i];

            if (structure == null ||
                !structure.IsValid() ||
                !structure.IsCraftingStation ||
                (int)structure.StationType != i ||
                !structureIds.Add(structure.StructureId))
            {
                Debug.LogError(
                    $"Invalid structure: {stationNames[i]}"
                );

                return false;
            }
        }

        HashSet<string> materialIds =
            new HashSet<string>();

        for (int i = 0; i < materials.Length; i++)
        {
            ItemData material = materials[i];

            if (material == null ||
                itemDatabase.GetItem(material.itemId) !=
                material ||
                !materialIds.Add(material.itemId))
            {
                Debug.LogError(
                    $"Invalid or duplicate material " +
                    $"at index {i}."
                );

                return false;
            }
        }

        return true;
    }

    private void Generate()
    {
        if (!ValidateInput())
            return;

        EnsureFolder(RecipePath);
        EnsureFolder(DatabasePath);

        List<ConstructionRecipeData> generatedRecipes =
            new List<ConstructionRecipeData>();

        foreach (HUBStructureData structure in structures)
        {
            for (int operation = 0;
                 operation <= structure.MaxLevel;
                 operation++)
            {
                ConstructionRecipeData recipe =
                    CreateRecipe(structure, operation);

                if (recipe == null)
                {
                    Debug.LogError(
                        "Recipe generation interrupted."
                    );

                    return;
                }

                generatedRecipes.Add(recipe);
            }
        }

        HUBStructureDatabase database =
            CreateDatabase(generatedRecipes);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        if (database.Validate(out string error))
        {
            Debug.Log(
                $"[HUB Generator] Completed. " +
                $"{generatedRecipes.Count} recipes."
            );
        }
        else
        {
            Debug.LogError(
                $"[HUB Generator] Database invalid: {error}"
            );
        }

        Selection.activeObject = database;
        EditorGUIUtility.PingObject(database);
    }

    private ConstructionRecipeData CreateRecipe(
        HUBStructureData structure,
        int operation)
    {
        bool restoration = operation == 0;

        string recipeId = restoration
            ? $"restore_{structure.StructureId}"
            : $"upgrade_{structure.StructureId}_{operation}";

        string path =
            $"{RecipePath}/{recipeId}.asset";

        // Reuse manually created recipes too.
        string[] existingGuids =
            AssetDatabase.FindAssets(
                "t:ConstructionRecipeData"
            );

        ConstructionRecipeData existing = null;

        foreach (string guid in existingGuids)
        {
            ConstructionRecipeData candidate =
                AssetDatabase.LoadAssetAtPath<
                    ConstructionRecipeData
                >(
                    AssetDatabase.GUIDToAssetPath(guid)
                );

            if (candidate == null ||
                candidate.Structure != structure ||
                (int)candidate.RequiredLevel !=
                operation - 1)
                continue;

            if (existing != null)
            {
                Debug.LogError(
                    $"Duplicate recipes for {recipeId}."
                );

                return null;
            }

            existing = candidate;
        }

        if (existing != null)
            return existing;

        if (AssetDatabase.LoadMainAssetAtPath(path) != null)
        {
            Debug.LogError($"Asset already exists: {path}");
            return null;
        }

        ConstructionRecipeData recipe =
            CreateInstance<ConstructionRecipeData>();

        SerializedObject serialized =
            new SerializedObject(recipe);

        serialized.FindProperty("recipeId").stringValue =
            recipeId;

        serialized.FindProperty("structure")
            .objectReferenceValue = structure;

        serialized.FindProperty("operation").intValue =
            restoration
                ? (int)ConstructionOperationType.Restoration
                : (int)ConstructionOperationType.Upgrade;

        serialized.FindProperty("requiredLevel").intValue =
            operation - 1;

        serialized.FindProperty("targetLevel").intValue =
            operation;

        SerializedProperty ingredients =
            serialized.FindProperty("ingredients");

        ingredients.arraySize = 4;

        for (int category = 0; category < 4; category++)
        {
            SerializedProperty ingredient =
                ingredients.GetArrayElementAtIndex(category);

            ingredient.FindPropertyRelative("material")
                .objectReferenceValue =
                materials[operation * 4 + category];

            ingredient.FindPropertyRelative("amount")
                .intValue =
                amounts[operation, category];
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();

        if (!recipe.Validate(out string error))
        {
            Debug.LogError($"{recipeId}: {error}");

            DestroyImmediate(recipe);

            return null;
        }

        AssetDatabase.CreateAsset(recipe, path);

        return recipe;
    }

    private HUBStructureDatabase CreateDatabase(
        List<ConstructionRecipeData> generatedRecipes)
    {
        string path =
            DatabasePath + "/HUBStructureDatabase.asset";

        HUBStructureDatabase database =
            AssetDatabase.LoadAssetAtPath<
                HUBStructureDatabase
            >(path);

        if (database == null)
        {
            database =
                CreateInstance<HUBStructureDatabase>();

            AssetDatabase.CreateAsset(database, path);
        }

        Undo.RecordObject(database, "Generate HUB Database");

        SerializedObject serialized =
            new SerializedObject(database);

        serialized.FindProperty("itemDatabase")
            .objectReferenceValue = itemDatabase;

        SerializedProperty structureList =
            serialized.FindProperty("structures");

        structureList.arraySize = structures.Length;

        for (int i = 0; i < structures.Length; i++)
        {
            structureList.GetArrayElementAtIndex(i)
                .objectReferenceValue = structures[i];
        }

        SerializedProperty recipeList =
            serialized.FindProperty("recipes");

        recipeList.arraySize = generatedRecipes.Count;

        for (int i = 0; i < generatedRecipes.Count; i++)
        {
            recipeList.GetArrayElementAtIndex(i)
                .objectReferenceValue = generatedRecipes[i];
        }

        serialized.ApplyModifiedProperties();

        EditorUtility.SetDirty(database);

        return database;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        string parent =
            System.IO.Path.GetDirectoryName(path)
                .Replace("\\", "/");

        string folder =
            System.IO.Path.GetFileName(path);

        EnsureFolder(parent);

        AssetDatabase.CreateFolder(parent, folder);
    }
}