using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using Unity.Collections;

[RequireComponent(typeof(NetworkObject))]
public class RecipeBook : NetworkBehaviour
{
    [SerializeField]
    private CraftingDatabase database;

    public NetworkList<FixedString128Bytes>
        DiscoveredRecipes { get; private set; }

    public NetworkVariable<bool> IsInitialized =
        new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    public event Action OnRecipeBookChanged;

    private bool savePending;
    private float nextSaveAttempt;

    private RecipeBookSaveData savedData;

    public CraftingDatabase Database => database;

    private void Awake()
    {
        DiscoveredRecipes =
            new NetworkList<FixedString128Bytes>(
                null,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server
            );
    }

    public override void OnNetworkSpawn()
    {
        DiscoveredRecipes.OnListChanged +=
            HandleListChanged;

        if (!IsServer)
            return;

        if (database == null ||
            !database.IsDatabaseValid())
            return;

        if (!RecipeBookSaveSystem.TryLoad(
            out savedData))
        {
            Debug.LogError(
                "[RecipeBook] Cannot load recipe book!"
            );

            return;
        }

        DiscoveredRecipes.Clear();

        foreach (string id in savedData.discoveredRecipes)
        {
            if (database.GetRecipe(id) == null)
                continue;

            DiscoveredRecipes.Add(
                new FixedString128Bytes(id)
            );
        }

        IsInitialized.Value = true;
    }

    private void Update()
    {
        if (!IsServer ||
            !IsSpawned ||
            !savePending)
            return;

        if (Time.unscaledTime < nextSaveAttempt)
            return;

        nextSaveAttempt =
            Time.unscaledTime + 2f;

        SaveServerBook();
    }

    public override void OnNetworkDespawn()
    {
        DiscoveredRecipes.OnListChanged -=
            HandleListChanged;

        if (IsServer && savePending)
            SaveServerBook();
    }

    public bool IsDiscovered(string recipeId)
    {
        if (!IsSpawned ||
            !IsInitialized.Value ||
            !ItemDatabase.IsValidItemId(recipeId))
            return false;

        foreach (FixedString128Bytes id
                 in DiscoveredRecipes)
        {
            if (id.ToString() == recipeId)
                return true;
        }

        return false;
    }

    public bool Discover(
        CraftingRecipeData recipe)
    {
        if (!IsServer ||
            !IsSpawned ||
            !IsInitialized.Value ||
            recipe == null ||
            savedData == null ||
            database.GetRecipe(recipe.recipeId) != recipe)
            return false;

        if (IsDiscovered(recipe.recipeId))
            return true;

        if (!savedData.discoveredRecipes.Contains(
            recipe.recipeId))
        {
            savedData.discoveredRecipes.Add(
                recipe.recipeId
            );
        }

        DiscoveredRecipes.Add(
            new FixedString128Bytes(
                recipe.recipeId
            )
        );

        savePending = true;

        SaveServerBook();

        return true;
    }

    public List<CraftingRecipeData> GetDiscoveredRecipes()
    {
        List<CraftingRecipeData> result = new();

        if (!IsSpawned ||
            !IsInitialized.Value ||
            database == null)
            return result;

        foreach (FixedString128Bytes id
                 in DiscoveredRecipes)
        {
            CraftingRecipeData recipe =
                database.GetRecipe(id.ToString());

            if (recipe != null)
                result.Add(recipe);
        }

        result.Sort((a, b) =>
        {
            int tier = a.Tier.CompareTo(b.Tier);

            return tier != 0
                ? tier
                : string.CompareOrdinal(
                    a.resultItem.itemName,
                    b.resultItem.itemName
                );
        });

        return result;
    }

    private void SaveServerBook()
    {
        if (savedData == null)
            return;

        savePending =
            !RecipeBookSaveSystem.Save(savedData);
    }

    private void HandleListChanged(
        NetworkListEvent<FixedString128Bytes> change)
    {
        OnRecipeBookChanged?.Invoke();
    }
}