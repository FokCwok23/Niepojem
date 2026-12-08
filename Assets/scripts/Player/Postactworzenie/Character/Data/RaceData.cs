using UnityEngine;

[CreateAssetMenu(
    fileName = "NewRace",
    menuName = "Character/Race")]
public class RaceData : ScriptableObject
{
    [Header("General")]
    public string raceId;
    public string raceName;

    [TextArea(3, 5)]
    public string description;

    [Header("Appearance")]
    public Sprite icon;
    public Sprite bodySprite;

    [Header("Stat Bonuses")]
    public CharacterStats statBonuses =
        new CharacterStats();
}