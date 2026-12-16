using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TMPro;

public class EssenceForgeUI : MonoBehaviour
{
    [Header("Main Panel")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Button closeButton;

    [Header("Tabs")]
    [SerializeField] private Button forgeTab;
    [SerializeField] private Button recipeBookTab;
    [SerializeField] private GameObject forgePanel;
    [SerializeField] private GameObject recipeBookPanel;

    [Header("Available Essences")]
    [SerializeField] private Transform essenceContainer;
    [SerializeField] private ForgeEssenceSlotUI essencePrefab;

    [Header("Ingredient Slots")]
    [SerializeField] private Button[] ingredientButtons;
    [SerializeField] private Image[] ingredientIcons;
    [SerializeField] private TMP_Text[] ingredientTexts;

    [Header("Result")]
    [SerializeField] private Image resultIcon;
    [SerializeField] private TMP_Text resultName;
    [SerializeField] private TMP_Text totalQualityText;
    [SerializeField] private TMP_Text[] rarityChanceTexts;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button craftButton;

    [Header("Recipe Book")]
    [SerializeField] private TMP_Text recipeBookText;

    private readonly List<ForgeEssenceSlotUI>
        generatedSlots = new();

    private readonly int[] selectedIndices =
    {
        -1, -1, -1
    };

    private readonly InventorySlotNetworkData[]
        selectedSnapshots =
            new InventorySlotNetworkData[3];

    private EssenceForge forge;
    private PlayerInventory inventory;
    private PlayerStats stats;

    private bool isOpen;
    private bool refreshPending;
    private bool craftingPending;
    private float requestTimeout;

    public bool IsOpen => isOpen;

    private void Awake()
    {
        closeButton?.onClick.AddListener(Close);
        craftButton?.onClick.AddListener(Craft);

        forgeTab?.onClick.AddListener(ShowForge);
        recipeBookTab?.onClick.AddListener(ShowRecipeBook);

        if (ingredientButtons != null)
        {
            for (int i = 0;
                 i < ingredientButtons.Length && i < 3;
                 i++)
            {
                int index = i;

                if (ingredientButtons[i] != null)
                {
                    ingredientButtons[i].onClick.AddListener(
                        () => RemoveIngredient(index)
                    );
                }
            }
        }

        panel?.SetActive(false);
    }

    private void Update()
    {
        if (!isOpen)
            return;

        if (!CanInteract() ||
            Input.GetKeyDown(KeyCode.Escape))
        {
            Close();
            return;
        }

        if (craftingPending &&
            Time.unscaledTime >= requestTimeout)
        {
            craftingPending = false;
            SetStatus("Crafting response timed out.");
            RefreshSelection();
        }

        if (refreshPending)
        {
            refreshPending = false;

            ValidateSelection();
            GenerateEssenceSlots();
            RefreshSelection();
            RefreshRecipeBook();
        }
    }

    public void Open(EssenceForge target)
    {
        Close();

        NetworkManager manager =
            NetworkManager.Singleton;

        if (target == null ||
            !target.IsSpawned ||
            target.Database == null ||
            manager == null ||
            !manager.IsClient ||
            manager.LocalClient == null)
            return;

        NetworkObject player =
            manager.LocalClient.PlayerObject;

        if (player == null || !player.IsOwner)
            return;

        forge = target;

        inventory =
            player.GetComponent<PlayerInventory>();

        stats =
            player.GetComponent<PlayerStats>();

        if (!CanInteract())
        {
            Close();
            return;
        }

        isOpen = true;

        inventory.NetworkSlots.OnListChanged +=
            HandleInventoryChanged;

        forge.OnCraftingCompleted +=
            HandleCraftingCompleted;

        if (forge.RecipeBook != null)
        {
            forge.RecipeBook.OnRecipeBookChanged +=
                HandleRecipeBookChanged;
        }

        ClearSelection();

        panel?.SetActive(true);

        ShowForge();

        GenerateEssenceSlots();
        RefreshSelection();
        RefreshRecipeBook();

        SetStatus("");
    }

    public void Close()
    {
        isOpen = false;
        craftingPending = false;
        refreshPending = false;

        if (inventory != null)
        {
            inventory.NetworkSlots.OnListChanged -=
                HandleInventoryChanged;
        }

        if (forge != null)
        {
            forge.OnCraftingCompleted -=
                HandleCraftingCompleted;

            if (forge.RecipeBook != null)
            {
                forge.RecipeBook.OnRecipeBookChanged -=
                    HandleRecipeBookChanged;
            }
        }

        ClearSelection();
        ClearGeneratedSlots();

        panel?.SetActive(false);

        forge = null;
        inventory = null;
        stats = null;
    }

    private bool CanInteract()
    {
        return forge != null &&
            forge.IsSpawned &&
            inventory != null &&
            inventory.IsSpawned &&
            inventory.IsOwner &&
            inventory.IsInventoryLoaded.Value &&
            stats != null &&
            stats.IsInitialized.Value &&
            stats.CurrentHealth.Value > 0 &&
            forge.IsInRange(inventory.transform);
    }

    private void GenerateEssenceSlots()
    {
        ClearGeneratedSlots();

        if (!CanInteract() ||
            essenceContainer == null ||
            essencePrefab == null)
            return;

        for (int i = 0;
             i < inventory.GetSyncedCapacity();
             i++)
        {
            InventorySlotNetworkData slot =
                inventory.GetSyncedSlot(i);

            if (slot.IsEmpty)
                continue;

            EssenceData essence =
                forge.Database.ItemDatabase.GetItem(
                    slot.ItemId.ToString()
                ) as EssenceData;

            if (essence == null)
                continue;

            ForgeEssenceSlotUI ui = Instantiate(
                essencePrefab,
                essenceContainer
            );

            ui.Initialize(
                this,
                i,
                essence,
                slot
            );

            generatedSlots.Add(ui);
        }
    }

    private void ClearGeneratedSlots()
    {
        foreach (ForgeEssenceSlotUI slot in generatedSlots)
        {
            if (slot == null)
                continue;

            slot.gameObject.SetActive(false);
            Destroy(slot.gameObject);
        }

        generatedSlots.Clear();
    }

    public void SelectEssence(int index)
    {
        if (!CanInteract() ||
            craftingPending ||
            index < 0 ||
            index >= inventory.GetSyncedCapacity())
            return;

        InventorySlotNetworkData slot =
            inventory.GetSyncedSlot(index);

        if (slot.IsEmpty)
            return;

        EssenceData essence =
            forge.Database.ItemDatabase.GetItem(
                slot.ItemId.ToString()
            ) as EssenceData;

        if (essence == null)
            return;

        for (int i = 0; i < 3; i++)
        {
            if (selectedIndices[i] < 0)
                continue;

            if (selectedSnapshots[i].ItemId.Equals(
                slot.ItemId))
            {
                SetStatus("Use three different essences.");
                return;
            }

            EssenceData existing =
                forge.Database.ItemDatabase.GetItem(
                    selectedSnapshots[i].ItemId.ToString()
                ) as EssenceData;

            if (existing == null ||
                existing.tier != essence.tier)
            {
                SetStatus("Essences must have the same tier.");
                return;
            }
        }

        for (int i = 0; i < 3; i++)
        {
            if (selectedIndices[i] >= 0)
                continue;

            selectedIndices[i] = index;
            selectedSnapshots[i] = slot;

            SetStatus("");
            RefreshSelection();
            return;
        }

        SetStatus("Remove an ingredient first.");
    }

    private void RemoveIngredient(int index)
    {
        if (craftingPending ||
            index < 0 || index >= 3)
            return;

        selectedIndices[index] = -1;
        selectedSnapshots[index] = default;

        RefreshSelection();
    }

    private void ClearSelection()
    {
        for (int i = 0; i < 3; i++)
        {
            selectedIndices[i] = -1;
            selectedSnapshots[i] = default;
        }
    }

    private void ValidateSelection()
    {
        for (int i = 0; i < 3; i++)
        {
            int index = selectedIndices[i];

            if (index < 0)
                continue;

            if (index >= inventory.GetSyncedCapacity() ||
                !inventory.GetSyncedSlot(index).Equals(
                    selectedSnapshots[i]))
            {
                selectedIndices[i] = -1;
                selectedSnapshots[i] = default;
            }
        }
    }

    private void RefreshSelection()
    {
        if (!CanInteract())
            return;

        EssenceData[] ingredients =
            new EssenceData[3];

        int totalQuality = 0;
        bool complete = true;

        for (int i = 0; i < 3; i++)
        {
            bool occupied = selectedIndices[i] >= 0;

            if (occupied)
            {
                ingredients[i] =
                    forge.Database.ItemDatabase.GetItem(
                        selectedSnapshots[i].ItemId.ToString()
                    ) as EssenceData;
            }

            bool valid =
                occupied && ingredients[i] != null;

            if (!valid)
                complete = false;
            else
                totalQuality += selectedSnapshots[i].Quality;

            if (ingredientIcons != null &&
                i < ingredientIcons.Length &&
                ingredientIcons[i] != null)
            {
                ingredientIcons[i].sprite =
                    valid ? ingredients[i].icon : null;

                ingredientIcons[i].enabled =
                    valid && ingredients[i].icon != null;
            }

            if (ingredientTexts != null &&
                i < ingredientTexts.Length &&
                ingredientTexts[i] != null)
            {
                ingredientTexts[i].text = valid
                    ? ingredients[i].itemName +
                      " +" + selectedSnapshots[i].Quality
                    : "Empty";
            }
        }

        if (totalQualityText != null)
        {
            totalQualityText.text =
                "Total Quality: " + totalQuality + " / 9";
        }

        bool validCombination =
            complete &&
            EssenceCombinationValidator.IsValid(
                ingredients[0],
                ingredients[1],
                ingredients[2]
            );

        CraftingRecipeData recipe = validCombination
            ? forge.Database.FindRecipe(
                ingredients[0],
                ingredients[1],
                ingredients[2]
            )
            : null;

        bool discovered =
            recipe != null &&
            forge.RecipeBook != null &&
            forge.RecipeBook.IsDiscovered(recipe.recipeId);

        if (resultIcon != null)
        {
            resultIcon.sprite =
                discovered ? recipe.resultItem.icon : null;

            resultIcon.enabled =
                discovered && recipe.resultItem.icon != null;
        }

        if (resultName != null)
        {
            resultName.text = discovered
                ? recipe.resultItem.itemName
                : "?";
        }

        float[] chances = validCombination
            ? CraftingRarityCalculator.GetChances(
                totalQuality
            )
            : null;

        string[] names =
        {
            "Common",
            "Uncommon",
            "Rare",
            "Epic",
            "Legendary"
        };

        if (rarityChanceTexts != null)
        {
            for (int i = 0;
                 i < rarityChanceTexts.Length && i < 5;
                 i++)
            {
                if (rarityChanceTexts[i] == null)
                    continue;

                rarityChanceTexts[i].text =
                    names[i] + ": " +
                    (chances != null
                        ? chances[i].ToString("0.##") + "%"
                        : "--");
            }
        }

        if (craftButton != null)
        {
            craftButton.interactable =
                validCombination && !craftingPending;
        }
    }

    private void Craft()
    {
        if (!CanInteract() || craftingPending)
            return;

        ValidateSelection();

        for (int i = 0; i < 3; i++)
        {
            if (selectedIndices[i] < 0)
            {
                RefreshSelection();
                return;
            }
        }

        craftingPending = true;
        requestTimeout = Time.unscaledTime + 5f;

        SetStatus("Crafting...");

        if (!forge.RequestCraft(
            selectedIndices[0],
            selectedIndices[1],
            selectedIndices[2],
            selectedSnapshots[0],
            selectedSnapshots[1],
            selectedSnapshots[2]))
        {
            craftingPending = false;
            SetStatus("Crafting request failed.");
        }

        RefreshSelection();
    }

    private void HandleCraftingCompleted(
        CraftingResult result,
        string itemId,
        ItemRarity rarity)
    {
        craftingPending = false;

        if (result == CraftingResult.Success)
        {
            ItemData item =
                forge.Database.ItemDatabase.GetItem(itemId);

            SetStatus(
                "Created: " + rarity + " " +
                (item != null ? item.itemName : itemId)
            );

            ClearSelection();
        }
        else
        {
            SetStatus(
                CraftingResultMessages.GetMessage(result)
            );
        }

        refreshPending = true;
    }

    private void ShowForge()
    {
        forgePanel?.SetActive(true);
        recipeBookPanel?.SetActive(false);
    }

    private void ShowRecipeBook()
    {
        forgePanel?.SetActive(false);
        recipeBookPanel?.SetActive(true);

        RefreshRecipeBook();
    }

    private void RefreshRecipeBook()
    {
        if (recipeBookText == null ||
            forge == null ||
            forge.RecipeBook == null)
            return;

        var recipes =
            forge.RecipeBook.GetDiscoveredRecipes();

        System.Text.StringBuilder builder = new();

        builder.AppendLine(
            "Discovered: " + recipes.Count +
            " / " + forge.Database.Recipes.Count
        );

        builder.AppendLine();

        foreach (CraftingRecipeData recipe in recipes)
        {
            builder.AppendLine(
                recipe.resultItem.itemName +
                " [T" + (int)recipe.Tier + "]"
            );

            builder.AppendLine(
                recipe.firstEssence.itemName + " > " +
                recipe.secondEssence.itemName + " > " +
                recipe.thirdEssence.itemName
            );

            builder.AppendLine();
        }

        recipeBookText.text = builder.ToString();
    }

    private void SetStatus(string message)
    {
        if (statusText != null)
            statusText.text = message;
    }

    private void HandleInventoryChanged(
        NetworkListEvent<InventorySlotNetworkData> change)
    {
        refreshPending = true;
    }

    private void HandleRecipeBookChanged()
    {
        refreshPending = true;
    }

    private void OnDestroy()
    {
        Close();
    }
}