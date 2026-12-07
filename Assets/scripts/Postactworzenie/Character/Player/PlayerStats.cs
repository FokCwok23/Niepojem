using UnityEngine;
using Unity.Netcode;

public class PlayerStats : NetworkBehaviour
{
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

    // Initialization

    public NetworkVariable<bool> IsInitialized = new(false);

    public void InitializeStats(CharacterStats stats)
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
        CurrentStamina.Value = MaxStamina.Value;

        CurrentHealth.Value = MaxHealth.Value;
        CurrentMana.Value = MaxMana.Value;

        IsInitialized.Value = true;

        Debug.Log(
            "[PlayerStats] Initialized" +
            " | STR: " + Strength.Value +
            " | DEX: " + Dexterity.Value +
            " | INT: " + Intelligence.Value +
            " | VIT: " + Vitality.Value +
            " | LCK: " + Luck.Value +
            " | HP: " + MaxHealth.Value +
            " | MP: " + MaxMana.Value
        );
    }
}