using UnityEngine;

// Empty non-network marker in a room prefab; place above walkable ground.
public sealed class DungeonObjectiveSpawnPoint : MonoBehaviour
{
    public DungeonMarkerKind kind = DungeonMarkerKind.Objective;
    private void OnDrawGizmos()
    {
        Gizmos.color = kind == DungeonMarkerKind.Boss ? Color.red : Color.cyan;
        Gizmos.DrawWireSphere(transform.position, 0.4f);
    }
}
