using System;

[Serializable]
public class ExperienceOrbData
{
    public int amount;
    public ulong ownerClientId;

    public ExperienceOrbData(
        int amount,
        ulong ownerClientId)
    {
        this.amount = amount;
        this.ownerClientId = ownerClientId;
    }

    public bool CanPickup(ulong clientId)
    {
        return ownerClientId == clientId;
    }

    public bool IsValid()
    {
        return amount > 0;
    }
}