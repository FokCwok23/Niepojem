using System;
using UnityEngine;
using Unity.Netcode;
using Unity.Collections;

[RequireComponent(typeof(PlayerEquipment))]
public class PlayerEquipmentVisuals : NetworkBehaviour
{
    [Header("References")]
    [SerializeField] private ItemDatabase database;

    [Header("Character Renderers")]
    [SerializeField] private SpriteRenderer bodyRenderer;
    [SerializeField] private SpriteRenderer helmetRenderer;
    [SerializeField] private SpriteRenderer chestplateRenderer;
    [SerializeField] private SpriteRenderer leggingsRenderer;
    [SerializeField] private SpriteRenderer weaponRenderer;

    [Header("Visual Settings")]
    [SerializeField] private bool followBodyFlip = true;

    private PlayerEquipment equipment;
    private PlayerCombat2D combat;

    private NetworkVariable<FixedString128Bytes> helmetId =
        new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    private NetworkVariable<FixedString128Bytes> chestplateId =
        new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    private NetworkVariable<FixedString128Bytes> leggingsId =
        new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    private NetworkVariable<FixedString128Bytes> weaponId =
        new(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    private NetworkVariable<bool> facingLeft =
        new(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner
        );

    private Vector3 helmetBasePosition;
    private Vector3 chestplateBasePosition;
    private Vector3 leggingsBasePosition;
    private Vector3 weaponBasePosition;

    private Quaternion helmetBaseRotation;
    private Quaternion chestplateBaseRotation;
    private Quaternion leggingsBaseRotation;
    private Quaternion weaponBaseRotation;

    private Vector3 helmetBaseScale;
    private Vector3 chestplateBaseScale;
    private Vector3 leggingsBaseScale;
    private Vector3 weaponBaseScale;

    private bool referencesValid;

    // ==============================
    // INITIALIZATION
    // ==============================

    private void Awake()
    {
        equipment = GetComponent<PlayerEquipment>();
        combat = GetComponent<PlayerCombat2D>();

        if (database == null && equipment != null)
            database = equipment.Database;

        referencesValid =
            equipment != null &&
            database != null &&
            bodyRenderer != null &&
            helmetRenderer != null &&
            chestplateRenderer != null &&
            leggingsRenderer != null &&
            weaponRenderer != null;

        if (!referencesValid)
        {
            Debug.LogError(
                "[EquipmentVisuals] Missing references!",
                this
            );

            return;
        }

        CacheBaseTransforms();
        ClearVisuals();
    }

    private void CacheBaseTransforms()
    {
        helmetBasePosition =
            helmetRenderer.transform.localPosition;

        chestplateBasePosition =
            chestplateRenderer.transform.localPosition;

        leggingsBasePosition =
            leggingsRenderer.transform.localPosition;

        weaponBasePosition =
            weaponRenderer.transform.localPosition;

        helmetBaseRotation =
            helmetRenderer.transform.localRotation;

        chestplateBaseRotation =
            chestplateRenderer.transform.localRotation;

        leggingsBaseRotation =
            leggingsRenderer.transform.localRotation;

        weaponBaseRotation =
            weaponRenderer.transform.localRotation;

        helmetBaseScale =
            helmetRenderer.transform.localScale;

        chestplateBaseScale =
            chestplateRenderer.transform.localScale;

        leggingsBaseScale =
            leggingsRenderer.transform.localScale;

        weaponBaseScale =
            weaponRenderer.transform.localScale;
    }

    // ==============================
    // NETWORK LIFECYCLE
    // ==============================

    public override void OnNetworkSpawn()
    {
        if (!referencesValid)
            return;

        helmetId.OnValueChanged += OnVisualChanged;

        chestplateId.OnValueChanged += OnVisualChanged;

        leggingsId.OnValueChanged += OnVisualChanged;

        weaponId.OnValueChanged += OnVisualChanged;
        if (combat != null) combat.CombatModeChanged += OnCombatModeChanged;

        facingLeft.OnValueChanged += OnFacingChanged;

        if (IsServer)
        {
            equipment.OnEquipmentChanged +=
                PublishEquipmentVisuals;

            equipment.IsEquipmentInitialized.OnValueChanged +=
                OnEquipmentInitialized;

            PublishEquipmentVisuals();
        }

        if (IsOwner && followBodyFlip)
        {
            facingLeft.Value = bodyRenderer.flipX;
        }

        RefreshVisuals();
    }

    public override void OnNetworkDespawn()
    {
        helmetId.OnValueChanged -= OnVisualChanged;

        chestplateId.OnValueChanged -= OnVisualChanged;

        leggingsId.OnValueChanged -= OnVisualChanged;

        weaponId.OnValueChanged -= OnVisualChanged;
        if (combat != null) combat.CombatModeChanged -= OnCombatModeChanged;

        facingLeft.OnValueChanged -= OnFacingChanged;

        if (equipment != null)
        {
            equipment.OnEquipmentChanged -=
                PublishEquipmentVisuals;

            equipment.IsEquipmentInitialized.OnValueChanged -=
                OnEquipmentInitialized;
        }

        ClearVisuals();

        base.OnNetworkDespawn();
    }

    // ==============================
    // EQUIPMENT SYNCHRONIZATION
    // ==============================

    private void OnEquipmentInitialized(
        bool previous,
        bool current)
    {
        PublishEquipmentVisuals();
    }

    private void PublishEquipmentVisuals()
    {
        if (!IsServer ||
            !IsSpawned ||
            equipment == null)
            return;

        if (!equipment.IsEquipmentInitialized.Value)
        {
            helmetId.Value = default;
            chestplateId.Value = default;
            leggingsId.Value = default;
            weaponId.Value = default;

            return;
        }

        helmetId.Value = GetEquippedItemId(
            EquipmentSlot.Helmet
        );

        chestplateId.Value = GetEquippedItemId(
            EquipmentSlot.Chestplate
        );

        leggingsId.Value = GetEquippedItemId(
            EquipmentSlot.Leggings
        );

        weaponId.Value = GetEquippedItemId(
            EquipmentSlot.Weapon
        );

        RefreshVisuals();
    }

    private FixedString128Bytes GetEquippedItemId(
        EquipmentSlot slot)
    {
        InventorySlotNetworkData data =
            equipment.GetSyncedSlot(slot);

        if (data.IsEmpty)
            return default;

        return data.ItemId;
    }

    private void OnVisualChanged(
        FixedString128Bytes previous,
        FixedString128Bytes current)
    {
        RefreshVisuals();
    }

    // ==============================
    // CHARACTER DIRECTION
    // ==============================

    private void LateUpdate()
    {
        if (!IsSpawned ||
            !referencesValid ||
            !followBodyFlip)
            return;

        if (IsOwner)
        {
            bool currentFacing =
                bodyRenderer.flipX;

            if (facingLeft.Value != currentFacing)
            {
                facingLeft.Value = currentFacing;
            }
        }
        else
        {
            bodyRenderer.flipX =
                facingLeft.Value;
        }

        ApplyFacingDirection();
    }

    private void OnFacingChanged(
        bool previous,
        bool current)
    {
        ApplyFacingDirection();
    }

    private bool IsFacingLeft()
    {
        if (!followBodyFlip)
            return false;

        if (IsOwner && bodyRenderer != null)
            return bodyRenderer.flipX;

        return facingLeft.Value;
    }

    private void ApplyFacingDirection()
    {
        if (!referencesValid ||
            !followBodyFlip)
            return;

        bool flip = IsFacingLeft();

        helmetRenderer.flipX = flip;
        chestplateRenderer.flipX = flip;
        leggingsRenderer.flipX = flip;
        weaponRenderer.flipX = flip;

        ApplyArmorTransform(
            helmetRenderer,
            helmetId.Value,
            helmetBasePosition,
            helmetBaseRotation,
            helmetBaseScale
        );

        ApplyArmorTransform(
            chestplateRenderer,
            chestplateId.Value,
            chestplateBasePosition,
            chestplateBaseRotation,
            chestplateBaseScale
        );

        ApplyArmorTransform(
            leggingsRenderer,
            leggingsId.Value,
            leggingsBasePosition,
            leggingsBaseRotation,
            leggingsBaseScale
        );

        ApplyWeaponTransform();
    }

    // ==============================
    // REFRESH VISUALS
    // ==============================

    public void RefreshVisuals()
    {
        if (!referencesValid)
            return;

        RefreshArmor(
            helmetRenderer,
            helmetId.Value,
            EquipmentSlot.Helmet
        );

        RefreshArmor(
            chestplateRenderer,
            chestplateId.Value,
            EquipmentSlot.Chestplate
        );

        RefreshArmor(
            leggingsRenderer,
            leggingsId.Value,
            EquipmentSlot.Leggings
        );

        RefreshWeapon();

        ApplyFacingDirection();
    }

    private void RefreshArmor(
        SpriteRenderer renderer,
        FixedString128Bytes itemId,
        EquipmentSlot slot)
    {
        ArmorData armor =
            GetItemData(itemId) as ArmorData;

        if (armor == null ||
            armor.equippedSprite == null ||
            !EquipmentSlotValidator.CanEquip(
                armor,
                slot))
        {
            renderer.sprite = null;
            renderer.enabled = false;

            return;
        }

        renderer.sprite = armor.equippedSprite;
        renderer.enabled = true;
    }

    private void OnCombatModeChanged(bool active)
    {
        if (!referencesValid || !IsSpawned) return;
        RefreshWeapon();
        ApplyWeaponTransform();
    }

    private void RefreshWeapon()
    {
        if (combat != null && !combat.IsCombatModeActive)
        {
            weaponRenderer.enabled = false;
            weaponRenderer.sprite = null;
            return;
        }
        WeaponData weapon =
            GetItemData(weaponId.Value) as WeaponData;

        if (weapon == null ||
            weapon.equippedSprite == null)
        {
            weaponRenderer.sprite = null;
            weaponRenderer.enabled = false;

            return;
        }

        weaponRenderer.sprite =
            weapon.equippedSprite;

        weaponRenderer.enabled = true;
    }

    private ItemData GetItemData(
        FixedString128Bytes itemId)
    {
        if (database == null ||
            itemId.Length == 0)
            return null;

        return database.GetItem(
            itemId.ToString()
        );
    }

    // ==============================
    // ARMOR TRANSFORMS
    // ==============================

    private void ApplyArmorTransform(
        SpriteRenderer renderer,
        FixedString128Bytes itemId,
        Vector3 basePosition,
        Quaternion baseRotation,
        Vector3 baseScale)
    {
        if (!renderer.enabled)
            return;

        ArmorData armor =
            GetItemData(itemId) as ArmorData;

        if (armor == null)
            return;

        ApplyTransform(
            renderer.transform,
            basePosition,
            baseRotation,
            baseScale,
            armor.equippedOffset,
            armor.equippedRotation,
            armor.equippedScale
        );
    }

    // ==============================
    // WEAPON TRANSFORM
    // ==============================

    private void ApplyWeaponTransform()
    {
        if (!weaponRenderer.enabled)
            return;

        WeaponData weapon =
            GetItemData(weaponId.Value) as WeaponData;

        if (weapon == null)
            return;

        ApplyTransform(
            weaponRenderer.transform,
            weaponBasePosition,
            weaponBaseRotation,
            weaponBaseScale,
            weapon.equippedOffset,
            weapon.equippedRotation,
            weapon.equippedScale
        );
    }

    private void ApplyTransform(
        Transform target,
        Vector3 basePosition,
        Quaternion baseRotation,
        Vector3 baseScale,
        Vector2 offset,
        float rotation,
        Vector2 scale)
    {
        bool flip = IsFacingLeft();

        float direction = flip ? -1f : 1f;

        target.localPosition = new Vector3(
            (basePosition.x + offset.x) * direction,
            basePosition.y + offset.y,
            basePosition.z
        );

        target.localRotation =
            Quaternion.Euler(
                0f,
                0f,
                (baseRotation.eulerAngles.z + rotation)
                    * direction
            );

        target.localScale = new Vector3(
            baseScale.x * scale.x,
            baseScale.y * scale.y,
            baseScale.z
        );
    }

    // ==============================
    // CLEAR VISUALS
    // ==============================

    private void ClearVisuals()
    {
        ClearRenderer(helmetRenderer);
        ClearRenderer(chestplateRenderer);
        ClearRenderer(leggingsRenderer);
        ClearRenderer(weaponRenderer);
    }

    private void ClearRenderer(
        SpriteRenderer renderer)
    {
        if (renderer == null)
            return;

        renderer.sprite = null;
        renderer.enabled = false;
    }
}