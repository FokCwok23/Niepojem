using System.Collections;
using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(NetworkObject))]
public class InteractableObject : NetworkBehaviour
{
    [Header("Interaction Settings")]
    [SerializeField, Min(0f)]
    private float destroyDelay = 3f;

    private bool isInteracting = false;
    private BreakableLoot breakableLoot;

    private void Awake()
    {
        breakableLoot = GetComponent<BreakableLoot>();
    }

    private void OnMouseDown()
    {
        if (PauseMenu.IsPaused)
            return;

        if (!IsSpawned || !IsClient)
            return;

        InteractRpc();
    }

    [Rpc(SendTo.Server,
        InvokePermission = RpcInvokePermission.Everyone)]
    private void InteractRpc(RpcParams rpcParams = default)
    {
        if (!IsSpawned || isInteracting)
            return;

        ulong clientId = rpcParams.Receive.SenderClientId;

        if (!NetworkManager.Singleton.ConnectedClients
            .ContainsKey(clientId))
            return;

        isInteracting = true;

        Debug.Log("Gracz " + clientId +
                  " kliknal obiekt: " + gameObject.name);

        // Particle startują od razu i grają przez cały czas niszczenia.
        if (breakableLoot != null)
            breakableLoot.StartBreaking();

        StartCoroutine(DestroyAfterDelay());
    }

    private IEnumerator DestroyAfterDelay()
    {
    yield return new WaitForSeconds(destroyDelay);

    if (!IsServer || !NetworkObject.IsSpawned)
        yield break;

    try
    {
        if (breakableLoot != null)
            breakableLoot.FinishBreaking();
    }
    catch (System.Exception e)
    {
        Debug.LogException(e);
    }

    NetworkObject.Despawn(true);
    }
}