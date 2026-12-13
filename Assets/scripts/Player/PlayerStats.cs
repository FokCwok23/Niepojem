using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(PlayerEquipment))]
public class PlayerStats : NetworkBehaviour
{
    [Header("Stamina Regeneration")]
    [SerializeField, Min(0f)]
    private float staminaRegenRate = 15f;

    [SerializeField, Min(0f)]
    private float staminaRegenDelay = 1f;

    private float lastStaminaUseTime;
    private float staminaRegenBuffer;

    private PlayerEquipment equipment;

    private CharacterStats baseStats =
        new CharacterStats();

    // ==============================
    // PRIMARY STATISTICS
    // ==============================

    public NetworkVariable<int> Strength = new(0);
    public NetworkVariable<int> Dexterity = new(0);
    public NetworkVariable<int> Intelligence = new(0);
    public NetworkVariable<int> Vitality = new(0);
    public NetworkVariable<int> Luck = new(0);

    // ==============================
    // BASE STATISTICS
    // ==============================

    public NetworkVariable<int> BaseStrength = new(0);
    public NetworkVariable<int> BaseDexterity = new(0);
    public NetworkVariable<int> BaseIntelligence = new(0);
    public NetworkVariable<int> BaseVitality = new(0);
    public NetworkVariable<int> BaseLuck = new(0);

    // ==============================
    // EQUIPMENT BONUSES
    // ==============================

    public NetworkVariable<int> EquipmentStrength = new(0);
    public NetworkVariable<int> EquipmentDexterity = new(0);
    public NetworkVariable<int> EquipmentIntelligence = new(0);
    public NetworkVariable<int> EquipmentVitality = new(0);
    public NetworkVariable<int> EquipmentLuck = new(0);

    // ==============================
    // HEALTH
    // ==============================

    public NetworkVariable<int> MaxHealth = new(0);
    public NetworkVariable<int> CurrentHealth = new(0);

    // ==============================
    // MANA
    // ==============================

    public NetworkVariable<int> MaxMana = new(0);
    public NetworkVariable<int> CurrentMana = new(0);

    // ==============================
    // STAMINA
    // ==============================

    public NetworkVariable<int> MaxStamina = new(0);
    public NetworkVariable<int> CurrentStamina = new(0);

    // ==============================
    // DEFENSIVE STATISTICS
    // ==============================

    public NetworkVariable<int> Armor = new(0);
    public NetworkVariable<int> MagicResistance = new(0);

    // ==============================
    // CHARACTER STATE
    // ==============================

    public NetworkVariable<PlayerLifeState> LifeState =
        new(PlayerLifeState.Alive);

    public NetworkVariable<bool> IsDead = new(false);

    public NetworkVariable<bool> IsInitialized = new(false);

    public bool IsAlive =>
        LifeState.Value == PlayerLifeState.Alive;

    public bool IsDowned =>
        LifeState.Value == PlayerLifeState.Downed;

    public bool IsPermanentlyDead =>
        LifeState.Value == PlayerLifeState.Dead;

    // ==============================
    // UNITY LIFECYCLE
    // ==============================

    private void Awake()
    {
        equipment = GetComponent<PlayerEquipment>();
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (!IsServer)
            return;

        if (equipment != null)
        {
            equipment.OnEquipmentChanged +=
                HandleEquipmentChanged;
        }

        lastStaminaUseTime = Time.time;
        staminaRegenBuffer = 0f;
    }

    public override void OnNetworkDespawn()
    {
        if (equipment != null)
        {
            equipment.OnEquipmentChanged -=
                HandleEquipmentChanged;
        }

        if (IsServer)
        {
            IsInitialized.Value = false;
        }

        baseStats = new CharacterStats();

        staminaRegenBuffer = 0f;
        lastStaminaUseTime = 0f;

        base.OnNetworkDespawn();
    }

    // ==============================
    // INITIALIZATION
    // ==============================

    public void InitializeStats(
        CharacterStats stats,
        CharacterData character = null)
    {
        if (!IsServer ||
            !IsSpawned ||
            stats == null ||
            IsInitialized.Value)
            return;

        SetBaseStats(stats);

        RecalculateTotalStats();

        CurrentHealth.Value =
            character != null &&
            character.hasSavedResources

            ? Mathf.Clamp(
                character.savedHealth,
                1,
                MaxHealth.Value
            )

            : MaxHealth.Value;

        CurrentMana.Value =
            character != null &&
            character.hasSavedResources

            ? Mathf.Clamp(
                character.savedMana,
                0,
                MaxMana.Value
            )

            : MaxMana.Value;

        CurrentStamina.Value =
            MaxStamina.Value;

        LifeState.Value =
            PlayerLifeState.Alive;

        IsDead.Value = false;

        lastStaminaUseTime = Time.time;
        staminaRegenBuffer = 0f;

        IsInitialized.Value = true;
    }

