using UnityEngine;
using Unity.Netcode;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class UpgradeInteraction : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private UpgradeUI upgradeUI;

    [Header("Debug")]
    [SerializeField] private bool debugLogs = true;

    private void Awake()
    {
        if (upgradeUI == null)
            upgradeUI = GetComponent<UpgradeUI>();

        if (upgradeUI == null)
        {
            upgradeUI = FindFirstObjectByType<UpgradeUI>(
                FindObjectsInactive.Include
            );
        }

        if (upgradeUI == null)
        {
            Debug.LogError(
                "[UpgradeInteraction] Missing UpgradeUI!"
            );
        }
    }

    private void Update()
    {
        if (upgradeUI == null)
            return;

        bool wPressed = WPressed();
        bool shiftPressed = ShiftPressed();

        if (upgradeUI.IsOpen && EscapePressed())
        {
            upgradeUI.Close();
            return;
        }

        if (shiftPressed)
        {
            if (wPressed && upgradeUI.IsOpen)
            {
                upgradeUI.Close();
            }

            return;
        }

        if (!wPressed)
            return;

        Log("W pressed.");

        if (upgradeUI.IsOpen)
        {
            upgradeUI.Close();
            return;
        }

        TryOpenStation();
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
        Keyboard keyboard = Keyboard.current;

        return keyboard != null &&
               (keyboard.leftShiftKey.isPressed ||
                keyboard.rightShiftKey.isPressed);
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

    private void TryOpenStation()
    {
        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null)
        {
            Log("NetworkManager not found.");
            return;
        }

        if (!manager.IsClient)
        {
            Log("Local client is not connected.");
            return;
        }

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null)
        {
            Log("Local player not found.");
            return;
        }

        if (!player.IsSpawned || !player.IsOwner)
        {
            Log("Local player is not ready.");
            return;
        }

        UpgradeStation[] stations =
            FindObjectsByType<UpgradeStation>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None
            );

        Log($"Found stations: {stations.Length}");

        UpgradeStation nearestStation = null;
        float nearestDistance = float.MaxValue;

        foreach (UpgradeStation station in stations)
        {
            if (station == null)
                continue;

            if (station.gameObject.scene !=
                player.gameObject.scene)
                continue;

            float distance = Vector2.Distance(
                player.transform.position,
                station.transform.position
            );

            Log(
                $"Station: {station.name}, " +
                $"Distance: {distance:F2}, " +
                $"Range: {station.InteractionRange}, " +
                $"Spawned: {station.IsSpawned}, " +
                $"CanUse: {station.CanUse}"
            );

            if (distance > station.InteractionRange)
                continue;

            if (distance >= nearestDistance)
                continue;

            nearestStation = station;
            nearestDistance = distance;
        }

        if (nearestStation == null)
        {
            Log("No Upgrade Station in range.");
            return;
        }

        if (!nearestStation.IsSpawned)
        {
            Log("Upgrade Station is not network spawned.");
            return;
        }

        CraftingStationState state =
            nearestStation.GetComponent<CraftingStationState>();

        if (state == null)
        {
            Log("Missing CraftingStationState.");
            return;
        }

        Log(
            $"Station ID: {state.StationId}, " +
            $"Level: {(int)state.Level}, " +
            $"Access: {state.GetAccessResult()}, " +
            $"Blueprint: {state.BlueprintUnlocked}, " +
            $"Built: {state.IsBuilt}, " +
            $"NPC: {state.NPCUnlocked}"
        );

        if (!nearestStation.CanUse)
        {
            Log(
                "Station access denied: " +
                state.GetAccessResult()
            );

            return;
        }

        if (nearestStation.Database == null)
        {
            Log("Missing UpgradeDatabase.");
            return;
        }

        if (!nearestStation.Database.IsDatabaseValid())
        {
            Log("UpgradeDatabase is INVALID.");
            return;
        }

        PlayerInventory inventory =
            player.GetComponent<PlayerInventory>();

        PlayerEquipment equipment =
            player.GetComponent<PlayerEquipment>();

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        if (inventory == null ||
            equipment == null ||
            stats == null)
        {
            Log("Missing player components.");
            return;
        }

        Log(
            $"Inventory loaded: " +
            $"{inventory.IsInventoryLoaded.Value}, " +
            $"Equipment initialized: " +
            $"{equipment.IsEquipmentInitialized.Value}, " +
            $"Stats initialized: " +
            $"{stats.IsInitialized.Value}, " +
            $"Alive: {stats.IsAlive}"
        );

        if (upgradeUI.panel == null)
        {
            Log("UpgradeUI panel is not assigned.");
            return;
        }

        bool opened = upgradeUI.Open(nearestStation);

        Log($"UpgradeUI.Open result: {opened}");

        Log(
            $"Panel activeSelf: " +
            $"{upgradeUI.panel.activeSelf}, " +
            $"activeInHierarchy: " +
            $"{upgradeUI.panel.activeInHierarchy}"
        );
    }

    private void Log(string message)
    {
        if (debugLogs)
        {
            Debug.Log(
                "[UpgradeInteraction] " + message,
                this
            );
        }
    }
}