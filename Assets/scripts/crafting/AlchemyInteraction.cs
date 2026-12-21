using UnityEngine;
using Unity.Netcode;

public class AlchemyInteraction : MonoBehaviour
{
    [SerializeField] private AlchemyUI alchemyUI;

    [SerializeField] private KeyCode interactionKey =
        KeyCode.W;

    private void Awake()
    {
        if (alchemyUI == null)
            alchemyUI = GetComponent<AlchemyUI>();
    }

    private void Update()
    {
        if (alchemyUI == null)
            return;

        bool shiftPressed =
            Input.GetKey(KeyCode.LeftShift) ||
            Input.GetKey(KeyCode.RightShift);

        if (shiftPressed)
        {
            if (Input.GetKeyDown(KeyCode.W) &&
                alchemyUI.IsOpen)
            {
                alchemyUI.Close();
            }

            return;
        }

        if (!Input.GetKeyDown(interactionKey))
            return;

        if (alchemyUI.IsOpen)
        {
            alchemyUI.Close();
            return;
        }

        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            !manager.IsClient)
            return;

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            !player.IsOwner)
            return;

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            stats.CurrentHealth.Value <= 0)
            return;

        AlchemyTable nearest = FindNearestTable(
            player.transform
        );

        if (nearest != null)
            alchemyUI.Open(nearest);
    }

    private AlchemyTable FindNearestTable(
        Transform player)
    {
        AlchemyTable[] tables =
            FindObjectsByType<AlchemyTable>(
                FindObjectsSortMode.None
            );

        AlchemyTable nearest = null;
        float nearestDistance = float.MaxValue;

        foreach (AlchemyTable table in tables)
        {
            if (table == null ||
                !table.IsSpawned ||
                !table.IsInRange(player))
                continue;

            float distance = Vector2.Distance(
                player.position,
                table.transform.position
            );

            if (distance < nearestDistance)
            {
                nearest = table;
                nearestDistance = distance;
            }
        }

        return nearest;
    }
}