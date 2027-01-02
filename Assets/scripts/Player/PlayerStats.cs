using UnityEngine;
using Unity.Netcode;
using Unity.Collections;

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

    private CharacterStats baseStats = new CharacterStats();

    [Header("Combat balance")]
    [SerializeField] private CombatBalanceProfile balance;
    private CombatBalanceProfile fallbackBalance;
    private PlayerSkillBook skills;
    private CombatModifierSet modifiers = new CombatModifierSet();
    private CharacterData initializingCharacter;
    private float nextDerivedRefresh;
    public readonly NetworkVariable<float> PhysicalPower = new();
    public readonly NetworkVariable<float> ArmorPenetration = new();
    public readonly NetworkVariable<float> KnockbackResistance = new();
    public readonly NetworkVariable<float> AttackSpeed = new();
    public readonly NetworkVariable<float> CriticalChance = new();
    public readonly NetworkVariable<float> CriticalDamage = new();
    public readonly NetworkVariable<float> MagicPower = new();
    public readonly NetworkVariable<float> HealingPower = new();
    public readonly NetworkVariable<float> SummonPower = new();
    public readonly NetworkVariable<float> MovementMultiplier = new(1f);
    public readonly NetworkVariable<bool> CombatStunned = new(false);
    public readonly NetworkVariable<FixedString4096Bytes> VisibleStatuses = new(default,NetworkVariableReadPermission.Owner,NetworkVariableWritePermission.Server);
    public readonly NetworkVariable<int> FireResistance = new(), FrostResistance = new(), LightningResistance = new(),
        PoisonResistance = new(), HolyResistance = new(), ShadowResistance = new();
    public int UsableManaMax => Mathf.Max(0,MaxMana.Value-(skills!=null&&skills.Ready?skills.ReservedMana:0));
    public float CombatModifier(SkillModifierKind kind) => modifiers.Get(kind);
    public CombatResistances Resistances => new CombatResistances{physical=Armor.Value,magic=MagicResistance.Value,
        fire=FireResistance.Value,frost=FrostResistance.Value,lightning=LightningResistance.Value,
        poison=PoisonResistance.Value,holy=HolyResistance.Value,shadow=ShadowResistance.Value};

    // PRIMARY STATISTICS

    public NetworkVariable<int> Strength = new(0);
    public NetworkVariable<int> Dexterity = new(0);
    public NetworkVariable<int> Intelligence = new(0);
    public NetworkVariable<int> Vitality = new(0);
    public NetworkVariable<int> Precision = new(0);
    public NetworkVariable<int> Faith = new(0);

    // BASE STATISTICS

    public NetworkVariable<int> BaseStrength = new(0);
    public NetworkVariable<int> BaseDexterity = new(0);
    public NetworkVariable<int> BaseIntelligence = new(0);
    public NetworkVariable<int> BaseVitality = new(0);
    public NetworkVariable<int> BasePrecision = new(0);
    public NetworkVariable<int> BaseFaith = new(0);

    // EQUIPMENT BONUSES

    public NetworkVariable<int> EquipmentStrength = new(0);
    public NetworkVariable<int> EquipmentDexterity = new(0);
    public NetworkVariable<int> EquipmentIntelligence = new(0);
    public NetworkVariable<int> EquipmentVitality = new(0);
    public NetworkVariable<int> EquipmentPrecision = new(0);
    public NetworkVariable<int> EquipmentFaith = new(0);

    // HEALTH

    public NetworkVariable<int> MaxHealth = new(0);
    public NetworkVariable<int> CurrentHealth = new(0);

    // MANA

    public NetworkVariable<int> MaxMana = new(0);
    public NetworkVariable<int> CurrentMana = new(0);

    // STAMINA

    public NetworkVariable<int> MaxStamina = new(0);
    public NetworkVariable<int> CurrentStamina = new(0);

    // DEFENSIVE STATISTICS

    public NetworkVariable<int> Armor = new(0);
    public NetworkVariable<int> MagicResistance = new(0);

    // CHARACTER STATE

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

    // UNITY LIFECYCLE

    private void Awake()
    {
        equipment = GetComponent<PlayerEquipment>();
        skills = GetComponent<PlayerSkillBook>();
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
        if(fallbackBalance!=null)Destroy(fallbackBalance);
        fallbackBalance=null;

        staminaRegenBuffer = 0f;
        lastStaminaUseTime = 0f;

        base.OnNetworkDespawn();
    }

    // INITIALIZATION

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
        initializingCharacter=character;
        RecalculateTotalStats();
        initializingCharacter=null;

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

        CurrentStamina.Value = MaxStamina.Value;

        LifeState.Value = PlayerLifeState.Alive;
        IsDead.Value = false;

        lastStaminaUseTime = Time.time;
        staminaRegenBuffer = 0f;

        IsInitialized.Value = true;
    }

    // BASE STATISTICS

    private void SetBaseStats(CharacterStats stats)
    {
        if (stats == null)
            return;

        baseStats = new CharacterStats(
            Mathf.Max(0, stats.strength),
            Mathf.Max(0, stats.dexterity),
            Mathf.Max(0, stats.intelligence),
            Mathf.Max(0, stats.vitality),
            Mathf.Max(0, stats.precision),
            Mathf.Max(0, stats.faith)
        );

        BaseStrength.Value = baseStats.strength;
        BaseDexterity.Value = baseStats.dexterity;
        BaseIntelligence.Value = baseStats.intelligence;
        BaseVitality.Value = baseStats.vitality;
        BasePrecision.Value = baseStats.precision;
        BaseFaith.Value = baseStats.faith;
    }

    public CharacterStats GetBaseStats()
    {
        return new CharacterStats(
            BaseStrength.Value,
            BaseDexterity.Value,
            BaseIntelligence.Value,
            BaseVitality.Value,
            BasePrecision.Value,
            BaseFaith.Value
        );
    }

    public CharacterStats GetEquipmentStats()
    {
        return new CharacterStats(
            EquipmentStrength.Value,
            EquipmentDexterity.Value,
            EquipmentIntelligence.Value,
            EquipmentVitality.Value,
            EquipmentPrecision.Value,
            EquipmentFaith.Value
        );
    }

    public CharacterStats GetTotalStats()
    {
        return new CharacterStats(
            Strength.Value,
            Dexterity.Value,
            Intelligence.Value,
            Vitality.Value,
            Precision.Value,
            Faith.Value
        );
    }

    // LEVEL UP / STAT ALLOCATION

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

    // EQUIPMENT INTEGRATION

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

    // TOTAL STAT CALCULATION

    private void RecalculateTotalStats()
    {
        if (!IsServer || !IsSpawned)
            return;

        CharacterStats bonuses = equipment != null && equipment.IsSpawned && equipment.IsEquipmentInitialized.Value &&
            !IsPermanentlyDead ? equipment.GetTotalStatBonuses() ?? new CharacterStats() : new CharacterStats();
        modifiers = new CombatModifierSet();
        CombatResistances resist = default;
        if(!IsPermanentlyDead) CombatModifierSet.CollectEquipment(equipment,modifiers,ref resist);
        if(skills!=null)
        {
            if(initializingCharacter!=null)skills.CollectInitialPassives(modifiers,initializingCharacter);
            else skills.CollectModifiers(modifiers);
        }
        var status = GetComponent<CombatStatusRuntime>();
        if(status!=null) status.Collect(modifiers);
        float M(SkillModifierKind k)=>modifiers.Get(k);
        int Stat(int b,int e,SkillModifierKind k)=>CombineStat(CombineStat(b,e),Mathf.RoundToInt(M(k)));
        EquipmentStrength.Value=bonuses.strength; EquipmentDexterity.Value=bonuses.dexterity; EquipmentIntelligence.Value=bonuses.intelligence;
        EquipmentVitality.Value=bonuses.vitality; EquipmentPrecision.Value=bonuses.precision; EquipmentFaith.Value=bonuses.faith;
        Strength.Value=Stat(baseStats.strength,bonuses.strength,SkillModifierKind.StrengthFlat);
        Dexterity.Value=Stat(baseStats.dexterity,bonuses.dexterity,SkillModifierKind.DexterityFlat);
        Intelligence.Value=Stat(baseStats.intelligence,bonuses.intelligence,SkillModifierKind.IntelligenceFlat);
        Vitality.Value=Stat(baseStats.vitality,bonuses.vitality,SkillModifierKind.VitalityFlat);
        Precision.Value=Stat(baseStats.precision,bonuses.precision,SkillModifierKind.PrecisionFlat);
        Faith.Value=Stat(baseStats.faith,bonuses.faith,SkillModifierKind.FaithFlat);
        int Def(float value,SkillModifierKind k)=>SkillCatalog.Finite(value)?Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp(value+M(k),0,100000)),0,100000):0;
        Armor.Value=Def(resist.physical,SkillModifierKind.ArmorFlat);
        MagicResistance.Value=SkillCatalog.Finite(resist.magic)?Mathf.RoundToInt(Mathf.Clamp(resist.magic,0,100000)):0;
        FireResistance.Value=Def(resist.fire,SkillModifierKind.FireResistanceFlat);
        FrostResistance.Value=Def(resist.frost,SkillModifierKind.FrostResistanceFlat);
        LightningResistance.Value=Def(resist.lightning,SkillModifierKind.LightningResistanceFlat);
        PoisonResistance.Value=Def(resist.poison,SkillModifierKind.PoisonResistanceFlat);
        HolyResistance.Value=Def(resist.holy,SkillModifierKind.HolyResistanceFlat);
        ShadowResistance.Value=Def(resist.shadow,SkillModifierKind.ShadowResistanceFlat);
        if(balance==null && fallbackBalance==null)fallbackBalance=ScriptableObject.CreateInstance<CombatBalanceProfile>();
        var profile=balance!=null?balance:fallbackBalance;
        var t=GetTotalStats();
        float Derived(DerivedStatRule rule,SkillModifierKind k,float max)=>Mathf.Clamp((rule?.Evaluate(t)??0)+M(k),0,max);
        PhysicalPower.Value=Derived(profile.physicalPower,SkillModifierKind.PhysicalPowerPercent,1000);
        ArmorPenetration.Value=Derived(profile.armorPenetration,SkillModifierKind.ArmorPenetrationPercent,90);
        KnockbackResistance.Value=Derived(profile.knockbackResistance,SkillModifierKind.KnockbackResistancePercent,100);
        AttackSpeed.Value=Derived(profile.attackSpeed,SkillModifierKind.AttackSpeedPercent,500);
        CriticalChance.Value=Derived(profile.criticalChance,SkillModifierKind.CriticalChancePoints,100);
        CriticalDamage.Value=Derived(profile.criticalDamage,SkillModifierKind.CriticalDamagePoints,500);
        MagicPower.Value=Derived(profile.magicPower,SkillModifierKind.MagicPowerPercent,1000);
        HealingPower.Value=Derived(profile.healingPower,SkillModifierKind.HealingPowerPercent,1000);
        SummonPower.Value=Derived(profile.summonPower,SkillModifierKind.SummonPowerPercent,1000);
        MaxHealth.Value=CombatBalanceProfile.Resource(profile.health,t,M(SkillModifierKind.MaxHealthFlat),profile.extraResourceCap);
        MaxMana.Value=CombatBalanceProfile.Resource(profile.mana,t,M(SkillModifierKind.MaxManaFlat),profile.extraResourceCap);
        MaxStamina.Value=CombatBalanceProfile.Resource(profile.stamina,t,M(SkillModifierKind.MaxStaminaFlat),profile.extraResourceCap);
        CombatStunned.Value=status!=null&&status.Stunned;
        MovementMultiplier.Value=Mathf.Clamp(1+M(SkillModifierKind.MovementSpeedPercent)/100f,.05f,3f)*(status!=null?status.SpeedMultiplier:1f);
        var json=status!=null?status.VisibleJson():"";
        var snapshot=new FixedString4096Bytes(json);
        if(!VisibleStatuses.Value.Equals(snapshot))VisibleStatuses.Value=snapshot;

        // Do not refill resources after
        // equipping or removing an item.

        CurrentHealth.Value = Mathf.Clamp(
            CurrentHealth.Value,
            0,
            MaxHealth.Value
        );

        CurrentMana.Value = Mathf.Clamp(
            CurrentMana.Value,
            0,
            MaxMana.Value
        );

        CurrentStamina.Value = Mathf.Clamp(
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
        long result = (long)baseValue + bonus;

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

    // DAMAGE

    public void ApplyDamage(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            amount <= 0)
            return;

        CurrentHealth.Value = Mathf.Max(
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

    public void ApplyKnockback(Vector2 impulse)
    {
        if(!IsServer||!IsSpawned||!IsAlive||!SkillCatalog.Finite(impulse.x)||!SkillCatalog.Finite(impulse.y))return;
        impulse=Vector2.ClampMagnitude(impulse,30)*(1-Mathf.Clamp01(KnockbackResistance.Value/100f));
        KnockbackRpc(impulse);
    }
    [Rpc(SendTo.Owner,InvokePermission=RpcInvokePermission.Server)]
    private void KnockbackRpc(Vector2 impulse)
    {
        if(!IsOwner||!IsAlive)return;
        var movement=GetComponent<PlayerMovement>();
        if(movement!=null)movement.ApplyCombatKnockback(impulse);
    }

    // DOWNED STATE

    private void EnterDownedState()
    {
        if (!IsServer || !IsAlive)
            return;

        CurrentHealth.Value = 0;

        LifeState.Value = PlayerLifeState.Downed;
        IsDead.Value = true;

        Debug.Log(
            "[PlayerStats] Player is downed!"
        );
    }

    // REVIVE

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

        CurrentHealth.Value = Mathf.Clamp(
            Mathf.CeilToInt(
                MaxHealth.Value * healthPercentage
            ),
            1,
            MaxHealth.Value
        );

        LifeState.Value = PlayerLifeState.Alive;
        IsDead.Value = false;

        lastStaminaUseTime = Time.time;
        staminaRegenBuffer = 0f;

        Debug.Log(
            "[PlayerStats] Player revived! HP: " +
            CurrentHealth.Value
        );

        return true;
    }

    // PERMANENT DEATH

    public void PermanentDeath()
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsDowned)
            return;

        CurrentHealth.Value = 0;

        LifeState.Value = PlayerLifeState.Dead;
        IsDead.Value = true;

        Debug.Log(
            "[PlayerStats] Permanent death!"
        );
    }

    // HEALING

    public void Heal(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            amount <= 0)
            return;

        CurrentHealth.Value += Mathf.Min(
            amount,
            MaxHealth.Value - CurrentHealth.Value
        );
    }

    // MANA CONSUMPTION

    public bool UseMana(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            CombatStunned.Value ||
            amount <= 0)
            return false;

        if (CurrentMana.Value < amount)
            return false;

        CurrentMana.Value -= amount;

        return true;
    }

    // MANA RESTORATION

    public void RestoreMana(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            amount <= 0)
            return;

        CurrentMana.Value += Mathf.Min(
            amount,
            Mathf.Max(0, UsableManaMax - CurrentMana.Value)
        );
    }

    // STAMINA CONSUMPTION

    public bool UseStamina(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            CombatStunned.Value ||
            amount <= 0)
            return false;

        if (CurrentStamina.Value < amount)
            return false;

        CurrentStamina.Value -= amount;

        lastStaminaUseTime = Time.time;
        staminaRegenBuffer = 0f;

        return true;
    }

    // STAMINA RESTORATION

    public void RestoreStamina(int amount)
    {
        if (!IsServer ||
            !IsInitialized.Value ||
            !IsAlive ||
            amount <= 0)
            return;

        CurrentStamina.Value += Mathf.Min(
            amount,
            MaxStamina.Value - CurrentStamina.Value
        );
    }

    // PASSIVE REGENERATION

    private void Update()
    {
        if (!IsSpawned ||
            !IsServer ||
            !IsInitialized.Value ||
            !IsAlive)
            return;

        if (Time.unscaledTime >= nextDerivedRefresh)
        {
            if(skills!=null)skills.EnsureServerProgress();
            nextDerivedRefresh=Time.unscaledTime+.15f;
            RecalculateTotalStats();
        }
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

        int amount = Mathf.FloorToInt(
            staminaRegenBuffer
        );

        if (amount > 0)
        {
            RestoreStamina(amount);

            staminaRegenBuffer -= amount;
        }
    }
}