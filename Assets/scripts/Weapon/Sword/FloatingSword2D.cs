using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Floating sword that hovers next to the player and attacks with a baked sprite animation.
/// Netcode for GameObjects, 2D. Put it on an EMPTY CHILD of the player prefab ("SwordRoot",
/// local position 0,0 = player pivot). Under it: a child "Visual" with SpriteRenderer + Animator.
///
/// EQUIPMENT INTEGRATION
/// - The sword is visible (on every client) only while a weapon is equipped in EquipmentSlot.Weapon.
/// - The server reads the damage from PlayerEquipment.GetWeaponDamage() at the start of each swing,
///   so it always matches the equipped item and the player's stats. No weapon = no attack.
///
/// Flow: owner calls TryAttack() -> ServerRpc (validation + cooldown) -> ClientRpc plays the
/// animation on everyone -> server waits hitDelay, then checks a box for hitWindow seconds and
/// damages every IDamageable once per swing.
///
/// Animation timing of the supplied GIF: frames at 0.0 / 0.1 / 0.2 / 0.3 (slash) / 0.4 / 0.6 / 0.8 s.
/// </summary>
public class FloatingSword2D : NetworkBehaviour
{
    [Header("References")]
    [Tooltip("Child with SpriteRenderer + Animator. Moved in world space so it can lag behind the player.")]
    [SerializeField] private Transform visual;
    [SerializeField] private Animator animator;
    [SerializeField] private string attackTrigger = "Attack";

    [Header("Hover")]
    [Tooltip("Where the sword floats relative to SwordRoot, for the direction the ART faces. Mirrored automatically.")]
    [SerializeField] private Vector2 hoverOffset = new Vector2(-0.8f, 0.7f);
    [Tooltip("True if the sprites are drawn facing left (like the GIF).")]
    [SerializeField] private bool spriteFacesLeft = true;
    [SerializeField] private float followSmoothTime = 0.12f;
    [SerializeField] private float bobAmplitude = 0.08f;
    [SerializeField] private float bobSpeed = 2.5f;

    [Header("Attack")]
    [SerializeField] private float cooldown = 0.7f;
    [Tooltip("Seconds from the start of the animation to the slash frame.")]
    [SerializeField] private float hitDelay = 0.3f;
    [Tooltip("How long the hitbox stays active.")]
    [SerializeField] private float hitWindow = 0.15f;
    [Tooltip("Length of the whole attack animation (bobbing is paused meanwhile).")]
    [SerializeField] private float totalDuration = 0.82f;
    [SerializeField] private DamageType damageType = DamageType.Physical;
    [Tooltip("Layers of things the sword can hurt (enemies). Do NOT include the player.")]
    [SerializeField] private LayerMask hitMask;

    [Header("Hitbox (for the direction the ART faces)")]
    [SerializeField] private Vector2 hitBoxOffset = new Vector2(-1.3f, 0.2f);
    [SerializeField] private Vector2 hitBoxSize = new Vector2(3f, 2.5f);

