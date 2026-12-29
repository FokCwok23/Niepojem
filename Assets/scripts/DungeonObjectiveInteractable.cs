using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
public sealed class DungeonObjectiveInteractable : NetworkBehaviour
{
    [SerializeField, Min(0.2f)] private float interactionRange = 2f;
    private static readonly List<DungeonObjectiveInteractable> active = new();
    public override void OnNetworkSpawn() => active.Add(this);
    public override void OnNetworkDespawn() { active.Remove(this); base.OnNetworkDespawn(); }
    private void Update()
    {
        if (!IsSpawned || !IsClient || !ExpeditionInteraction.TryLocalInput(this, interactionRange, out var player)) return;
        float distance = Vector2.Distance(player.transform.position, transform.position);
        foreach (var other in active)
        {
            if (other == null || other == this || !other.IsSpawned || other.gameObject.scene != gameObject.scene) continue;
            float d = Vector2.Distance(player.transform.position, other.transform.position);
            if (d <= other.interactionRange && (d < distance ||
                (Mathf.Approximately(d, distance) && other.NetworkObjectId < NetworkObjectId))) return;
        }
        InteractRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void InteractRpc(RpcParams rpc = default)
    {
        if (!IsServer || !IsSpawned || !ExpeditionInteraction.TryGetPlayer(
            rpc.Receive.SenderClientId, this, interactionRange, out _)) return;
        DungeonObjectiveDirector.Instance?.TryConsume(this);
    }
}
