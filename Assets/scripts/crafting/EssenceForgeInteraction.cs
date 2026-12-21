using UnityEngine;
using Unity.Netcode;

public class EssenceForgeInteraction : MonoBehaviour
{
    [SerializeField]
    private EssenceForgeUI forgeUI;

    [SerializeField]
    private KeyCode interactionKey = KeyCode.W;

    private void Update()
    {
        if (forgeUI == null)
            return;

        bool shiftPressed =
            Input.GetKey(KeyCode.LeftShift) ||
            Input.GetKey(KeyCode.RightShift);

        if (shiftPressed)
        {
            if (Input.GetKeyDown(KeyCode.W) &&
                forgeUI.IsOpen)
            {
                forgeUI.Close();
            }

            return;
        }

        if (!Input.GetKeyDown(interactionKey))
            return;

        if (forgeUI.IsOpen)
        {
            forgeUI.Close();
            return;
        }

        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsClient ||
            manager.LocalClient == null)
            return;

        NetworkObject player =
            manager.LocalClient.PlayerObject;

        if (player == null ||
            !player.IsSpawned ||
            !player.IsOwner)
            return;

        EssenceForge[] forges =
            FindObjectsByType<EssenceForge>(
                FindObjectsSortMode.None
            );

        EssenceForge closest = null;
        float closestDistance = float.MaxValue;

        foreach (EssenceForge forge in forges)
        {
            if (forge == null ||
                !forge.IsSpawned ||
                !forge.IsInRange(player.transform))
                continue;

            float distance = Vector2.Distance(
                player.transform.position,
                forge.transform.position
            );

            if (distance < closestDistance)
            {
                closest = forge;
                closestDistance = distance;
            }
        }

        if (closest != null)
            forgeUI.Open(closest);
    }
}