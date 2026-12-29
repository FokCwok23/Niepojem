using UnityEngine;

// A shared balance asset; values are extra multipliers per completed Depth floor.
[CreateAssetMenu(fileName = "DepthScalingProfile", menuName = "Expedition/Depth Scaling Profile")]
public sealed class ExpeditionDepthScalingProfile : ScriptableObject
{
    [Header("Per additional consecutive Depth floor (streak 1 = base)")]
    [Min(0f)] public float healthIncrease = 0.20f;
    [Min(0f)] public float damageIncrease = 0.12f;
    [Min(0f)] public float dropChanceIncrease = 0.10f;
    [Min(0f)] public float dropAmountIncrease = 0.10f;

    [Header("Multiplier caps (do not limit the actual streak)")]
    [Min(1f)] public float maxHealthMultiplier = 8f;
    [Min(1f)] public float maxDamageMultiplier = 5f;
    [Min(1f)] public float maxDropChanceMultiplier = 3f;
    [Min(1f)] public float maxDropAmountMultiplier = 4f;

    public DepthScalingSnapshot Evaluate(int depthStreak) => DepthScalingSnapshot.Calculate(depthStreak, this);

#if UNITY_EDITOR
    [ContextMenu("Debug/Preview Multipliers")]
    private void Preview()
    {
        foreach (int streak in new[] { 0, 1, 2, 5, 10, 20, 50 })
            Debug.Log("[Depth Scaling] " + Evaluate(streak), this);
    }
#endif
}

// A value captured on the server when a mob spawns. No global mutable multiplier.
public readonly struct DepthScalingSnapshot
{
    public readonly int Streak;
    public readonly float HealthMultiplier;
    public readonly float DamageMultiplier;
    public readonly float DropChanceMultiplier;
    public readonly float DropAmountMultiplier;

    private DepthScalingSnapshot(int streak, float hp, float damage, float chance, float amount)
    {
        Streak = streak;
        HealthMultiplier = hp;
        DamageMultiplier = damage;
        DropChanceMultiplier = chance;
        DropAmountMultiplier = amount;
    }

    public static DepthScalingSnapshot Identity => new DepthScalingSnapshot(0, 1f, 1f, 1f, 1f);

    public static DepthScalingSnapshot Calculate(int streak, ExpeditionDepthScalingProfile profile = null)
    {
        if (streak <= 0) return Identity;
        int extra = streak - 1;
        return new DepthScalingSnapshot(streak,
            Multiplier(extra, profile != null ? profile.healthIncrease : 0.20f, profile != null ? profile.maxHealthMultiplier : 8f),
            Multiplier(extra, profile != null ? profile.damageIncrease : 0.12f, profile != null ? profile.maxDamageMultiplier : 5f),
            Multiplier(extra, profile != null ? profile.dropChanceIncrease : 0.10f, profile != null ? profile.maxDropChanceMultiplier : 3f),
            Multiplier(extra, profile != null ? profile.dropAmountIncrease : 0.10f, profile != null ? profile.maxDropAmountMultiplier : 4f));
    }

    private static float Multiplier(int extra, float increase, float cap)
    {
        if (float.IsNaN(increase) || float.IsInfinity(increase)) increase = 0f;
        if (float.IsNaN(cap) || float.IsInfinity(cap)) cap = 1f;
        // Defensive numerical bound for malformed balance assets.
        cap = Mathf.Clamp(cap, 1f, 1000f);
        double value = 1d + (double)extra * Mathf.Max(0f, increase);
        return (float)System.Math.Min(cap, value);
    }

    public DepthScalingSnapshot WithNight(ExpeditionGameplayEntry config)
    {
        return new DepthScalingSnapshot(Streak,
            HealthMultiplier * ExpeditionGameplayCatalog.SafeMultiplier(config?.nightHealth ?? 1.2f),
            DamageMultiplier * ExpeditionGameplayCatalog.SafeMultiplier(config?.nightDamage ?? 1.2f),
            DropChanceMultiplier,
            DropAmountMultiplier * ExpeditionGameplayCatalog.SafeMultiplier(config?.nightLootAmount ?? 1.2f));
    }

    public float ScaleChance(float basePercent) => Mathf.Clamp(basePercent * DropChanceMultiplier, 0f, 100f);

    // Fractional rounding preserves expected value, even for one-item drops.
    public int RollAmount(int baseAmount)
    {
        if (baseAmount <= 0) return 0;
        double value = System.Math.Min(int.MaxValue, (double)baseAmount * DropAmountMultiplier);
        int whole = (int)System.Math.Floor(value);
        if (whole < int.MaxValue && value > whole && Random.value < value - whole) whole++;
        return whole;
    }

    public override string ToString() =>
        $"Streak {Streak} | HP x{HealthMultiplier:0.##} | DMG x{DamageMultiplier:0.##} | Chance x{DropChanceMultiplier:0.##} | Amount x{DropAmountMultiplier:0.##}";
}
