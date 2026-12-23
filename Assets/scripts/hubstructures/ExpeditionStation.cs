using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

[DisallowMultipleComponent]
public class ExpeditionStation : MonoBehaviour
{
    [Header("Linked dungeon portal")]
    [SerializeField] private DungeonPortal dungeonPortal;

    [Header("Interaction")]
    [SerializeField, Min(0.1f)] private float interactionRange = 3f;
    [SerializeField] private TMP_Text promptText;
    [SerializeField] private string prompt = "W - Choose expedition";

    private void Update()
    {
        bool nearby = CanInteractLocally();
        bool canInteract = nearby && !PauseMenu.IsPaused &&
            !dungeonPortal.IsPreparing && !DungeonMapSelectionUI.IsOpen;

        if (promptText != null)
        {
            promptText.text = prompt;
            promptText.enabled = canInteract;
        }

        Keyboard keyboard = Keyboard.current;
        if (!canInteract || keyboard == null ||
            !keyboard.wKey.wasPressedThisFrame ||
            keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed)
            return;

        DungeonMapSelectionUI.OpenFor(dungeonPortal);
    }

    private void OnDisable()
    {
        if (promptText != null)
            promptText.enabled = false;
    }

    public bool CanInteractLocally()
    {
        NetworkManager manager = NetworkManager.Singleton;
        return manager != null && manager.IsClient &&
            CanInteractWithPlayer(manager.LocalClient?.PlayerObject);
    }

    internal bool CanClientInteract(ulong clientId)
    {
        NetworkManager manager = NetworkManager.Singleton;
        return manager != null && manager.IsServer &&
            manager.ConnectedClients.TryGetValue(clientId, out var client) &&
            CanInteractWithPlayer(client.PlayerObject);
    }

    private bool CanInteractWithPlayer(NetworkObject player)
    {
        if (!isActiveAndEnabled || dungeonPortal == null ||
            !dungeonPortal.IsSpawned || !dungeonPortal.UsesMapSelection ||
            SceneManager.GetActiveScene().name != "MapaHUB" ||
            gameObject.scene != SceneManager.GetActiveScene() ||
            dungeonPortal.gameObject.scene != gameObject.scene ||
            player == null || !player.IsSpawned)
            return false;

        PlayerStats stats = player.GetComponent<PlayerStats>();
        if (stats == null || !stats.IsInitialized.Value || !stats.IsAlive)
            return false;

        float distance = Vector2.Distance(player.transform.position, transform.position);
        return distance <= interactionRange;
    }

    internal static ExpeditionStation FindFor(DungeonPortal portal)
    {
        if (portal == null) return null;
        ExpeditionStation result = null;
        foreach (var station in Object.FindObjectsByType<ExpeditionStation>(
            FindObjectsSortMode.None))
        {
            if (station.dungeonPortal != portal || !station.isActiveAndEnabled ||
                station.gameObject.scene != portal.gameObject.scene)
                continue;

            // Exactly one station should control this portal.
            if (result != null) return null;
            result = station;
        }
        return result;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, interactionRange);
    }
}
