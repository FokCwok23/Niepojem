using UnityEngine;

[CreateAssetMenu(
    fileName = "NewRune",
    menuName = "Character/Rune")]
public class RuneData : ScriptableObject
{
    [Header("General")]
    public string runeId;
    public string runeName;

    [TextArea(3, 5)]
    public string description;

    [Header("Appearance")]
    public Sprite icon;
    public Color runeColor = Color.white;

    [Header("Base Stat Bonuses")]
    public CharacterStats statBonuses =
        new CharacterStats();

    [Header("Stat Growth Per Interval")]
    [Min(1)] public int levelInterval = 5;
    public CharacterStats statGrowthPerLevel =
        new CharacterStats();

    public CharacterStats GetStatsForLevel(int level)
    {
        int levelUps = Mathf.Max(0, level) / Mathf.Max(1, levelInterval);

        return statBonuses +
            statGrowthPerLevel * levelUps;
    }
}