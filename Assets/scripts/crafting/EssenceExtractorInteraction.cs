using UnityEngine;
using Unity.Netcode;

public class EssenceExtractorInteraction : MonoBehaviour
{
    [SerializeField] private EssenceExtractorUI extractorUI;

    [SerializeField] private KeyCode interactionKey =
        KeyCode.W;

    private EssenceExtractor[] extractors;

    private void Start()
    {
        RefreshExtractors();
    }

    public void RefreshExtractors()
    {
        extractors =
            FindObjectsByType<EssenceExtractor>(
                FindObjectsSortMode.None
            );
    }

    private void Update()
    {
        if (extractorUI == null)
            return;

        bool shiftPressed =
            Input.GetKey(KeyCode.LeftShift) ||
            Input.GetKey(KeyCode.RightShift);

        if (shiftPressed)
        {
            if (Input.GetKeyDown(KeyCode.W) &&
                extractorUI.IsOpen)
            {
                extractorUI.Close();
            }

            return;
        }

        if (!Input.GetKeyDown(interactionKey))
            return;

        if (extractorUI.IsOpen)
        {
            extractorUI.Close();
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

        PlayerStats stats =
            player.GetComponent<PlayerStats>();

        if (stats == null ||
            !stats.IsInitialized.Value ||
            !stats.IsAlive)
            return;

        RefreshExtractors();

        EssenceExtractor closest = null;

        float closestDistance = float.MaxValue;

        foreach (EssenceExtractor extractor in extractors)
        {
            if (extractor == null ||
                !extractor.IsSpawned ||
                !extractor.IsInRange(player.transform))
                continue;

            float distance = Vector2.Distance(
                player.transform.position,
                extractor.transform.position
            );

            if (distance < closestDistance)
            {
                closestDistance = distance;
                closest = extractor;
            }
        }

        if (closest != null)
            extractorUI.Open(closest);
    }
}