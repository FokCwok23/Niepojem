using UnityEngine;
using Unity.Netcode;

public class BreakableLoot : NetworkBehaviour
{
    [Header("Drop - wybierz JEDNO")]
    [Tooltip("Item z systemu ekwipunku (spawnowany przez WorldItemSpawner)")]
    [SerializeField] private ItemData itemToDrop;
    [SerializeField, Min(1)] private int amount = 1;

    [Tooltip("Dowolny prefab z NetworkObject (musi być w Network Prefabs List)")]
    [SerializeField] private NetworkObject prefabToDrop;

    [SerializeField] private Vector3 dropOffset = new Vector3(0f, 0.5f, 0f);

    [Header("Optional Depth rewards")]
    [Tooltip("Increase inventory item quantity in Depth. Leave OFF for map entry crystals, quest objects and special prefab drops.")]
    [SerializeField] private bool scaleItemAmountInDepth;

    [Header("Spawner (opcjonalnie - jeśli puste, zostanie znaleziony na scenie)")]
    [SerializeField] private WorldItemSpawner spawner;

    [Header("Efekt rozwalania")]
    [Tooltip("Particle odgrywane przez cały czas niszczenia obiektu")]
    [SerializeField] private ParticleSystem breakParticlesPrefab;
    [Tooltip("Ile sekund po zakończeniu emisji zostawić efekt, żeby cząsteczki dogasły")]
    [SerializeField, Min(0f)] private float particleFadeOutTime = 1.5f;
    [Tooltip("Mnożnik rozmiaru efektu względem skali obiektu. Zmniejsz, jeśli cząsteczki są za duże.")]
    [SerializeField, Min(0.01f)] private float effectScaleMultiplier = 1f;

    private bool activated;
    private ParticleSystem activeFx;

    // ==============================
    // START NISZCZENIA (klik) - serwer
    // ==============================

    public void StartBreaking()
    {
        if (!IsServer || !IsSpawned)
            return;

        StartBreakEffectRpc();
    }

    [Rpc(SendTo.ClientsAndHost)]
    private void StartBreakEffectRpc()
    {
        if (breakParticlesPrefab == null || activeFx != null)
            return;
        Vector3 spawnPos = new Vector3(transform.position.x, transform.position.y, 0f);

        activeFx = Instantiate(
            breakParticlesPrefab,
            spawnPos,
            Quaternion.identity
        );

        activeFx.transform.localScale *= effectScaleMultiplier;

        var main = activeFx.main;
        main.loop = true;

        activeFx.Play();
    }

    // ==============================
    // KONIEC NISZCZENIA (despawn) - serwer
    // ==============================

    public void FinishBreaking()
    {
        if (!IsServer || !IsSpawned || activated)
            return;

        activated = true;

        SpawnLoot();
    }

    // Wywoływane u wszystkich tuż przed zniknięciem obiektu:
    // zatrzymujemy emisję i pozwalamy cząsteczkom dogasnąć.
    public override void OnNetworkDespawn()
    {
        DetachEffect();
        base.OnNetworkDespawn();
    }

    private void DetachEffect()
    {
        if (activeFx == null)
            return;

        // Efekt jest niezależny od obiektu, więc jego skala się nie zmieni.
        activeFx.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        Destroy(activeFx.gameObject, particleFadeOutTime);
        activeFx = null;
    }

    // ==============================
    // DROP
    // ==============================

    private void SpawnLoot()
    {
        Vector3 pos = transform.position + dropOffset;

        if (prefabToDrop != null)
        {
            NetworkObject spawned = Instantiate(
                prefabToDrop, pos, Quaternion.identity);
            spawned.Spawn(true);
            return;
        }

        if (itemToDrop == null)
        {
            Debug.LogError("[BreakableLoot] Item To Drop jest PUSTE na tym obiekcie!");
            return;
        }

        if (spawner == null)
            spawner = FindFirstObjectByType<WorldItemSpawner>();

        if (spawner == null)
        {
            Debug.LogError("[BreakableLoot] Brak WorldItemSpawner na scenie!");
            return;
        }

        // Never multiply arbitrary NetworkObject prefab drops; only explicitly
        // opted-in inventory materials. Keep Normal and unscaled drops unchanged.
        if (scaleItemAmountInDepth && ExpeditionDepthScaling.TryCapture(this, out var scaling) &&
            scaling.DropAmountMultiplier > 1f)
        {
            int scaledAmount = scaling.RollAmount(amount);
            ExpeditionLootUtility.SpawnStacks(spawner, itemToDrop, scaledAmount, pos, ItemQuality.Normal);
            return;
        }

        WorldItem result = spawner.SpawnNewItem(itemToDrop, amount, pos);

        if (result == null)
            Debug.LogError("[BreakableLoot] SpawnNewItem zwrócił null (sprawdź Item Id, ItemDatabase i World Item Prefab).");
    }
}