    // ==============================
    // BASE STATISTICS
    // ==============================

    private void SetBaseStats(CharacterStats stats)
    {
        if (stats == null)
            return;

        baseStats = new CharacterStats(
            Mathf.Max(0, stats.strength),
            Mathf.Max(0, stats.dexterity),
            Mathf.Max(0, stats.intelligence),
            Mathf.Max(0, stats.vitality),
            Mathf.Max(0, stats.luck)
        );

        BaseStrength.Value =
            baseStats.strength;

        BaseDexterity.Value =
            baseStats.dexterity;

        BaseIntelligence.Value =
            baseStats.intelligence;

        BaseVitality.Value =
            baseStats.vitality;

        BaseLuck.Value =
            baseStats.luck;
    }

    public CharacterStats GetBaseStats()
    {
        return new CharacterStats(
            BaseStrength.Value,
            BaseDexterity.Value,
            BaseIntelligence.Value,
            BaseVitality.Value,
            BaseLuck.Value
        );
    }

    public CharacterStats GetEquipmentStats()
    {
        return new CharacterStats(
            EquipmentStrength.Value,
            EquipmentDexterity.Value,
            EquipmentIntelligence.Value,
            EquipmentVitality.Value,
            EquipmentLuck.Value
        );
    }

    public CharacterStats GetTotalStats()
    {
        return new CharacterStats(
            Strength.Value,
            Dexterity.Value,
            Intelligence.Value,
            Vitality.Value,
            Luck.Value
        );
    }

    // ==============================
    // LEVEL UP / STAT ALLOCATION
    // ==============================

    public void RefreshProgressionStats(
        CharacterStats stats)
    {
        if (!IsServer ||
            !IsSpawned ||
            !IsInitialized.Value ||
            stats == null ||
            IsPermanentlyDead)
            return;

        SetBaseStats(stats);

        RecalculateTotalStats();
    }

    // ==============================
    // EQUIPMENT INTEGRATION
    // ==============================

    private void HandleEquipmentChanged()
    {
        RefreshEquipmentStats();
    }

    public void RefreshEquipmentStats()
    {
        if (!IsServer ||
            !IsSpawned ||
            !IsInitialized.Value)
            return;

        RecalculateTotalStats();
    }

    // ==============================
    // TOTAL STAT CALCULATION
    // ==============================

    private void RecalculateTotalStats()
    {
        if (!IsServer || !IsSpawned)
            return;

        CharacterStats bonuses =
            new CharacterStats();

        int totalArmor = 0;
        int totalMagicResistance = 0;

        if (equipment != null &&
            equipment.IsSpawned &&
            equipment.IsEquipmentInitialized.Value &&
            !IsPermanentlyDead)
        {
            bonuses =
                equipment.GetTotalStatBonuses();

            totalArmor =
                equipment.GetTotalArmor();

            totalMagicResistance =
                equipment.GetTotalMagicResistance();
        }

        EquipmentStrength.Value =
            bonuses.strength;

        EquipmentDexterity.Value =
            bonuses.dexterity;

        EquipmentIntelligence.Value =
            bonuses.intelligence;

        EquipmentVitality.Value =
            bonuses.vitality;

        EquipmentLuck.Value =
            bonuses.luck;

        Strength.Value = CombineStat(
            baseStats.strength,
            bonuses.strength
        );

        Dexterity.Value = CombineStat(
            baseStats.dexterity,
            bonuses.dexterity
        );

        Intelligence.Value = CombineStat(
            baseStats.intelligence,
            bonuses.intelligence
        );

        Vitality.Value = CombineStat(
            baseStats.vitality,
            bonuses.vitality
        );

        Luck.Value = CombineStat(
            baseStats.luck,
            bonuses.luck
        );

        Armor.Value =
            Mathf.Max(0, totalArmor);

        MagicResistance.Value =
            Mathf.Max(0, totalMagicResistance);

        MaxHealth.Value = CalculateResource(
            100,
            Vitality.Value,
            10
        );

        MaxMana.Value = CalculateResource(
            50,
            Intelligence.Value,
            5
        );

        MaxStamina.Value = CalculateResource(
            100,
            Vitality.Value,
            5
        );

        // Do not refill resources after
        // equipping or removing an item.

        CurrentHealth.Value =
            Mathf.Clamp(
                CurrentHealth.Value,
                0,
                MaxHealth.Value
            );

        CurrentMana.Value =
            Mathf.Clamp(
                CurrentMana.Value,
                0,
                MaxMana.Value
            );

        CurrentStamina.Value =
            Mathf.Clamp(
                CurrentStamina.Value,
                0,
                MaxStamina.Value
            );

        if (IsDowned || IsPermanentlyDead)
        {
            CurrentHealth.Value = 0;
        }
    }

