using UnityEngine;
using Unity.Netcode;

public class PlayerStats : NetworkBehaviour
{
    [Header("Stamina Regeneration")]

    [SerializeField, Min(0f)]
    private float staminaRegenRate = 15f;

    [SerializeField, Min(0f)]
    private float staminaRegenDelay = 1f;

    private float lastStaminaUseTime;
    private float staminaRegenBuffer;

    // Basic statistics

    public NetworkVariable<int> Strength = new(0);
    public NetworkVariable<int> Dexterity = new(0);
    public NetworkVariable<int> Intelligence = new(0);
    public NetworkVariable<int> Vitality = new(0);
    public NetworkVariable<int> Luck = new(0);

    // Health

    public NetworkVariable<int> MaxHealth = new(0);
    public NetworkVariable<int> CurrentHealth = new(0);

    // Mana

    public NetworkVariable<int> MaxMana = new(0);
    public NetworkVariable<int> CurrentMana = new(0);

    // Stamina

    public NetworkVariable<int> MaxStamina = new(0);
    public NetworkVariable<int> CurrentStamina = new(0);

    // Defensive statistics

    public NetworkVariable<int> Armor = new(0);
    public NetworkVariable<int> MagicResistance = new(0);

    // Character state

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

    // Initialization

    public void InitializeStats(CharacterStats stats, CharacterData character = null)
    {
        if (!IsServer || stats == null)
            return;

        if (IsInitialized.Value)
            return;

        Strength.Value = stats.strength;
        Dexterity.Value = stats.dexterity;
        Intelligence.Value = stats.intelligence;
        Vitality.Value = stats.vitality;
        Luck.Value = stats.luck;

        MaxHealth.Value = 100 + Vitality.Value * 10;
        MaxMana.Value = 50 + Intelligence.Value * 5;
        MaxStamina.Value = 100 + Vitality.Value * 5;

        CurrentHealth.Value = character != null && character.hasSavedResources
            ? Mathf.Clamp(character.savedHealth, 1, MaxHealth.Value) : MaxHealth.Value;
        CurrentMana.Value = character != null && character.hasSavedResources
            ? Mathf.Clamp(character.savedMana, 0, MaxMana.Value) : MaxMana.Value;
        CurrentStamina.Value = MaxStamina.Value;

        LifeState.Value = PlayerLifeState.Alive;
        IsDead.Value = false;

        IsInitialized.Value = true;
    }

    public void RefreshProgressionStats(CharacterStats stats)
    {
        if (!IsServer || !IsInitialized.Value || stats == null || IsPermanentlyDead) return;
        Strength.Value = stats.strength;
        Dexterity.Value = stats.dexterity;
        Intelligence.Value = stats.intelligence;
        Vitality.Value = stats.vitality;
        Luck.Value = stats.luck;
        MaxHealth.Value = 100 + Vitality.Value * 10;
        MaxMana.Value = 50 + Intelligence.Value * 5;
        MaxStamina.Value = 100 + Vitality.Value * 5;
        CurrentHealth.Value = Mathf.Clamp(CurrentHealth.Value, 0, MaxHealth.Value);
        CurrentMana.Value = Mathf.Clamp(CurrentMana.Value, 0, MaxMana.Value);
        CurrentStamina.Value = Mathf.Clamp(CurrentStamina.Value, 0, MaxStamina.Value);
    }

    // Damage

    public void ApplyDamage(int amount)
    {
        if (!IsServer || !IsInitialized.Value || !IsAlive)
            return;

        if (amount <= 0)
            return;

        CurrentHealth.Value = Mathf.Max(
            0,
            CurrentHealth.Value - amount
        );

        Debug.Log(
            "[Damage] " + gameObject.name +
            " received " + amount + " damage." +
            " HP: " + CurrentHealth.Value +
            "/" + MaxHealth.Value
        );

        if (CurrentHealth.Value <= 0)
        {
            EnterDownedState();
        }
    }

    // Downed state

    private void EnterDownedState()
    {
        if (!IsServer || !IsAlive)
            return;

        CurrentHealth.Value = 0;

        LifeState.Value = PlayerLifeState.Downed;

        // Compatibility with existing scripts
        IsDead.Value = true;

        Debug.Log(
            "[PlayerStats] Player is downed!"
        );
    }

    // Revive

    public bool Revive(float healthPercentage = 0.25f)
    {
        if (!IsServer || !IsInitialized.Value)
            return false;

        if (!IsDowned)
            return false;

        healthPercentage = Mathf.Clamp01(
            healthPercentage
        );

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

    // Permanent death

    public void PermanentDeath()
    {
        if (!IsServer || !IsInitialized.Value)
            return;

        if (!IsDowned)
            return;

        CurrentHealth.Value = 0;

        LifeState.Value = PlayerLifeState.Dead;
        IsDead.Value = true;

        Debug.Log(
            "[PlayerStats] Permanent death!"
        );
    }

    // Healing

    public void Heal(int amount)
    {
        if (!IsServer || !IsInitialized.Value || !IsAlive)
            return;

        if (amount <= 0)
            return;

        CurrentHealth.Value += Mathf.Min(
            amount,
            MaxHealth.Value - CurrentHealth.Value
        );
    }

    // Mana consumption

    public bool UseMana(int amount)
    {
        if (!IsServer || !IsInitialized.Value || !IsAlive)
            return false;

        if (amount <= 0)
            return false;

        if (CurrentMana.Value < amount)
            return false;

        CurrentMana.Value -= amount;

        return true;
    }

    // Mana restoration

    public void RestoreMana(int amount)
    {
        if (!IsServer || !IsInitialized.Value || !IsAlive)
            return;

        if (amount <= 0)
            return;

        CurrentMana.Value += Mathf.Min(
            amount,
            MaxMana.Value - CurrentMana.Value
        );
    }

    // Stamina consumption

    public bool UseStamina(int amount)
    {
        if (!IsServer || !IsInitialized.Value || !IsAlive)
            return false;

        if (amount <= 0)
            return false;

        if (CurrentStamina.Value < amount)
            return false;

        CurrentStamina.Value -= amount;

        lastStaminaUseTime = Time.time;
        staminaRegenBuffer = 0f;

        return true;
    }

    // Stamina restoration

    public void RestoreStamina(int amount)
    {
        if (!IsServer || !IsInitialized.Value || !IsAlive)
            return;

        if (amount <= 0)
            return;

        CurrentStamina.Value += Mathf.Min(
            amount,
            MaxStamina.Value - CurrentStamina.Value
        );
    }

    // Passive regeneration

    private void Update()
    {
        if (!IsSpawned || !IsServer)
            return;

        if (!IsInitialized.Value || !IsAlive)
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

        if (Time.time - lastStaminaUseTime < staminaRegenDelay)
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