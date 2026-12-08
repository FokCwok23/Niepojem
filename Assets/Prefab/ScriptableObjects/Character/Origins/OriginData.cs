using UnityEngine;

[CreateAssetMenu(
    fileName = "NewOrigin",
    menuName = "Character/Origin")]
public class OriginData : ScriptableObject
{
    [Header("General")]
    public string originId;
    public string originName;

    [TextArea(3, 5)]
    public string description;

    [Header("Appearance")]
    public Sprite icon;
    public Sprite outfitSprite;

    [Header("Stat Bonuses")]
    public CharacterStats statBonuses =
        new CharacterStats();
}