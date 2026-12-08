using UnityEngine;

[CreateAssetMenu(
    fileName = "NewRuneCombination",
    menuName = "Character/Rune Combination")]
public class RuneCombinationData : ScriptableObject
{
    [Header("Required Runes")]
    public RuneData firstRune;
    public RuneData secondRune;

    [Header("Specialization")]
    public string className;

    [TextArea(3, 5)]
    public string description;

    public Sprite icon;

    public bool IsValid()
    {
        if (firstRune == null || secondRune == null)
            return false;

        if (firstRune == secondRune)
            return false;

        if (string.IsNullOrWhiteSpace(firstRune.runeId) ||
            string.IsNullOrWhiteSpace(secondRune.runeId))
            return false;

        return firstRune.runeId != secondRune.runeId;
    }

    public bool Matches(string runeA, string runeB)
    {
        if (!IsValid())
            return false;

        if (string.IsNullOrWhiteSpace(runeA) ||
            string.IsNullOrWhiteSpace(runeB))
            return false;

        if (runeA == runeB)
            return false;

        return
            (firstRune.runeId == runeA &&
             secondRune.runeId == runeB)
            ||
            (firstRune.runeId == runeB &&
             secondRune.runeId == runeA);
    }

    private void OnValidate()
    {
        if (firstRune == null || secondRune == null)
            return;

        if (!IsValid())
        {
            Debug.LogWarning(
                "Invalid rune combination. Check Rune IDs.",
                this
            );
        }
    }
}