    private static int CombineStat(
        int baseValue,
        int bonus)
    {
        long result =
            (long)baseValue + bonus;

        return (int)System.Math.Max(
            0L,
            System.Math.Min(
                int.MaxValue,
                result
            )
        );
    }

    private static int CalculateResource(
        int baseValue,
        int stat,
        int multiplier)
    {
        long result =
            (long)baseValue +
            (long)stat * multiplier;

        return (int)System.Math.Max(
            1L,
            System.Math.Min(
                int.MaxValue,
                result
            )
        );
    }

    // ==============================
    // DAMAGE
    // ==============================

    public void ApplyDamage(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            amount <= 0)
            return;

        CurrentHealth.Value =
            Mathf.Max(
                0,
                CurrentHealth.Value - amount
            );

        Debug.Log(
            $"[Damage] {gameObject.name} " +
            $"received {amount} damage. " +
            $"HP: {CurrentHealth.Value}/" +
            $"{MaxHealth.Value}"
        );

        if (CurrentHealth.Value <= 0)
        {
            EnterDownedState();
        }
    }

    // ==============================
    // DOWNED STATE
    // ==============================

    private void EnterDownedState()
    {
        if (!IsServer || !IsAlive)
            return;

        CurrentHealth.Value = 0;

        LifeState.Value =
            PlayerLifeState.Downed;

        IsDead.Value = true;

        Debug.Log(
            "[PlayerStats] Player is downed!"
        );
    }

    // ==============================
    // REVIVE
    // ==============================

    public bool Revive(
        float healthPercentage = 0.25f)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsDowned)
            return false;

        if (float.IsNaN(healthPercentage) ||
            float.IsInfinity(healthPercentage))
            return false;

        healthPercentage =
            Mathf.Clamp01(healthPercentage);

        CurrentHealth.Value =
            Mathf.Clamp(
                Mathf.CeilToInt(
                    MaxHealth.Value *
                    healthPercentage
                ),
                1,
                MaxHealth.Value
            );

        LifeState.Value =
            PlayerLifeState.Alive;

        IsDead.Value = false;

        lastStaminaUseTime = Time.time;
        staminaRegenBuffer = 0f;

        Debug.Log(
            "[PlayerStats] Player revived! HP: " +
            CurrentHealth.Value
        );

        return true;
    }

    // ==============================
    // PERMANENT DEATH
    // ==============================

    public void PermanentDeath()
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsDowned)
            return;

        CurrentHealth.Value = 0;

        LifeState.Value =
            PlayerLifeState.Dead;

        IsDead.Value = true;

        Debug.Log(
            "[PlayerStats] Permanent death!"
        );
    }

    // ==============================
    // HEALING
    // ==============================

    public void Heal(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            amount <= 0)
            return;

        CurrentHealth.Value +=
            Mathf.Min(
                amount,
                MaxHealth.Value -
                CurrentHealth.Value
            );
    }

    // ==============================
    // MANA CONSUMPTION
    // ==============================

    public bool UseMana(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            amount <= 0)
            return false;

        if (CurrentMana.Value < amount)
            return false;

        CurrentMana.Value -= amount;

        return true;
    }

    // ==============================
    // MANA RESTORATION
    // ==============================

    public void RestoreMana(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            amount <= 0)
            return;

        CurrentMana.Value +=
            Mathf.Min(
                amount,
                MaxMana.Value -
                CurrentMana.Value
            );
    }

    // ==============================
    // STAMINA CONSUMPTION
    // ==============================

    public bool UseStamina(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            amount <= 0)
            return false;

        if (CurrentStamina.Value < amount)
            return false;

        CurrentStamina.Value -= amount;

        lastStaminaUseTime = Time.time;
        staminaRegenBuffer = 0f;

        return true;
    }

    // ==============================
    // STAMINA RESTORATION
    // ==============================

    public void RestoreStamina(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            amount <= 0)
            return;

        CurrentStamina.Value +=
            Mathf.Min(
                amount,
                MaxStamina.Value -
                CurrentStamina.Value
            );
    }

    // ==============================
    // PASSIVE REGENERATION
    // ==============================

    private void Update()
    {
        if (!IsSpawned ||
            !IsServer ||
            !IsInitialized.Value ||
            !IsAlive)
            return;

        RegenerateStamina();
    }

    private void RegenerateStamina()
    {
        if (CurrentStamina.Value >= MaxStamina.Value)
        {
            staminaRegenBuffer = 0f;
            return;
        }

        if (Time.time - lastStaminaUseTime <
            staminaRegenDelay)
            return;

        staminaRegenBuffer +=
            staminaRegenRate * Time.deltaTime;

        int amount =
            Mathf.FloorToInt(staminaRegenBuffer);

        if (amount > 0)
        {
            RestoreStamina(amount);

            staminaRegenBuffer -= amount;
        }
    }
}