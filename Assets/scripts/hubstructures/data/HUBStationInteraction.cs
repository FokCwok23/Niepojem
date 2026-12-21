using UnityEngine;
using Unity.Netcode;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DisallowMultipleComponent]
public class HUBStationInteraction : MonoBehaviour
{
    [Header("HUB UI")]
    [SerializeField] private HUBConstructionUI constructionUI;
    [SerializeField] private HUBManagementUI managementUI;

    [Header("Station UI")]
    [SerializeField] private EssenceExtractorUI extractorUI;
    [SerializeField] private EssenceForgeUI forgeUI;
    [SerializeField] private AlchemyUI alchemyUI;
    [SerializeField] private UpgradeUI upgradeUI;

    [Header("Debug")]
    [SerializeField] private bool debugLogs = true;

    private void Awake()
    {
        if (constructionUI == null)
            constructionUI = FindUI<HUBConstructionUI>();

        if (managementUI == null)
            managementUI = FindUI<HUBManagementUI>();

        if (extractorUI == null)
            extractorUI = FindUI<EssenceExtractorUI>();

        if (forgeUI == null)
            forgeUI = FindUI<EssenceForgeUI>();

        if (alchemyUI == null)
            alchemyUI = FindUI<AlchemyUI>();

        if (upgradeUI == null)
            upgradeUI = FindUI<UpgradeUI>();
    }

    private T FindUI<T>() where T : Component
    {
        T result =
            GetComponentInChildren<T>(true);

        if (result == null)
        {
            result = FindFirstObjectByType<T>(
                FindObjectsInactive.Include
            );
        }

        return result;
    }

    // ==============================
    // INPUT
    // ==============================

    private void Update()
    {
        NetworkObject player = GetLocalPlayer();

        if (player == null)
        {
            if (IsStationUIOpen())
                CloseAllStationUI();

            return;
        }

        if (EscapePressed())
        {
            if (IsStationUIOpen())
                CloseAllStationUI();

            return;
        }

        if (!WPressed())
            return;

        if (ShiftPressed())
        {
            // HUBConstructionUI handles Shift + W.
            // Close any previously opened crafting window.

            CloseAllStationUI();

            return;
        }

        // Do not open a station UI while construction is open.

        if (constructionUI != null &&
            constructionUI.IsOpen)
        {
            Log("Construction UI is already open.");
            return;
        }

        // Construction Table has its own management UI.

        if (managementUI != null &&
            managementUI.IsOpen)
        {
            return;
        }

        // W closes the currently opened station window.

        if (IsStationUIOpen())
        {
            CloseAllStationUI();
            return;
        }

        TryOpenNearestStation(player);
    }

    // ==============================
    // LOCAL PLAYER
    // ==============================

