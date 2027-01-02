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
                playerStats.Resistances
            );

        if (finalDamage <= 0)
            return;

        playerStats.ApplyDamage(finalDamage);
        Vector2 push=damage.knockback;
        if(damage.source!=null&&SkillCatalog.Finite(damage.radialKnockback)&&damage.radialKnockback>0)
            push+=((Vector2)transform.position-(Vector2)damage.source.transform.position).normalized*Mathf.Clamp(damage.radialKnockback,0,30);
        if(push.sqrMagnitude>0)playerStats.ApplyKnockback(push);

        if (feedback != null)
            feedback.OnDamaged(finalDamage);
    }
}