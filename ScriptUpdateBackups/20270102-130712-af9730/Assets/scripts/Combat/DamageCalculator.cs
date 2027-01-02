using UnityEngine;

public static class DamageCalculator
{
    public static int CalculateDamage(
        DamageInfo damage,
        float armor,
        float magicResistance)
    {
        if (damage.amount <= 0 ||
            float.IsNaN(damage.amount) ||
            float.IsInfinity(damage.amount))
        {
            return 0;
        }

        float finalDamage = damage.amount;

        switch (damage.damageType)
        {
            case DamageType.Physical:

                armor = Mathf.Max(0, armor);

                finalDamage *= 100f / (100f + armor);

                break;

            case DamageType.Magic:

                magicResistance =
                    Mathf.Max(0, magicResistance);

                finalDamage *=
                    100f / (100f + magicResistance);

                break;

            case DamageType.True:

                break;
        }

        return Mathf.Max(
            1,
            Mathf.RoundToInt(finalDamage)
        );
    }
}