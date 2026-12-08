using UnityEngine;

public struct DamageInfo
{
    public float amount;
    public DamageType damageType;
    public GameObject source;
    public bool isCritical;

    public DamageInfo(
        float amount,
        DamageType damageType,
        GameObject source = null,
        bool isCritical = false)
    {
        this.amount = amount;
        this.damageType = damageType;
        this.source = source;
        this.isCritical = isCritical;
    }
}