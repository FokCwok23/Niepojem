using TMPro;
using UnityEngine;

public sealed class DungeonObjectiveHUD : MonoBehaviour
{
    [SerializeField] private TMP_Text objectiveText;
    private void Update()
    {
        if (objectiveText == null) return;
        var director = DungeonObjectiveDirector.Instance;
        string text = "";
        if (director != null && director.IsSpawned)
        {
            switch (director.Status.Value)
            {
                case DungeonObjectiveStatus.Waiting: text = "Preparing objective..."; break;
                case DungeonObjectiveStatus.Active:
                    text = director.Title.Value.ToString() + "  " + director.Progress.Value + "/" + director.Required.Value;
                    if (director.Kind.Value == DungeonObjectiveKind.Activate || director.Kind.Value == DungeonObjectiveKind.Collect)
                        text += "\n[W] Interact";
                    break;
                case DungeonObjectiveStatus.Complete: text = "Objective complete — find the exit"; break;
                case DungeonObjectiveStatus.Failed: text = "Objective configuration error — extraction without map clear"; break;
            }
        }
        if (objectiveText.text != text) objectiveText.text = text;
    }
}
