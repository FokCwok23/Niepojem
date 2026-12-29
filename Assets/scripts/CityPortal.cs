using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Scene-placed portal using the existing W / ready counter. It has no
// DungeonPortal, HubReturnPortal, ticket, map clear or extraction semantics.
[RequireComponent(typeof(NetworkObject), typeof(PortalReadySystem))]
[DisallowMultipleComponent]
public sealed class CityPortal : NetworkBehaviour
{
    private PortalReadySystem ready;

    private void Awake() => ready = GetComponent<PortalReadySystem>();

    public override void OnNetworkSpawn()
    {
        if (IsServer && ready != null)
            ready.AllPlayersReady += Begin;
    }

    public override void OnNetworkDespawn()
    {
        if (ready != null)
            ready.AllPlayersReady -= Begin;
        base.OnNetworkDespawn();
    }

    private void Begin()
    {
        if (!IsServer || !IsSpawned || ready == null)
            return;

        string source = SceneManager.GetActiveScene().name;
        string reason = "City portal must be placed in its own safe scene.";
        if (gameObject.scene.name == source &&
            GetComponent<DungeonPortal>() == null &&
            GetComponent<HubReturnPortal>() == null &&
            ExpeditionScenes.TryGetSafeDestination(source, out string destination) &&
            SafeLocationTravel.TryStart(ready, source, destination, out reason))
            return;

        ready.ResetReadyState();
        ready.SetQuestBlockReason(reason);
        Debug.LogWarning("[CityPortal] " + reason, this);
    }
}