    // Owner writes, everyone reads
    private readonly NetworkVariable<bool> facingRight = new NetworkVariable<bool>(
        true, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Server writes, everyone reads: id of the equipped weapon (empty = none)
    private readonly NetworkVariable<FixedString128Bytes> equippedWeaponId =
        new NetworkVariable<FixedString128Bytes>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private PlayerEquipment equipment;
    private PlayerCombat2D modernCombat;
    private bool presentationFacingRight;
    private bool presentationAttack;
    private PlayerStats stats;
    private InventoryTransitionLock transitionLock;
    private SpriteRenderer[] renderers;

    private Vector3 followVelocity;
    private float attackEndTime;
    private float bobWeight = 1f;
    private float localNextAttack;
    private float serverNextAttack;
    private bool snapToTarget = true;

    public bool HasWeapon => equippedWeaponId.Value.Length > 0;

    private void Awake()
    {
        if (visual == null) visual = transform;
        if (animator == null) animator = GetComponentInChildren<Animator>();

        equipment = GetComponentInParent<PlayerEquipment>();
        modernCombat = GetComponentInParent<PlayerCombat2D>();
        stats = GetComponentInParent<PlayerStats>();
        transitionLock = GetComponentInParent<InventoryTransitionLock>();

        renderers = visual.GetComponentsInChildren<SpriteRenderer>(true);
        SetVisible(false);
    }

    public override void OnNetworkSpawn()
    {
        equippedWeaponId.OnValueChanged += OnWeaponChanged;
        if (modernCombat != null) modernCombat.CombatModeChanged += OnCombatModeChanged;

        if (IsServer && equipment != null)
        {
            equipment.OnEquipmentChanged += PublishWeapon;
            equipment.IsEquipmentInitialized.OnValueChanged += OnEquipmentInitialized;
            PublishWeapon();
        }

        RefreshVisibility();
    }

    public override void OnNetworkDespawn()
    {
        equippedWeaponId.OnValueChanged -= OnWeaponChanged;
        if (modernCombat != null) modernCombat.CombatModeChanged -= OnCombatModeChanged;

        if (equipment != null)
        {
            equipment.OnEquipmentChanged -= PublishWeapon;
            equipment.IsEquipmentInitialized.OnValueChanged -= OnEquipmentInitialized;
        }

        SetVisible(false);
        base.OnNetworkDespawn();
    }

    // ---------- EQUIPPED WEAPON (server publishes, everyone shows) ----------
    private void OnEquipmentInitialized(bool previous, bool current) => PublishWeapon();

    private void PublishWeapon()
    {
        if (!IsServer || !IsSpawned || equipment == null) return;

        FixedString128Bytes id = default;

        if (equipment.IsEquipmentInitialized.Value && equipment.GetEquippedWeaponData() != null &&
            equipment.GetEquippedWeaponData().weaponType == WeaponType.Sword)
        {
            ItemInstance weapon = equipment.GetEquippedWeapon();
            if (weapon != null && !string.IsNullOrEmpty(weapon.itemId))
                id = new FixedString128Bytes(weapon.itemId);
        }

        if (!equippedWeaponId.Value.Equals(id))
            equippedWeaponId.Value = id;
    }

    private void OnWeaponChanged(FixedString128Bytes previous, FixedString128Bytes current)
    {
        RefreshVisibility();
    }

    private void OnCombatModeChanged(bool active) => RefreshVisibility();

    private void RefreshVisibility()
    {
        SetVisible(HasWeapon && (modernCombat == null || modernCombat.IsCombatModeActive));
    }

    private void SetVisible(bool visible)
    {
        if (renderers == null) return;

        foreach (var r in renderers)
            if (r != null) r.enabled = visible;

        if (visible) snapToTarget = true; // appear next to the player, don't fly in
    }

    // ---------- API for the player script ----------
    /// <summary>Call every frame (or on change) from the player's controller, owner only.</summary>
    public void SetFacing(bool right)
    {
        if (IsOwner && facingRight.Value != right) facingRight.Value = right;
    }

    /// <summary>Call when the attack button is pressed (owner only).</summary>
    public void TryAttack()
    {
        if (modernCombat != null || !IsOwner || !HasWeapon || Time.time < localNextAttack) return;
        localNextAttack = Time.time + cooldown;
        AttackServerRpc(facingRight.Value);
    }

    // Visual-only callback from the new host-authoritative combat system.
    public void PlayCombatAnimation(Vector2 aim, float duration)
    {
        if (!IsClient || !IsSpawned || !HasWeapon) return;
        presentationFacingRight = aim.x >= 0f;
        presentationAttack = true;
        attackEndTime = Time.time + Mathf.Max(.05f, duration);
        if (animator == null || string.IsNullOrEmpty(attackTrigger)) return;
        foreach (var p in animator.parameters)
            if (p.type == AnimatorControllerParameterType.Trigger && p.name == attackTrigger)
            { animator.SetTrigger(attackTrigger); break; }
    }

    // ---------- NETWORK ----------
    [ServerRpc]
    private void AttackServerRpc(bool right)
    {
        if (modernCombat != null || Time.time < serverNextAttack) return;
        if (!CanServerAttack(out float weaponDamage)) return;

        serverNextAttack = Time.time + cooldown;

        PlayAttackClientRpc();
        StartCoroutine(ServerHitRoutine(right, weaponDamage));
    }

    // Everything that decides whether a swing is allowed lives on the server
    private bool CanServerAttack(out float weaponDamage)
    {
        weaponDamage = 0f;

        if (equipment == null || stats == null) return false;
        if (!equipment.IsEquipmentInitialized.Value) return false;
        if (!IsAttackerAlive()) return false;
        if (transitionLock != null && transitionLock.IsLocked.Value) return false;
        if (equipment.GetEquippedWeaponData() == null || equipment.GetEquippedWeaponData().weaponType != WeaponType.Sword) return false;

        weaponDamage = equipment.GetWeaponDamage(); // snapshot: swapping weapons mid-swing changes nothing
        return weaponDamage > 0f;
    }

    private bool IsAttackerAlive()
    {
        return stats != null &&
               stats.IsInitialized.Value &&
               stats.IsAlive &&
               !stats.IsDowned &&
               !stats.IsPermanentlyDead;
    }

    [ClientRpc]
    private void PlayAttackClientRpc()
    {
        attackEndTime = Time.time + totalDuration;
        if (animator != null) animator.SetTrigger(attackTrigger);
    }

    private IEnumerator ServerHitRoutine(bool right, float weaponDamage)
    {
        yield return new WaitForSeconds(hitDelay);

        var alreadyHit = new HashSet<IDamageable>();
        float end = Time.time + hitWindow;

        do
        {
            if (!IsAttackerAlive()) yield break; // died / got downed mid-swing

            var cols = Physics2D.OverlapBoxAll(HitCenter(right), hitBoxSize, 0f, hitMask);
            foreach (var c in cols)
            {
                var dmg = c.GetComponentInParent<IDamageable>();
                if (dmg == null || !alreadyHit.Add(dmg)) continue;
                dmg.TakeDamage(new DamageInfo(weaponDamage, damageType, NetworkObject.gameObject));
            }
            yield return new WaitForFixedUpdate();
        }
        while (Time.time < end);
    }

    private Vector2 HitCenter(bool right)
    {
        bool mirror = right == spriteFacesLeft;
        float x = mirror ? -hitBoxOffset.x : hitBoxOffset.x;
        return (Vector2)transform.position + new Vector2(x, hitBoxOffset.y);
    }

    // ---------- HOVER (all machines) ----------
    private void LateUpdate()
    {
        if (!IsSpawned || !HasWeapon || (modernCombat != null && !modernCombat.IsCombatModeActive)) return;
        bool attacking = Time.time < attackEndTime;
        if (!attacking) presentationAttack = false;
        bool right = presentationAttack ? presentationFacingRight : facingRight.Value;
        bool mirror = right == spriteFacesLeft;

        bobWeight = Mathf.MoveTowards(bobWeight, attacking ? 0f : 1f, Time.deltaTime * 8f);
        float bob = Mathf.Sin(Time.time * bobSpeed) * bobAmplitude * bobWeight;

        float x = mirror ? -hoverOffset.x : hoverOffset.x;
        Vector3 target = transform.position + new Vector3(x, hoverOffset.y + bob, 0f);

        if (visual == null || visual == transform) return;
        if (snapToTarget)
        {
            visual.position = target;
            followVelocity = Vector3.zero;
            snapToTarget = false;
        }
        else
        {
            visual.position = Vector3.SmoothDamp(visual.position, target, ref followVelocity, followSmoothTime);
        }

        // Flip AFTER the Animator, so clips cannot override it
        Vector3 s = visual.localScale;
        s.x = Mathf.Abs(s.x) * (mirror ? -1f : 1f);
        visual.localScale = s;
    }

    // ---------- GIZMOS ----------
    private void OnDrawGizmosSelected()
    {
        Vector2 p = transform.position;
        Gizmos.color = Color.cyan; // box for the art direction
        Gizmos.DrawWireCube(p + hitBoxOffset, hitBoxSize);
        Gizmos.color = Color.magenta; // mirrored box
        Gizmos.DrawWireCube(p + new Vector2(-hitBoxOffset.x, hitBoxOffset.y), hitBoxSize);
    }
}
