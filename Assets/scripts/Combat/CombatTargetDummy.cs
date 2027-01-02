using TMPro;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
[DisallowMultipleComponent]
public sealed class CombatTargetDummy : NetworkBehaviour, IDamageable
{
    [SerializeField] private TMP_Text numbers;
    [SerializeField, Min(0f)] private float resetAfterIdle = 5f;
    [Tooltip("Default matches current Mob2D: raw float damage. Enable to test DamageCalculator and resistances.")]
    [SerializeField] private bool simulateArmor;
    [SerializeField, Min(0f)] private float armor;
    [SerializeField, Min(0f)] private float magicResistance;
    [SerializeField] private CombatResistances typedResistances;

    public readonly NetworkVariable<float> LastDamage = new();
    public readonly NetworkVariable<float> TotalDamage = new();
    public readonly NetworkVariable<float> AverageDps = new();
    public readonly NetworkVariable<int> HitCount = new();
    public readonly NetworkVariable<bool> LastCritical = new();
    public bool IsDead => false; // no death, loot, EXP or quest credit
    private float firstHit, lastHit;
    private float nextRefresh;

    public override void OnNetworkSpawn()
    {
        if (IsServer) ResetNumbers();
        Refresh();
    }

    public void TakeDamage(DamageInfo damage)
    {
        if (!IsSpawned || !IsServer || damage.source == null ||
            !CombatHitRules2D.Finite(damage.amount) || damage.amount <= 0f) return;
        var effective=CombatResistances.Legacy(armor,magicResistance);effective.Add(typedResistances);
        float amount = simulateArmor ? DamageCalculator.CalculateRaw(damage,effective) : DamageCalculator.CalculateRaw(damage,default);
        if (!CombatHitRules2D.Finite(amount) || amount <= 0f) return;
        float time = Time.time;
        if (HitCount.Value == 0 || (resetAfterIdle > 0f && time-lastHit >= resetAfterIdle))
        {
            ResetNumbers();
            firstHit = time;
        }
        lastHit = time;
        LastDamage.Value = amount;
        LastCritical.Value = damage.isCritical;
        TotalDamage.Value = Mathf.Min(1e9f,TotalDamage.Value + amount);
        if (HitCount.Value < int.MaxValue) HitCount.Value++;
        AverageDps.Value = TotalDamage.Value / Mathf.Max(1f,time-firstHit);
        Debug.Log($"[Dummy] {amount:0.##} damage | {(damage.isCritical ? "CRIT" : "normal")} | total {TotalDamage.Value:0.##} | hits {HitCount.Value}",this);
        if (IsClient) Refresh();
    }

    [ContextMenu("Reset Dummy Numbers (Host in Play Mode)")]
    public void ResetNumbers()
    {
        if (!IsServer || !IsSpawned) return;
        LastDamage.Value = 0; TotalDamage.Value = 0; AverageDps.Value = 0; HitCount.Value = 0;
        LastCritical.Value = false; firstHit = lastHit = Time.time;
    }

    private void Update()
    {
        if (!IsSpawned || !IsClient || Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + .15f;
        Refresh();
    }
    private void Refresh()
    {
        if (numbers == null) return;
        numbers.text = $"Training Dummy\n{(LastCritical.Value ? "CRIT " : "")}{LastDamage.Value:0.##} DMG\n" +
            $"Total {TotalDamage.Value:0.##}   Hits {HitCount.Value}\nDPS {AverageDps.Value:0.##}";
    }
}
