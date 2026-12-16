using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(PlayerStats))]
public class DamageReceiver : NetworkBehaviour, IDamageable
{
    private PlayerStats playerStats;
    private PlayerDamageFeedback feedback;

    public bool IsDead => playerStats.IsDead.Value;

    private void Awake()
    {
        playerStats = GetComponent<PlayerStats>();
        feedback = GetComponent<PlayerDamageFeedback>(); // opcjonalny
    }

    public void TakeDamage(DamageInfo damage)
    {
        if (!IsServer || !IsSpawned)
            return;

        if (!playerStats.IsInitialized.Value)
            return;

        if (IsDead)
            return;

        int finalDamage =
            DamageCalculator.CalculateDamage(
                damage,
                playerStats.Armor.Value,
                playerStats.MagicResistance.Value
            );

        if (finalDamage <= 0)
            return;

        playerStats.ApplyDamage(finalDamage);

        if (feedback != null)
            feedback.OnDamaged(finalDamage);
    }
}