    private NetworkObject GetLocalPlayer()
    {
        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            !manager.IsClient ||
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

    // ==============================
    // FIND NEAREST STATION
    // ==============================

    private HUBStructure FindNearestStation(
        Transform player)
    {
        HUBStructure[] structures =
            FindObjectsByType<HUBStructure>(
                FindObjectsSortMode.None
            );

        HUBStructure nearest = null;

        float nearestDistance = float.MaxValue;

        foreach (HUBStructure structure in structures)
        {
            if (structure == null ||
                structure.Data == null ||
                structure.State == null ||
                !structure.State.IsSpawned ||
                !structure.IsConfigurationValid())
                continue;

            if (!structure.IsInRange(player))
                continue;

            float distance = Vector2.Distance(
                player.position,
                structure.InteractionPoint.position
            );

            if (distance < nearestDistance)
            {
                nearest = structure;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    // ==============================
    // OPEN STATION
    // ==============================

    private void TryOpenNearestStation(
        NetworkObject player)
    {
        HUBStructure structure =
            FindNearestStation(player.transform);

        if (structure == null)
        {
            Log("No HUB structure in range.");
            return;
        }

        Log(
            $"Nearest structure: {structure.StructureId} | " +
            $"Type: {structure.Data.StationType} | " +
            $"CanUse: {structure.CanUse}"
        );

        // Management UI handles the Construction Table.

        if (structure.Data.StationType ==
            CraftingStationType.ConstructionTable)
            return;

        if (!structure.CanUse)
        {
            LogWarning(
                "Station unavailable: " +
                structure.State.GetAccessResult()
            );

            return;
        }

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive ||
            stats.CurrentHealth.Value <= 0)
        {
            LogWarning("Player cannot use stations.");
            return;
        }

        CloseAllStationUI();

        switch (structure.Data.StationType)
        {
            case CraftingStationType.EssenceExtractor:
                OpenExtractor(structure, player);
                break;

            case CraftingStationType.Forge:
                OpenForge(structure, player);
                break;

            case CraftingStationType.AlchemyTable:
                OpenAlchemy(structure, player);
                break;

            case CraftingStationType.UpgradeStation:
                OpenUpgrade(structure, player);
                break;

            default:
                LogWarning(
                    "Unsupported station type: " +
                    structure.Data.StationType
                );

                break;
        }
    }

    // ==============================
    // ESSENCE EXTRACTOR
    // ==============================

    private void OpenExtractor(
        HUBStructure structure,
        NetworkObject player)
    {
        EssenceExtractor station =
            structure.GetComponent<EssenceExtractor>();

        if (extractorUI == null)
        {
            LogWarning("Missing EssenceExtractorUI.");
            return;
        }

        if (station == null)
        {
            LogWarning(
                "Missing EssenceExtractor component."
            );

            return;
        }

        if (!station.IsSpawned ||
            !station.CanUse ||
            !station.IsInRange(player.transform))
        {
            LogWarning("Essence Extractor unavailable.");
            return;
        }

        extractorUI.Open(station);

        Log(
            $"Essence Extractor UI open: {extractorUI.IsOpen}"
        );
    }

    // ==============================
    // ESSENCE FORGE
    // ==============================

    private void OpenForge(
        HUBStructure structure,
        NetworkObject player)
    {
        EssenceForge station =
            structure.GetComponent<EssenceForge>();

        if (forgeUI == null)
        {
            LogWarning("Missing EssenceForgeUI.");
            return;
        }

        if (station == null)
        {
            LogWarning("Missing EssenceForge component.");
            return;
        }

        if (!station.IsSpawned ||
            !station.CanUse ||
            !station.IsInRange(player.transform))
        {
            LogWarning("Essence Forge unavailable.");
            return;
        }

        forgeUI.Open(station);

        Log(
            $"Essence Forge UI open: {forgeUI.IsOpen}"
        );
    }

    // ==============================
    // ALCHEMY TABLE
    // ==============================

    private void OpenAlchemy(
        HUBStructure structure,
        NetworkObject player)
    {
        AlchemyTable station =
            structure.GetComponent<AlchemyTable>();

        if (alchemyUI == null)
        {
            LogWarning("Missing AlchemyUI.");
            return;
        }

        if (station == null)
        {
            LogWarning("Missing AlchemyTable component.");
            return;
        }

        if (!station.IsSpawned ||
            !station.CanUse ||
            !station.IsInRange(player.transform))
        {
            LogWarning("Alchemy Table unavailable.");
            return;
        }

        bool opened = alchemyUI.Open(station);

        Log($"Alchemy UI open: {opened}");
    }

    // ==============================
    // UPGRADE STATION
    // ==============================

    private void OpenUpgrade(
        HUBStructure structure,
        NetworkObject player)
    {
        Log("Attempting to open Upgrade Station.");

        if (upgradeUI == null)
        {
            LogWarning("Missing UpgradeUI reference.");
            return;
        }

        UpgradeStation station =
            structure.GetComponent<UpgradeStation>();

        if (station == null)
        {
            LogWarning(
                "Missing UpgradeStation component " +
                "on HUB structure."
            );

            return;
        }

        if (!station.IsSpawned)
        {
            LogWarning("UpgradeStation is not spawned.");
            return;
        }

        if (!station.CanUse)
        {
            LogWarning(
                "UpgradeStation access denied: " +
                structure.State.GetAccessResult()
            );

            return;
        }

        if (!station.IsInRange(player.transform))
        {
            LogWarning("UpgradeStation is out of range.");
            return;
        }

        if (station.Database == null)
        {
            LogWarning("Missing UpgradeDatabase.");
            return;
        }

        if (!station.Database.IsDatabaseValid())
        {
            LogWarning("UpgradeDatabase is INVALID.");
            return;
        }

        if (upgradeUI.panel == null)
        {
            LogWarning("UpgradeUI panel not assigned.");
            return;
        }

        PlayerInventory inventory =
            player.GetComponent<PlayerInventory>();

        if (inventory == null ||
            !inventory.IsSpawned ||
            !inventory.IsInventoryLoaded.Value)
        {
            LogWarning("Player inventory is not loaded.");
            return;
        }

        PlayerEquipment equipment =
            player.GetComponent<PlayerEquipment>();

        if (equipment == null ||
            !equipment.IsEquipmentInitialized.Value)
        {
            LogWarning("Player equipment is not initialized.");
            return;
        }

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive ||
            stats.CurrentHealth.Value <= 0)
        {
            LogWarning("Player stats are not ready.");
            return;
        }

        bool opened = upgradeUI.Open(station);

        if (!opened)
        {
            LogWarning(
                "UpgradeUI.Open returned false."
            );

            return;
        }

        Log("Upgrade Station UI successfully opened.");

        if (!upgradeUI.panel.activeInHierarchy)
        {
            LogWarning(
                "Upgrade panel is active, " +
                "but its parent is disabled."
            );
        }
    }

    // ==============================
    // UI MANAGEMENT
    // ==============================

    private bool IsStationUIOpen()
    {
        return
            (extractorUI != null && extractorUI.IsOpen) ||
            (forgeUI != null && forgeUI.IsOpen) ||
            (alchemyUI != null && alchemyUI.IsOpen) ||
            (upgradeUI != null && upgradeUI.IsOpen);
    }

    public void CloseAllStationUI()
    {
        if (extractorUI != null &&
            extractorUI.IsOpen)
        {
            extractorUI.Close();
        }

        if (forgeUI != null &&
            forgeUI.IsOpen)
        {
            forgeUI.Close();
        }

        if (alchemyUI != null &&
            alchemyUI.IsOpen)
        {
            alchemyUI.Close();
        }

        if (upgradeUI != null &&
            upgradeUI.IsOpen)
        {
            upgradeUI.Close();
        }
    }

    // ==============================
    // INPUT HELPERS
    // ==============================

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
    // DEBUG
    // ==============================

    private void Log(string message)
    {
        if (debugLogs)
        {
            Debug.Log(
                "[HUBStationInteraction] " + message,
                this
            );
        }
    }

    private void LogWarning(string message)
    {
        Debug.LogWarning(
            "[HUBStationInteraction] " + message,
            this
        );
    }
}