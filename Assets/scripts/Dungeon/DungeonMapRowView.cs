using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DungeonMapRowView : MonoBehaviour
{
    public Button button;
    public TMP_Text mapName;
    public TMP_Text status;
    public Image icon;

    public bool IsConfigured => button != null && mapName != null && status != null;
}
