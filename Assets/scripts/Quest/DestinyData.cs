using System.Text;
using UnityEngine;

[CreateAssetMenu(fileName = "NewDestiny", menuName = "Character/Destiny")]
public class DestinyData : ScriptableObject
{
    [Header("General")]
    public string destinyId;
    public string destinyName;

    [TextArea(3, 6)]
    public string description;

    [Header("Appearance")]
    public Sprite icon;
    public Color destinyColor = Color.white;

    public bool IsValid()
    {
        return !string.IsNullOrWhiteSpace(destinyId) &&
            destinyId == destinyId.Trim() &&
            Encoding.UTF8.GetByteCount(destinyId) <= 61 &&
            !string.IsNullOrWhiteSpace(destinyName);
    }
}
