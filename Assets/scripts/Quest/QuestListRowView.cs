using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Editable template for a single entry in the left-hand quest list.
public class QuestListRowView : MonoBehaviour
{
    public Button button;
    public TMP_Text title;
    public TMP_Text status;
    public GameObject selectionMarker;

    public bool IsConfigured => button != null && title != null && status != null;

    public void Setup(string questName, string state, bool selected, Action onClick)
    {
        title.text = questName;
        status.text = state;
        button.onClick.AddListener(() => onClick?.Invoke());
        SetSelected(selected);
    }

    public void SetSelected(bool selected)
    {
        if (selectionMarker != null)
            selectionMarker.SetActive(selected);

        button.interactable = !selected;
    }
}
