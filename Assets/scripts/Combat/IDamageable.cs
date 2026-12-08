public interface IDamageable
{
    void TakeDamage(DamageInfo damage);

    bool IsDead { get; }
}