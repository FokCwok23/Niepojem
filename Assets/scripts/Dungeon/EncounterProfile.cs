using UnityEngine;

[CreateAssetMenu(
    fileName = "NewEncounter",
    menuName = "Expeditions/Encounter Profile")]
public class EncounterProfile : ScriptableObject
{
    [Header("Identification")]
    public string encounterId;
    public string encounterName;

    [TextArea(3, 10)]
    public string description;

    [Header("Encounter Room")]
    public GameObject roomPrefab;

    public bool IsValid =>
        ItemDatabase.IsValidItemId(encounterId) &&
        roomPrefab != null;

    public string DisplayName =>
        string.IsNullOrWhiteSpace(encounterName)
            ? encounterId
            : encounterName;
}