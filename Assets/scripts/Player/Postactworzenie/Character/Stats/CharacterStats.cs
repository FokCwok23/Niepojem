using System;

[Serializable]
public class CharacterStats
{
    public int strength = 0;
    public int dexterity = 0;
    public int intelligence = 0;
    public int vitality = 0;
    public int luck = 0;

    public CharacterStats()
    {
    }

    public CharacterStats(
        int strength,
        int dexterity,
        int intelligence,
        int vitality,
        int luck)
    {
        this.strength = strength;
        this.dexterity = dexterity;
        this.intelligence = intelligence;
        this.vitality = vitality;
        this.luck = luck;
    }

    public static CharacterStats operator +(
        CharacterStats a,
        CharacterStats b)
    {
        return new CharacterStats(
            a.strength + b.strength,
            a.dexterity + b.dexterity,
            a.intelligence + b.intelligence,
            a.vitality + b.vitality,
            a.luck + b.luck
        );
    }

    public static CharacterStats operator *(
        CharacterStats stats,
        int multiplier)
    {
        return new CharacterStats(
            stats.strength * multiplier,
            stats.dexterity * multiplier,
            stats.intelligence * multiplier,
            stats.vitality * multiplier,
            stats.luck * multiplier
        );
    }
}