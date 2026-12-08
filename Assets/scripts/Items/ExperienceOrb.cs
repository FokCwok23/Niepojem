using UnityEngine;
using Unity.Netcode;

public class ExperienceOrb : NetworkBehaviour
{
    [Header("Pickup Settings")]
    [SerializeField] private float attractionRange = 4f;
    [SerializeField] private float pickupRange = 0.4f;
    [SerializeField] private float attractionSpeed = 8f;

    [Header("References")]
    [SerializeField] private SpriteRenderer spriteRenderer;

    private ExperienceOrbData orbData;
    private bool collected;

    public NetworkVariable<int> ExperienceAmount = new();

    public NetworkVariable<ulong> TargetClientId =
        new(ulong.MaxValue);

    public bool Initialize(int amount, ulong clientId)
    {
        if (IsSpawned || amount <= 0)
            return false;

        orbData = new ExperienceOrbData(amount, clientId);

        return true;
    }

    public override void OnNetworkSpawn()
    {
        TargetClientId.OnValueChanged += OnTargetChanged;

        if (IsServer && orbData != null)
        {
            ExperienceAmount.Value = orbData.amount;
            TargetClientId.Value = orbData.ownerClientId;
        }

        RefreshVisibility();
    }

    public override void OnNetworkDespawn()
    {
        TargetClientId.OnValueChanged -= OnTargetChanged;

        base.OnNetworkDespawn();
    }

    private void OnTargetChanged(ulong previous, ulong current)
    {
        RefreshVisibility();
    }

private void RefreshVisibility()
{
    if (spriteRenderer != null)
    {
        spriteRenderer.enabled =
            IsClient &&
            NetworkManager.LocalClientId ==
            TargetClientId.Value;
    }
}

    private void Update()
    {
        if (!IsServer || !IsSpawned ||
            collected || orbData == null)
            return;

        if (!NetworkManager.ConnectedClients.TryGetValue(
            orbData.ownerClientId, out NetworkClient client))
        {
            NetworkObject.Despawn(true);
            return;
        }

        NetworkObject player = client.PlayerObject;

        if (player == null)
            return;

        PlayerStats stats = player.GetComponent<PlayerStats>();

        PlayerCharacter character =
            player.GetComponent<PlayerCharacter>();

        if (stats == null || character == null)
            return;

        if (!stats.IsInitialized.Value || !stats.IsAlive)
            return;

        Vector3 target = player.transform.position;
        target.z = transform.position.z;

        float distance = Vector2.Distance(
            transform.position, target);

        if (distance <= pickupRange)
        {
            Collect(character);
            return;
        }

        if (distance <= attractionRange)
        {
            transform.position = Vector3.MoveTowards(
                transform.position,
                target,
                attractionSpeed * Time.deltaTime
            );
        }
    }

    private void Collect(PlayerCharacter character)
    {
        if (collected || !IsServer)
            return;

        if (!orbData.CanPickup(character.OwnerClientId))
            return;

        collected = true;

        bool added = character.AddExperience(orbData.amount);

        if (added)
        {
            Debug.Log(
                $"[EXP] Player {orbData.ownerClientId} " +
                $"collected {orbData.amount} EXP."
            );
        }

        NetworkObject.Despawn(true);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;

        Gizmos.DrawWireSphere(
            transform.position, attractionRange);

        Gizmos.color = Color.yellow;

        Gizmos.DrawWireSphere(
            transform.position, pickupRange);
    }
}