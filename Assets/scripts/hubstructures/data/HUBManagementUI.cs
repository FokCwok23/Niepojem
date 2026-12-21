using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TMPro;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class HUBManagementUI : MonoBehaviour
{
    [Header("Database")]
    [SerializeField] private HUBStructureDatabase database;

    [Header("References")]
    [SerializeField] private HUBConstructionUI constructionUI;

    [Header("Panel")]
    [SerializeField] private GameObject panel;
    [SerializeField] private Button closeButton;

    [Header("Station List")]
    [SerializeField] private RectTransform listContent;
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private Button stationItemPrefab;

    [Header("Header")]
    [SerializeField] private TMP_Text tableInfoText;
    [SerializeField] private TMP_Text discountText;

    [Header("Station Details")]
    [SerializeField] private TMP_Text stationTitleText;
    [SerializeField] private TMP_Text stationInfoText;
    [SerializeField] private TMP_Text nextLevelText;
    [SerializeField] private TMP_Text materialsText;
    [SerializeField] private TMP_Text statusText;

    [Header("List Colors")]
    [SerializeField] private Color normalColor =
        new Color32(32, 36, 31, 255);

    [SerializeField] private Color selectedColor =
        new Color32(57, 68, 49, 255);

    [Header("Debug")]
    [SerializeField] private bool debugLogs = true;

    private HUBStructure activeTable;
    private HUBStructure selectedStructure;

    private float nextRefresh;

    private bool cursorCaptured;
    private bool previousCursorVisible;
    private CursorLockMode previousCursorLock;

    private readonly List<StationRow> rows =
        new List<StationRow>();

    private class StationRow
    {
        public HUBStructure structure;
        public Button button;
        public TMP_Text text;
    }

    public bool IsOpen =>
        panel != null && panel.activeSelf;

    // ==============================
    // INITIALIZATION
    // ==============================

    private void Awake()
    {
        if (panel != null)
            panel.SetActive(false);

        if (constructionUI == null)
        {
            constructionUI =
                FindFirstObjectByType<HUBConstructionUI>(
                    FindObjectsInactive.Include
                );
        }

        if (closeButton != null)
        {
            closeButton.onClick.AddListener(Close);
        }
    }

    private void OnDisable()
    {
        Close();
    }

    private void OnDestroy()
    {
        if (closeButton != null)
            closeButton.onClick.RemoveListener(Close);
    }

    // ==============================
    // INPUT
    // ==============================

    private void Update()
    {
        NetworkObject player = GetLocalPlayer();

        if (player == null)
        {
            if (IsOpen)
                Close();

            return;
        }

        bool pressedW = WPressed();

        if (IsOpen)
        {
            if (EscapePressed() ||
                pressedW ||
                activeTable == null ||
                !activeTable.CanUse ||
                !activeTable.IsInRange(player.transform))
            {
                Close();
                return;
            }

            if (constructionUI != null &&
                constructionUI.IsOpen)
            {
                Close();
                return;
            }

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh =
                    Time.unscaledTime + 0.3f;

                Refresh();
            }

            return;
        }

        if (!pressedW || ShiftPressed())
            return;

        if (constructionUI != null &&
            constructionUI.IsOpen)
            return;

        TryOpen(player);
    }

    private NetworkObject GetLocalPlayer()
    {
        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsClient ||
            !manager.IsListening ||
            manager.ShutdownInProgress)
            return null;

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            !player.IsOwner)
            return null;

        return player;
    }

    private bool WPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null &&
               Keyboard.current.wKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.W);
#endif
    }

    private bool ShiftPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null &&
               (Keyboard.current.leftShiftKey.isPressed ||
                Keyboard.current.rightShiftKey.isPressed);
