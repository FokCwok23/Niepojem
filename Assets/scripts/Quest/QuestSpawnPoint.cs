using UnityEngine;
using Unity.Netcode;

// A marker, NOT a NetworkObject. RoomManager evaluates all markers once
// on the host after building the map and spawns one object per content ID.
[DisallowMultipleComponent]
public class QuestSpawnPoint : MonoBehaviour
{
    [Tooltip("Use the same ID on alternative spawn points for a single unique encounter.")]
    public string contentId;
    [Tooltip("Registered gameplay prefab with a root NetworkObject (NPC, boss, elite, etc.).")]
    public NetworkObject prefab;
    public QuestContentRules requirements = new QuestContentRules();
    [Range(0f, 100f)] public float spawnChance = 100f;
    [Tooltip("Optional exact spawn position. Empty = this marker's transform.")]
    public Transform spawnPoint;

    public Transform SpawnTransform => spawnPoint != null ? spawnPoint : transform;

    public bool IsConfigured => ItemDatabase.IsValidItemId(contentId) && prefab != null &&
        prefab.gameObject.activeSelf && prefab.transform.parent == null &&
        !prefab.gameObject.scene.IsValid() &&
        requirements != null && requirements.HasConditions &&
        !float.IsNaN(spawnChance) && spawnChance >= 0f && spawnChance <= 100f;

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(SpawnTransform.position, 0.35f);
    }
}
