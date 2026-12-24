using System;
using UnityEngine;

// Attach only to mobs that should drop inventory items. The existing Died
// event runs on the authoritative server, once, before despawn.
[RequireComponent(typeof(Mob2D))]
[DisallowMultipleComponent]
public sealed class ExpeditionMobLoot : MonoBehaviour
{
    [Serializable]
    public sealed class LootEntry
    {
        public ItemData item;
        [Range(0f, 100f)] public float chancePercent = 100f;
        [Min(1)] public int minAmount = 1;
        [Min(1)] public int maxAmount = 1;
        [Tooltip("0 = all modes; 1+ = Depth-only reward, minimum consecutive streak.")]
        [Min(0)] public int minimumDepthStreak;
        public bool scaleChance = true;
        public bool scaleAmount = true;
        [Tooltip("Non-normal quality only for materials/essences supporting quality.")]
        public ItemQuality quality = ItemQuality.Normal;
    }

    [SerializeField] private LootEntry[] drops = Array.Empty<LootEntry>();
    [SerializeField] private Vector3 dropOffset = new Vector3(0f, 0.5f, 0f);
    [SerializeField, Min(0f)] private float scatterRadius = 0.25f;
    [SerializeField] private WorldItemSpawner spawner;
    [SerializeField] private bool debugLog;

    private Mob2D mob;
    private bool processed;

    private void Awake() => mob = GetComponent<Mob2D>();

    private void OnEnable()
    {
        if (mob == null) mob = GetComponent<Mob2D>();
        processed = false;
        if (mob != null) mob.Died += OnMobDied;
    }

    private void OnDisable()
    {
        if (mob != null) mob.Died -= OnMobDied;
    }

    private void OnMobDied(Mob2D deadMob)
    {
        if (deadMob == null || !deadMob.IsServer || !deadMob.IsSpawned || processed) return;
        processed = true;
        if (drops == null || drops.Length == 0) return;

        var scaling = deadMob.DepthScaling;
        var target = ExpeditionLootUtility.FindSpawner(this, spawner);
        if (target == null)
        {
            Debug.LogWarning("[Depth Loot] Missing WorldItemSpawner.", this);
            return;
        }
        foreach (LootEntry entry in drops)
        {
            if (entry == null || entry.item == null || scaling.Streak < Mathf.Max(0, entry.minimumDepthStreak)) continue;
            try
            {
                float chance = entry.scaleChance ? scaling.ScaleChance(entry.chancePercent) : Mathf.Clamp(entry.chancePercent, 0f, 100f);
                if (!ExpeditionLootUtility.RollChance(chance)) continue;
                // Bound an accidental oversized Inspector entry; gameplay
                // stack limits are still enforced by the existing spawner.
                int low = Mathf.Clamp(entry.minAmount, 1, 10000);
                int high = Mathf.Clamp(entry.maxAmount, low, 10000);
                int amount = UnityEngine.Random.Range(low, high + 1);
                if (entry.scaleAmount) amount = scaling.RollAmount(amount);
                ItemQuality quality = entry.item.SupportsQuality ? entry.quality : ItemQuality.Normal;
                int spawned = ExpeditionLootUtility.SpawnStacks(target, entry.item, amount,
                    transform.position + dropOffset, quality, scatterRadius);
                if (debugLog)
                    Debug.Log($"[Depth Loot] {entry.item.itemId}: {spawned}/{amount}, chance {chance:0.##}%, streak {scaling.Streak}", this);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }
    }
}
