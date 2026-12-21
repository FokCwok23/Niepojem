using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TMPro;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class HUBConstructionUI : MonoBehaviour
{
    [Header("Database")]
    [SerializeField] private HUBStructureDatabase database;

    [Header("Panel")]
    [SerializeField] private GameObject panel;

    [Header("Texts")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text currentLevelText;
    [SerializeField] private TMP_Text nextLevelText;
    [SerializeField] private TMP_Text blueprintText;
    [SerializeField] private TMP_Text materialsText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text actionText;

    [Header("Previews")]
    [SerializeField] private Image currentPreview;
    [SerializeField] private Image nextPreview;

    [Header("Buttons")]
    [SerializeField] private Button actionButton;
    [SerializeField] private Button closeButton;

    [Header("Debug")]
    [SerializeField] private bool debugLogs = true;

    private HUBStructure selectedStructure;
    private ConstructionRecipeData currentRecipe;
    private Dictionary<string, int> currentCosts;

    private string feedback = "";
    private float nextRefresh;

    public bool IsOpen =>
        panel != null && panel.activeSelf;

    private void Awake()
    {
        if (panel != null)
            panel.SetActive(false);

        if (actionButton != null)
            actionButton.onClick.AddListener(PerformConstruction);

        if (closeButton != null)
            closeButton.onClick.AddListener(Close);
    }

    private void OnDestroy()
    {
        if (actionButton != null)
            actionButton.onClick.RemoveListener(
                PerformConstruction
            );

        if (closeButton != null)
            closeButton.onClick.RemoveListener(Close);
    }

    private void Update()
    {
        NetworkObject player = GetLocalPlayer();

        if (player == null)
        {
            if (IsOpen)
                Close();

            return;
        }

        if (ConstructionKeyPressed())
        {
            if (IsOpen)
                Close();
            else
                TryOpen(player);

            return;
        }

        if (!IsOpen)
            return;

        if (EscapePressed() ||
            selectedStructure == null ||
            !selectedStructure.IsInRange(player.transform))
        {
            Close();
            return;
        }

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + 0.2f;
            Refresh();
        }
    }

    private NetworkObject GetLocalPlayer()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsClient ||
            !manager.IsListening ||
            manager.ShutdownInProgress)
            return null;

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null ||
            !player.IsOwner ||
            !player.IsSpawned)
            return null;

        return player;
    }

    private void TryOpen(NetworkObject player)
    {
        if (panel == null || database == null)
        {
            Debug.LogError(
                "[ConstructionUI] Missing panel or database."
            );

            return;
        }

        HUBStructure[] structures =
            FindObjectsByType<HUBStructure>(
                FindObjectsSortMode.None
            );

        HUBStructure nearest = null;
        float nearestDistance = float.MaxValue;

        foreach (HUBStructure structure in structures)
        {
            if (structure.State == null ||
                !structure.State.IsSpawned ||
                !structure.IsConfigurationValid())
                continue;

            if (!structure.IsInRange(player.transform))
                continue;

            float distance = Vector2.Distance(
                player.transform.position,
                structure.InteractionPoint.position
            );

            if (distance < nearestDistance)
            {
                nearest = structure;
                nearestDistance = distance;
            }
        }

        if (nearest == null)
        {
            if (debugLogs)
                Debug.Log("[ConstructionUI] No structure in range.");

            return;
        }

        selectedStructure = nearest;
        feedback = "";

        panel.SetActive(true);

        Refresh();
    }

    public void Close()
    {
        if (panel != null)
            panel.SetActive(false);

        selectedStructure = null;
        currentRecipe = null;
        currentCosts = null;
        feedback = "";
    }

    private void Refresh()
    {
        if (selectedStructure == null)
            return;

        HUBStructure structure = selectedStructure;

        NetworkObject player = GetLocalPlayer();

        PlayerInventory inventory = player != null
            ? player.GetComponent<PlayerInventory>()
            : null;

        SetText(titleText, structure.DisplayName);

        SetText(
            currentLevelText,
            structure.IsBuilt
                ? $"Level {(int)structure.Level}"
                : "Ruins"
        );

        SetText(
            blueprintText,
            structure.BlueprintUnlocked
                ? "Blueprint: Unlocked"
                : "Blueprint: Locked"
        );

        SetPreview(
            currentPreview,
            structure.Data.GetPreviewIcon(
                structure.VisualLevel
            )
        );

        currentRecipe = null;
        currentCosts = null;

        bool hasRecipe =
            HUBConstructionService.TryGetCosts(
                database,
                structure,
                out currentRecipe,
                out currentCosts,
                out string error
            );

        if (actionButton != null)
            actionButton.interactable = false;

        if (!hasRecipe)
        {
            bool maxLevel =
                structure.IsBuilt &&
                (int)structure.Level >= structure.Data.MaxLevel;

            SetText(
                nextLevelText,
                maxLevel ? "Maximum level" : "Unavailable"
            );

            SetText(materialsText, "");

            SetText(
                actionText,
                maxLevel ? "MAXIMUM LEVEL" : "UNAVAILABLE"
            );

            SetPreview(nextPreview, null);

            SetStatus(error);

            return;
        }

        SetText(
            nextLevelText,
            $"Level {(int)currentRecipe.TargetLevel}"
        );

        SetPreview(
            nextPreview,
            structure.Data.GetPreviewIcon(
                currentRecipe.TargetLevel
            )
        );

        StringBuilder builder = new StringBuilder();

        bool enoughMaterials =
            inventory != null &&
            inventory.IsInventoryLoaded.Value;

        foreach (ConstructionIngredient ingredient
                 in currentRecipe.Ingredients)
        {
            string itemId = ingredient.material.itemId;

            int required = currentCosts[itemId];

            int owned = inventory != null
                ? inventory.GetConstructionMaterialAmount(
                    itemId
                )
                : 0;

            bool enough = owned >= required;

            if (!enough)
                enoughMaterials = false;

            string color = enough
                ? "#70E080"
                : "#FF7070";

            builder.AppendLine(
                $"{ingredient.material.itemName}: " +
                $"<color={color}>{owned} / {required}</color>"
            );
        }

        SetText(materialsText, builder.ToString());

        SetText(
            actionText,
            structure.IsBuilt
                ? $"UPGRADE TO LEVEL {(int)currentRecipe.TargetLevel}"
                : "BUILD - LEVEL 0"
        );

        NetworkManager manager = NetworkManager.Singleton;

        bool isHost =
            manager != null && manager.IsHost;

        bool canConstruct =
            structure.IsBuilt
                ? structure.CanUpgrade
                : structure.CanRestore;

        string reason = "";

        if (!isHost)
            reason = "Only the host can construct.";
        else if (!structure.BlueprintUnlocked)
            reason = "Blueprint required.";
        else if (inventory == null ||
                 !inventory.CanModifyInventory)
            reason = "Inventory unavailable.";
        else if (!enoughMaterials)
            reason = "Not enough materials.";
        else if (!canConstruct)
            reason = "Construction unavailable.";

        if (actionButton != null)
        {
            actionButton.interactable =
                string.IsNullOrEmpty(reason);
        }

        SetStatus(
            string.IsNullOrEmpty(reason)
                ? "Ready"
                : reason
        );
    }

    private void PerformConstruction()
    {
        if (!IsOpen ||
            selectedStructure == null ||
            currentRecipe == null)
            return;

        HUBConstructionService.TryConstruct(
            database,
            selectedStructure,
            currentRecipe,
            currentCosts,
            out feedback
        );

        Refresh();
    }

    private void SetStatus(string status)
    {
        string combined = string.IsNullOrEmpty(feedback)
            ? status
            : feedback + "\n" + status;

        SetText(statusText, combined);
    }

    private void SetText(TMP_Text target, string value)
    {
        if (target != null)
            target.text = value;
    }

    private void SetPreview(Image image, Sprite sprite)
    {
        if (image == null)
            return;

        image.sprite = sprite;
        image.enabled = sprite != null;
        image.preserveAspect = true;
    }

    private bool ConstructionKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
            return false;

        return keyboard.wKey.wasPressedThisFrame &&
               (keyboard.leftShiftKey.isPressed ||
                keyboard.rightShiftKey.isPressed);
#else
        return Input.GetKeyDown(KeyCode.W) &&
               (Input.GetKey(KeyCode.LeftShift) ||
                Input.GetKey(KeyCode.RightShift));
#endif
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
}