using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public class WorldItem : NetworkBehaviour
{
    [Header("References")]
    [SerializeField] private ItemDatabase database;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Sprite fallbackSprite;
    [SerializeField] private WorldItemVisual visualBobber;

    [Header("Magnet Movement")]
    [SerializeField] private bool enableMagnet = true;
    [SerializeField, Min(0f)] private float magnetRadius = 3.5f;
    [SerializeField, Min(0f)] private float magnetSpeed = 3f;
    [SerializeField, Min(0f)] private float stopDistance = 0.25f;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private bool debugMagnet = true;

    public NetworkVariable<FixedString128Bytes> ItemId = new();
    public NetworkVariable<int> Amount = new();
    public NetworkVariable<int> Rarity = new();
    public NetworkVariable<int> UpgradeLevel = new();
public NetworkVariable<int> Quality = new();
    private WorldItemData worldItemData;

    // Server-only provenance; not reset when temporary pickup protection expires.
    // SpawnDroppedItem calls SetPickupProtection before spawning the item.
    public bool WasDroppedByPlayer { get; private set; }

    private bool hasPickupProtection;
    private ulong protectedClientId;
    private float protectionEndTime;

    private bool pickupInProgress;
    private ulong pickupClientId;

    private readonly List<Collider2D> nearbyColliders = new(16);
    private float nextMagnetLogTime;

    public bool IsReservedBy(ulong clientId) =>
        IsServer && IsSpawned && pickupInProgress && pickupClientId == clientId;

    public bool Initialize(ItemStack stack)
    {
        if (IsSpawned)
            return false;

        WorldItemData data = new WorldItemData(stack);

        if (!data.IsValid(database))
            return false;

        if (Encoding.UTF8.GetByteCount(stack.item.itemId) > 125)
            return false;

        worldItemData = new WorldItemData(CloneStack(stack));
        WasDroppedByPlayer = false;
        return true;
    }

    public void SetPickupProtection(ulong clientId, float duration)
    {
        if (IsSpawned)
            return;

        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsServer)
            return;

        WasDroppedByPlayer = true;
        hasPickupProtection = duration > 0f;
        protectedClientId = clientId;
        protectionEndTime = Time.unscaledTime + Mathf.Max(0f, duration);
    }

    public bool CanBePickedUpBy(ulong clientId)
    {
        if (!IsServer ||
            !IsSpawned ||
            pickupInProgress ||
            worldItemData == null ||
            worldItemData.stack == null ||
            worldItemData.stack.amount <= 0)
        {
            return false;
        }

        if (!hasPickupProtection)
            return true;

        if (Time.unscaledTime >= protectionEndTime)
        {
            hasPickupProtection = false;
            return true;
        }

        return clientId != protectedClientId;
    }

    public bool TryBeginPickup(ulong clientId)
    {
        if (!CanBePickedUpBy(clientId))
            return false;

        pickupClientId = clientId;
        pickupInProgress = true;
        return true;
    }

    public void CancelPickup()
    {
        if (IsServer)
            pickupInProgress = false;
    }

    public bool CompletePickup(int pickedAmount)
    {
        if (!IsServer ||
            !IsSpawned ||
            !pickupInProgress ||
            worldItemData == null ||
            worldItemData.stack == null)
        {
            return false;
        }

        ItemStack stack = worldItemData.stack;

        if (pickedAmount <= 0 || pickedAmount > stack.amount)
            return false;

        stack.amount -= pickedAmount;

        if (stack.amount == 0)
        {
            Amount.Value = 0;
            NetworkObject.Despawn(true);
            return true;
        }

        Amount.Value = stack.amount;
        pickupInProgress = false;
        return true;
    }

    private void LateUpdate()
    {
        if (!IsSpawned || !IsServer)
        {
            SetMagnetVisualState(false);

            if (!IsSpawned &&
                NetworkManager.Singleton != null &&
                NetworkManager.Singleton.IsServer)
            {
                LogMagnet("Obiekt na hoście ma IsSpawned == false.");
            }

            return;
        }

        if (!enableMagnet || magnetRadius <= 0f || magnetSpeed <= 0f)
        {
            SetMagnetVisualState(false);
            LogMagnet("Sprawdź Enable Magnet, Magnet Radius i Magnet Speed w Inspectorze.");
            return;
        }

        if (pickupInProgress)
        {
            SetMagnetVisualState(false);
            LogMagnet("Podnoszenie jest w toku. Sprawdź CompletePickup() lub CancelPickup().");
            return;
        }

        if (worldItemData == null ||
            worldItemData.stack == null ||
            worldItemData.stack.amount <= 0)
        {
            SetMagnetVisualState(false);
            LogMagnet("Brak danych itemu na hoście. Sprawdź wynik Initialize(stack) przed Spawn().");
            return;
        }

        Vector3 currentPosition = transform.position;
        Transform target = FindClosestEligiblePlayer(
            currentPosition,
            out bool blockedByProtection
        );

        if (target == null)
        {
            SetMagnetVisualState(false);

            LogMagnet(blockedByProtection
                ? "Gracz jest w zasięgu, ale blokuje go ochrona podnoszenia."
                : "Brak gracza w zasięgu. Sprawdź PlayerObject, tag Player i promień magnesu.");

            return;
        }

        Vector3 targetPosition = target.position;
        targetPosition.z = currentPosition.z;

        float distance = Vector3.Distance(currentPosition, targetPosition);
        float remainingDistance = distance - stopDistance;

        if (remainingDistance <= 0.001f)
        {
            SetMagnetVisualState(false);

            if (ShouldLogMagnet)
                LogMagnet($"Osiągnięto Stop Distance. Odległość: {distance:F2}.");

            return;
        }

        SetMagnetVisualState(true);

        float movement = Mathf.Min(magnetSpeed * Time.deltaTime, remainingDistance);
        transform.position = Vector3.MoveTowards(currentPosition, targetPosition, movement);

        if (ShouldLogMagnet)
        {
            LogMagnet(
                $"Cel: {target.name}, odległość: {distance:F2}, " +
                $"pozycja: {currentPosition.ToString("F3")} → {transform.position.ToString("F3")}."
            );
        }
    }

    private Transform FindClosestEligiblePlayer(
        Vector2 itemPosition,
        out bool blockedByProtection)
    {
        Transform closestPlayer = null;
        float closestSqrDistance = magnetRadius * magnetRadius;
        blockedByProtection = false;

        foreach (var client in NetworkManager.ConnectedClients.Values)
        {
            ConsiderMagnetTarget(
                client.PlayerObject,
                itemPosition,
                ref closestPlayer,
                ref closestSqrDistance,
                ref blockedByProtection
            );
        }

        ContactFilter2D filter = new ContactFilter2D().NoFilter();
        int hitCount = Physics2D.OverlapCircle(
            itemPosition,
            magnetRadius,
            filter,
            nearbyColliders
        );

        for (int i = 0; i < hitCount; i++)
        {
            Collider2D hit = nearbyColliders[i];
            NetworkObject player = hit.GetComponentInParent<NetworkObject>();

            if (player == null || player == NetworkObject)
                continue;

            if (!player.IsPlayerObject && !HasPlayerTag(hit.transform, player.transform))
                continue;

            ConsiderMagnetTarget(
                player,
                itemPosition,
                ref closestPlayer,
                ref closestSqrDistance,
                ref blockedByProtection
            );
        }

        return closestPlayer;
    }

    private void ConsiderMagnetTarget(
        NetworkObject player,
        Vector2 itemPosition,
        ref Transform closestPlayer,
        ref float closestSqrDistance,
        ref bool blockedByProtection)
    {
        if (player == null || !player.IsSpawned)
            return;

        Vector2 playerPosition = player.transform.position;
        float sqrDistance = (playerPosition - itemPosition).sqrMagnitude;

        if (sqrDistance > closestSqrDistance)
            return;

        if (!CanBePickedUpBy(player.OwnerClientId))
        {
            blockedByProtection = true;
            return;
        }

        closestPlayer = player.transform;
        closestSqrDistance = sqrDistance;
    }

    private bool HasPlayerTag(Transform colliderTransform, Transform playerRoot)
    {
        for (Transform current = colliderTransform; current != null; current = current.parent)
        {
            if (current.tag == playerTag)
                return true;

            if (current == playerRoot)
                break;
        }

        return false;
    }

    private void SetMagnetVisualState(bool active)
    {
        if (visualBobber != null && visualBobber.IsMagnetActive != active)
            visualBobber.IsMagnetActive = active;
    }

    private bool ShouldLogMagnet =>
        debugMagnet && Time.unscaledTime >= nextMagnetLogTime;

    private void LogMagnet(string message)
    {
        if (!ShouldLogMagnet)
            return;

        nextMagnetLogTime = Time.unscaledTime + 1f;
        Debug.Log($"[WorldItem Magnet] {name}: {message}", this);
    }

    public override void OnNetworkSpawn()
    {
        ItemId.OnValueChanged += OnItemChanged;

        if (IsServer && worldItemData != null)
        {
            ItemStack stack = worldItemData.stack;

            ItemId.Value = new FixedString128Bytes(stack.item.itemId);
            Amount.Value = stack.amount;
            Rarity.Value = (int)stack.item.rarity;
            UpgradeLevel.Value = stack.item.upgradeLevel;
            Quality.Value = (int)stack.item.quality;
        }

        RefreshVisual();
    }

    public override void OnNetworkDespawn()
    {
        ItemId.OnValueChanged -= OnItemChanged;

        pickupInProgress = false;
        hasPickupProtection = false;

        SetMagnetVisualState(false);
        base.OnNetworkDespawn();
    }

    private void OnItemChanged(FixedString128Bytes previous, FixedString128Bytes current)
    {
        RefreshVisual();
    }

    private void RefreshVisual()
    {
        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);

        if (spriteRenderer == null)
        {
            Debug.LogError("[WorldItem] Missing SpriteRenderer!", this);
            return;
        }

        if (database == null)
        {
            Debug.LogError("[WorldItem] Missing ItemDatabase!", this);
            return;
        }

        ItemData data = database.GetItem(ItemId.Value.ToString());

        spriteRenderer.sprite = data != null && data.icon != null
            ? data.icon
            : fallbackSprite;

        spriteRenderer.enabled = true;
    }

    public ItemStack GetStack()
    {
        if (!IsServer ||
            !IsSpawned ||
            worldItemData == null ||
            worldItemData.stack == null)
        {
            return null;
        }

        ItemStack source = worldItemData.stack;

        if (!source.IsValid(database))
            return null;

        return CloneStack(source);
    }

private static ItemStack CloneStack(ItemStack source)
{
    ItemInstance clonedItem = new ItemInstance
    {
        instanceId = source.item.instanceId,
        itemId = source.item.itemId,
        rarity = source.item.rarity,
        upgradeLevel = source.item.upgradeLevel,
        quality = source.item.quality
    };

    return new ItemStack(
        clonedItem,
        source.amount
    );
}
#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!enableMagnet)
            return;

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, magnetRadius);
    }
#endif
}