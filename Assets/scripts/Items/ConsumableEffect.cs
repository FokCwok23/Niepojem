using System;
using UnityEngine;

[Serializable]
public class ConsumableEffect
{
    public ConsumableEffectType effectType;

    [Min(0)]
    public int amount;

    [Min(0f)]
    public float duration;

    public bool IsTimedEffect()
    {
        switch (effectType)
        {
            case ConsumableEffectType.RestoreHealth:
            case ConsumableEffectType.RestoreMana:
            case ConsumableEffectType.RestoreStamina:
            case ConsumableEffectType.ResetStatPoints:
                return false;

            default:
                return true;
        }
    }
}