using System;
using UnityEngine;

[CreateAssetMenu(
    fileName = "NewRace",
    menuName = "Character/Race")]
public class RaceData : ScriptableObject
{
    [Header("General")]
    public string raceId;
    public string raceName;
    public GameObject modelPrefab;

    [TextArea(3, 5)]
    public string description;

    [Header("Appearance")]
    public Sprite icon;
    public Sprite bodySprite;
    public Sprite[] bodyFrames = Array.Empty<Sprite>();

    [Header("Stat Bonuses")]
    public CharacterStats statBonuses =
        new CharacterStats();
}

