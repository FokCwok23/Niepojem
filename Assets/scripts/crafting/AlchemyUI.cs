using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TMPro;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class AlchemyUI : MonoBehaviour
{
    [Header("Main Panel")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Button closeButton;

    [Header("Recipe List")]
    [SerializeField] private Transform slotContainer;
    [SerializeField] private AlchemySlotUI slotPrefab;

    [Header("Selected Potion")]
    [SerializeField] private Image potionIcon;
    [SerializeField] private TMP_Text potionName;
    [SerializeField] private TMP_Text potionDescription;

    [Header("Ingredients")]
    [SerializeField] private Transform ingredientContainer;
    [SerializeField] private AlchemyIngredientUI ingredientPrefab;

    [Header("Quality")]
    [SerializeField] private Toggle highestQualityToggle;

    [Header("Quantity")]
    [SerializeField] private Button minusButton;
    [SerializeField] private Button plusButton;
    [SerializeField] private Button maxButton;
    [SerializeField] private TMP_Text quantityText;

    [Header("Result")]
    [SerializeField] private TMP_Text resultText;
    [SerializeField] private TMP_Text bonusText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button brewButton;

    [Header("Settings")]
    [SerializeField] private float refreshInterval = 0.15f;
    [SerializeField] private float requestTimeout = 5f;

    private AlchemyTable currentTable;
    private PlayerInventory playerInventory;
    private PlayerStats playerStats;

    private AlchemyRecipeData selectedRecipe;

    private readonly List<AlchemySlotUI> recipeSlots = new();
    private readonly List<AlchemyIngredientUI> ingredientSlots = new();

    private int quantity = 1;

    private bool isOpen;
    private bool requestPending;

    private float nextRefresh;
    private float requestDeadline;

    public bool IsOpen => isOpen;

    public AlchemyTable CurrentTable => currentTable;

    private bool HighestQualityFirst =>
        highestQualityToggle != null &&
        highestQualityToggle.isOn;

    private void Awake()
    {
        if (closeButton != null)
            closeButton.onClick.AddListener(Close);

        if (minusButton != null)
            minusButton.onClick.AddListener(DecreaseQuantity);

        if (plusButton != null)
            plusButton.onClick.AddListener(IncreaseQuantity);

        if (maxButton != null)
            maxButton.onClick.AddListener(SetMaxQuantity);

        if (brewButton != null)
            brewButton.onClick.AddListener(Brew);

        if (highestQualityToggle != null)
        {
            highestQualityToggle.onValueChanged.AddListener(
                OnQualityChanged
            );
        }

        if (panel != null)
            panel.SetActive(false);
    }

    private void Update()
    {
        if (!isOpen)
            return;

        if (!CanInteract() || EscapePressed())
        {
            Close();
            return;
        }

        if (requestPending &&
            Time.unscaledTime >= requestDeadline)
        {
            requestPending = false;

            SetStatus(
                "No response from server.",
                Color.yellow
            );

            Refresh();
        }

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh =
                Time.unscaledTime +
                Mathf.Max(0.05f, refreshInterval);

            Refresh();
        }
    }

    private bool EscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }

    public bool Open(AlchemyTable table)
    {
        if (table == null ||
            !table.IsSpawned ||
            !table.CanUse ||
            table.Database == null ||
            !table.Database.IsDatabaseValid())
            return false;

        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            !manager.IsClient)
            return false;

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            !player.IsOwner)
            return false;

        if (isOpen)
            Close();

        currentTable = table;

        playerInventory =
            player.GetComponent<PlayerInventory>();

        playerStats =
            player.GetComponent<PlayerStats>();

        if (!CanInteract())
        {
            Close();
            return false;
        }

        currentTable.OnBrewingCompleted +=
            OnBrewingCompleted;

        quantity = 1;
        requestPending = false;
        isOpen = true;

        if (panel != null)
            panel.SetActive(true);

        GenerateRecipeSlots();

        if (recipeSlots.Count > 0)
            SelectRecipe(recipeSlots[0].Recipe);

        SetStatus("", Color.white);

        Refresh();

        return true;
    }

    public void Close()
    {
        if (currentTable != null)
        {
            currentTable.OnBrewingCompleted -=
                OnBrewingCompleted;
        }

        isOpen = false;
        requestPending = false;

        currentTable = null;
        playerInventory = null;
        playerStats = null;
        selectedRecipe = null;

        quantity = 1;

        ClearRecipeSlots();
        ClearIngredientSlots();

        if (panel != null)
            panel.SetActive(false);
    }

    private bool CanInteract()
    {
        if (currentTable == null ||
            !currentTable.IsSpawned ||
            !currentTable.CanUse ||
            playerInventory == null ||
            !playerInventory.IsSpawned ||
            !playerInventory.IsOwner ||
            !playerInventory.IsInventoryLoaded.Value ||
            playerStats == null ||
            !playerStats.IsSpawned ||
            !playerStats.IsInitialized.Value ||
            !playerStats.IsAlive ||
            playerStats.CurrentHealth.Value <= 0)
            return false;

        return currentTable.IsInRange(
            playerInventory.transform
        );
    }

    private void GenerateRecipeSlots()
    {
        ClearRecipeSlots();

        if (currentTable == null ||
            slotContainer == null ||
            slotPrefab == null)
            return;

        List<AlchemyRecipeData> recipes =
            new List<AlchemyRecipeData>(
                currentTable.Database.Recipes
            );

        recipes.RemoveAll(
            recipe => recipe == null ||
                      !recipe.IsValidRecipe()
        );

        recipes.Sort(
            (a, b) => string.CompareOrdinal(
                a.resultItem.itemName,
                b.resultItem.itemName
            )
        );

        foreach (AlchemyRecipeData recipe in recipes)
        {
            AlchemySlotUI slot = Instantiate(
                slotPrefab,
                slotContainer
            );

            slot.Initialize(recipe, this);

            slot.gameObject.SetActive(true);

            recipeSlots.Add(slot);
        }
    }

    private void ClearRecipeSlots()
    {
        foreach (AlchemySlotUI slot in recipeSlots)
        {
            if (slot != null)
            {
                slot.gameObject.SetActive(false);
                Destroy(slot.gameObject);
            }
        }

        recipeSlots.Clear();
    }

    private void ClearIngredientSlots()
    {
        foreach (AlchemyIngredientUI slot in ingredientSlots)
        {
            if (slot != null)
            {
                slot.gameObject.SetActive(false);
                Destroy(slot.gameObject);
            }
        }

        ingredientSlots.Clear();
    }

    public void SelectRecipe(AlchemyRecipeData recipe)
    {
        if (!isOpen ||
            requestPending ||
            currentTable == null ||
            recipe == null ||
            !recipe.IsValidRecipe())
            return;

        if (currentTable.Database.GetRecipe(
            recipe.recipeId) != recipe)
            return;

        selectedRecipe = recipe;
        quantity = 1;

        foreach (AlchemySlotUI slot in recipeSlots)
        {
            slot.SetSelected(
                slot.Recipe == selectedRecipe
            );
        }

        ItemData result = recipe.resultItem;

        if (potionIcon != null)
        {
            potionIcon.sprite = result.icon;
            potionIcon.enabled = result.icon != null;
        }

        if (potionName != null)
            potionName.text = result.itemName;

        if (potionDescription != null)
            potionDescription.text = result.description;

        GenerateIngredientSlots();

        SetStatus("", Color.white);

        Refresh();
    }

    private void GenerateIngredientSlots()
    {
        ClearIngredientSlots();

        if (selectedRecipe == null ||
            ingredientPrefab == null ||
            ingredientContainer == null)
            return;

        foreach (AlchemyIngredient ingredient
                 in selectedRecipe.ingredients)
        {
            AlchemyIngredientUI slot = Instantiate(
                ingredientPrefab,
                ingredientContainer
            );

            slot.gameObject.SetActive(true);

            ingredientSlots.Add(slot);
        }
    }

    private InventorySlotNetworkData[] GetInventorySnapshot()
    {
        if (playerInventory == null)
            return new InventorySlotNetworkData[0];

        int capacity =
            playerInventory.GetSyncedCapacity();

        InventorySlotNetworkData[] snapshot =
            new InventorySlotNetworkData[capacity];

        for (int i = 0; i < capacity; i++)
        {
            snapshot[i] =
                playerInventory.GetSyncedSlot(i);
        }

        return snapshot;
    }

    private int GetAvailableMaterial(
        ItemData material,
        InventorySlotNetworkData[] slots)
    {
        if (material == null)
            return 0;

        long total = 0;

        foreach (InventorySlotNetworkData slot in slots)
        {
            if (slot.IsEmpty ||
                slot.ItemId.ToString() != material.itemId ||
                slot.Quality < 0 ||
                slot.Quality > 3)
                continue;

            total += slot.Amount;
        }

        return (int)System.Math.Min(
            total,
            int.MaxValue
        );
    }

    private int GetMaxQuantity()
    {
        return AlchemyProductionPlanner.GetMaxQuantity(
            selectedRecipe,
            GetInventorySnapshot()
        );
    }

    private void DecreaseQuantity()
    {
        if (requestPending)
            return;

        quantity = Mathf.Max(1, quantity - 1);

        Refresh();
    }

    private void IncreaseQuantity()
    {
        if (requestPending)
            return;

        int maximum = GetMaxQuantity();

        if (quantity < maximum)
            quantity++;

        Refresh();
    }

    private void SetMaxQuantity()
    {
        if (requestPending)
            return;

        quantity = Mathf.Max(
            1,
            GetMaxQuantity()
        );

        Refresh();
    }

    private void OnQualityChanged(bool value)
    {
        Refresh();
    }

    public void Refresh()
    {
        if (!isOpen ||
            selectedRecipe == null ||
            !CanInteract())
        {
            if (brewButton != null)
                brewButton.interactable = false;

            return;
        }

        CraftingStationLevel stationLevel =
            currentTable.CurrentLevel;

        InventorySlotNetworkData[] slots =
            GetInventorySnapshot();

        int maximum =
            AlchemyProductionPlanner.GetMaxQuantity(
                selectedRecipe,
                slots
            );

        quantity = Mathf.Clamp(
            quantity,
            1,
            Mathf.Max(1, maximum)
        );

        if (quantityText != null)
            quantityText.text = quantity.ToString();

        if (potionName != null)
        {
            potionName.text =
                selectedRecipe.resultItem.itemName +
                $" | Station Lv. {(int)stationLevel}";
        }

        for (int i = 0;
             i < ingredientSlots.Count &&
             i < selectedRecipe.ingredients.Count;
             i++)
        {
            AlchemyIngredient ingredient =
                selectedRecipe.ingredients[i];

            int available = GetAvailableMaterial(
                ingredient.material,
                slots
            );

            int required =
                ingredient.amount * quantity;

            ingredientSlots[i].Refresh(
                ingredient.material,
                available,
                required
            );
        }

        AlchemyResult planning =
            AlchemyProductionPlanner.TryPlan(
                selectedRecipe,
                slots,
                quantity,
                HighestQualityFirst,
                out int[] consumption,
                out int outputAmount,
                stationLevel
            );

        bool canBrew =
            planning == AlchemyResult.Success;

        int baseYield =
            CraftingStationBonuses.GetAlchemyRecipeYield(
                stationLevel,
                selectedRecipe.resultAmount
            );

        int baseAmount = baseYield * quantity;

        int qualityBonus =
            Mathf.Max(0, outputAmount - baseAmount);

        if (resultText != null)
        {
            resultText.text = canBrew
                ? outputAmount + " x " +
                  selectedRecipe.resultItem.itemName
                : AlchemyResultMessages.GetMessage(planning);

            resultText.color = canBrew
                ? new Color(0.55f, 0.9f, 0.55f)
                : new Color(0.95f, 0.35f, 0.35f);
        }

        if (bonusText != null)
        {
            string qualityBonusText = canBrew
                ? "+" + qualityBonus
                : "--";

            bonusText.text =
                $"Station Lv. {(int)stationLevel}\n" +
                $"Base production: {baseYield} per batch\n" +
                $"Quality bonus: {qualityBonusText}";
        }

        if (minusButton != null)
            minusButton.interactable =
                !requestPending && quantity > 1;

        if (plusButton != null)
            plusButton.interactable =
                !requestPending && quantity < maximum;

        if (maxButton != null)
            maxButton.interactable =
                !requestPending && maximum > 0;

        if (highestQualityToggle != null)
            highestQualityToggle.interactable =
                !requestPending;

        if (brewButton != null)
        {
            brewButton.interactable =
                canBrew &&
                !requestPending &&
                CanInteract();
        }
    }

    private void Brew()
    {
        if (!CanInteract() ||
            selectedRecipe == null ||
            requestPending)
            return;

        AlchemyResult planning =
            AlchemyProductionPlanner.TryPlan(
                selectedRecipe,
                GetInventorySnapshot(),
                quantity,
                HighestQualityFirst,
                out int[] consumption,
                out int outputAmount,
                currentTable.CurrentLevel
            );

        if (planning != AlchemyResult.Success)
        {
            SetStatus(
                AlchemyResultMessages.GetMessage(planning),
                Color.red
            );

            return;
        }

        requestPending = true;

        requestDeadline =
            Time.unscaledTime +
            Mathf.Max(1f, requestTimeout);

        SetStatus("Brewing...", Color.white);

        bool sent = currentTable.RequestBrew(
            selectedRecipe.recipeId,
            quantity,
            HighestQualityFirst
        );

        if (!sent)
        {
            requestPending = false;

            SetStatus(
                "Could not send request.",
                Color.red
            );
        }

        Refresh();
    }

    private void OnBrewingCompleted(
        AlchemyResult result,
        string itemId,
        int amount)
    {
        requestPending = false;

        if (!isOpen || currentTable == null)
            return;

        if (result == AlchemyResult.Success)
        {
            ItemData item =
                currentTable.Database.ItemDatabase.GetItem(
                    itemId
                );

            string itemName = item != null
                ? item.itemName
                : itemId;

            SetStatus(
                "Created " + amount + " x " + itemName,
                new Color(0.55f, 0.9f, 0.55f)
            );
        }
        else
        {
            SetStatus(
                AlchemyResultMessages.GetMessage(result),
                new Color(0.95f, 0.35f, 0.35f)
            );
        }

        Refresh();
    }

    private void SetStatus(
        string message,
        Color color)
    {
        if (statusText == null)
            return;

        statusText.text = message;
        statusText.color = color;
    }

    private void OnDisable()
    {
        Close();
    }

    private void OnDestroy()
    {
        if (currentTable != null)
        {
            currentTable.OnBrewingCompleted -=
                OnBrewingCompleted;
        }

        if (closeButton != null)
            closeButton.onClick.RemoveListener(Close);

        if (minusButton != null)
            minusButton.onClick.RemoveListener(DecreaseQuantity);

        if (plusButton != null)
            plusButton.onClick.RemoveListener(IncreaseQuantity);

        if (maxButton != null)
            maxButton.onClick.RemoveListener(SetMaxQuantity);

        if (brewButton != null)
            brewButton.onClick.RemoveListener(Brew);

        if (highestQualityToggle != null)
        {
            highestQualityToggle.onValueChanged.RemoveListener(
                OnQualityChanged
            );
        }
    }
}