#else
        return Input.GetKey(KeyCode.LeftShift) ||
               Input.GetKey(KeyCode.RightShift);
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

    // ==============================
    // OPEN UI
    // ==============================

    private void TryOpen(NetworkObject player)
    {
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

        if (nearest == null ||
            nearest.Data.StationType !=
                CraftingStationType.ConstructionTable)
            return;

        if (!nearest.CanUse)
        {
            Log(
                "Construction Table unavailable: " +
                nearest.State.GetAccessResult()
            );

            return;
        }

        if (!ReferencesValid())
        {
            Debug.LogError(
                "[HUBManagement] Missing UI references."
            );

            return;
        }

        activeTable = nearest;
        selectedStructure = nearest;

        BuildStationList();

        transform.SetAsLastSibling();

        panel.SetActive(true);

        CaptureCursor();

        Canvas.ForceUpdateCanvases();

        if (scrollRect != null)
            scrollRect.verticalNormalizedPosition = 1f;

        Refresh();

        Log("Management UI opened.");
    }

    private bool ReferencesValid()
    {
        return database != null &&
               panel != null &&
               closeButton != null &&
               listContent != null &&
               stationItemPrefab != null &&
               tableInfoText != null &&
               discountText != null &&
               stationTitleText != null &&
               stationInfoText != null &&
               nextLevelText != null &&
               materialsText != null &&
               statusText != null;
    }

    // ==============================
    // CURSOR
    // ==============================

    private void CaptureCursor()
    {
        if (cursorCaptured)
            return;

        previousCursorVisible = Cursor.visible;
        previousCursorLock = Cursor.lockState;

        cursorCaptured = true;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void RestoreCursor()
    {
        if (!cursorCaptured)
            return;

        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;

        cursorCaptured = false;
    }

    // ==============================
    // CLOSE UI
    // ==============================

    public void Close()
    {
        if (panel != null)
            panel.SetActive(false);

        RestoreCursor();

        activeTable = null;
        selectedStructure = null;
    }

    // ==============================
    // STATION LIST
    // ==============================

    private void ClearStationList()
    {
        foreach (StationRow row in rows)
        {
            if (row.button == null)
                continue;

            row.button.gameObject.SetActive(false);

            Destroy(row.button.gameObject);
        }

        rows.Clear();
    }

    private void BuildStationList()
    {
        ClearStationList();

        HUBStructure[] structures =
            FindObjectsByType<HUBStructure>(
                FindObjectsSortMode.None
            );

        List<HUBStructure> available =
            new List<HUBStructure>();

        foreach (HUBStructure structure in structures)
        {
            if (structure.Data == null ||
                structure.State == null ||
                !structure.State.IsSpawned ||
                !structure.IsConfigurationValid())
                continue;

            if (structure.gameObject.scene !=
                activeTable.gameObject.scene)
                continue;

            available.Add(structure);
        }

        available.Sort((a, b) =>
            string.CompareOrdinal(
                a.DisplayName,
                b.DisplayName
            )
        );

        foreach (HUBStructure structure in available)
        {
            Button button = Instantiate(
                stationItemPrefab,
                listContent
            );

            button.gameObject.name =
                structure.StructureId;

            button.gameObject.SetActive(true);

            TMP_Text text =
                button.GetComponentInChildren<TMP_Text>(
                    true
                );

            if (text == null)
            {
                Debug.LogError(
                    "Station item prefab has no TMP_Text."
                );

                Destroy(button.gameObject);
                continue;
            }

            HUBStructure captured = structure;

            button.onClick.AddListener(() =>
            {
                SelectStation(captured);
            });

            rows.Add(new StationRow
            {
                structure = structure,
                button = button,
                text = text
            });
        }
    }

    private void SelectStation(HUBStructure structure)
    {
        if (structure == null)
            return;

        selectedStructure = structure;

        Refresh();

        Log(
            "Selected station: " +
            structure.StructureId
        );
    }

    // ==============================
    // REFRESH UI
    // ==============================

    private void Refresh()
    {
        if (activeTable == null ||
            selectedStructure == null)
            return;

        int tableLevel = (int)activeTable.Level;

        int discount = tableLevel switch
        {
            2 => 10,
            3 => 20,
            _ => 0
        };

        tableInfoText.text =
            $"Construction Table - Level {tableLevel}";

        discountText.text =
            $"Construction discount: {discount}%";

        foreach (StationRow row in rows)
        {
            if (row.structure == null ||
                row.button == null)
                continue;

            string level = row.structure.IsBuilt
                ? $"Level {(int)row.structure.Level}"
                : row.structure.BlueprintUnlocked
                    ? "Ruins"
                    : "Blueprint locked";

            row.text.text =
                $"{row.structure.DisplayName}\n" +
                $"<size=18><color=#B4A58C>{level}</color></size>";

            if (row.button.image != null)
            {
                row.button.image.color =
                    row.structure == selectedStructure
                        ? selectedColor
                        : normalColor;
            }
        }

        RefreshDetails();
    }

    // ==============================
    // SELECTED STATION DETAILS
    // ==============================

    private void RefreshDetails()
    {
        HUBStructure structure = selectedStructure;

        stationTitleText.text = structure.DisplayName;

        string currentLevel = structure.IsBuilt
            ? $"{(int)structure.Level} / {structure.Data.MaxLevel}"
            : "Ruins";

        string blueprint = structure.BlueprintUnlocked
            ? "<color=#8DBD79>Unlocked</color>"
            : "<color=#DB7868>Locked</color>";

        string npc = !structure.Data.RequiresNPC
            ? "Not required"
            : structure.NPCUnlocked
                ? "<color=#8DBD79>Rescued</color>"
                : "<color=#DB7868>Missing</color>";

        stationInfoText.text =
            $"Current level: {currentLevel}\n" +
            $"Blueprint: {blueprint}\n" +
            $"NPC: {npc}\n" +
            $"Assigned NPC: {structure.Data.AssignedNpcName}";

        bool hasRecipe =
            HUBConstructionService.TryGetCosts(
                database,
                structure,
                out ConstructionRecipeData recipe,
                out Dictionary<string, int> costs,
                out string error
            );

        if (!hasRecipe)
        {
            nextLevelText.text =
                structure.IsBuilt &&
                (int)structure.Level >= structure.Data.MaxLevel
                ? "MAXIMUM LEVEL"
                : "UNAVAILABLE";

            materialsText.text = "";
            statusText.text = error;

            return;
        }

        nextLevelText.text = structure.IsBuilt
            ? $"UPGRADE TO LEVEL {(int)recipe.TargetLevel}"
            : "BUILD - LEVEL 0";

        NetworkObject player = GetLocalPlayer();

        PlayerInventory inventory = player != null
            ? player.GetComponent<PlayerInventory>()
            : null;

        StringBuilder builder = new StringBuilder();

        bool enoughMaterials =
            inventory != null &&
            inventory.IsInventoryLoaded.Value;

        foreach (ConstructionIngredient ingredient
                 in recipe.Ingredients)
        {
            string itemId =
                ingredient.material.itemId;

            int required = costs[itemId];

            int owned = inventory != null
                ? inventory.GetConstructionMaterialAmount(
                    itemId
                )
                : 0;

            bool enough = owned >= required;

            if (!enough)
                enoughMaterials = false;

            string color = enough
                ? "#8DBD79"
                : "#DB7868";

            builder.AppendLine(
                $"{ingredient.material.itemName}: " +
                $"<color={color}>{owned} / {required}</color>"
            );
        }

        materialsText.text = builder.ToString();

        if (!structure.BlueprintUnlocked)
        {
            statusText.text = "Blueprint required.";
        }
        else if (!enoughMaterials)
        {
            statusText.text = "Not enough materials.";
        }
        else if (NetworkManager.Singleton == null ||
                 !NetworkManager.Singleton.IsHost)
        {
            statusText.text = "Only the host can construct.";
        }
        else
        {
            statusText.text =
                "Visit this station and press Shift + W.";
        }
    }

    private void Log(string message)
    {
        if (debugLogs)
        {
            Debug.Log(
                "[HUBManagement] " + message,
                this
            );
        }
    }
}