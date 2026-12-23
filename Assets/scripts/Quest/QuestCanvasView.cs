using TMPro;
using UnityEngine;
using UnityEngine.UI;

// All UI references are scene objects generated in Edit Mode.
// Feel free to restyle, move, or replace them in the Inspector.
public class QuestCanvasView : MonoBehaviour
{
    [Header("Journal")]
    public GameObject journalPanel;
    public Button mainTab;
    public Button destinyTab;
    public Button hubTab;
    public Button boardTab;
    public Button journalClose;
    public ScrollRect questListScroll;
    public RectTransform questListContent;
    public QuestListRowView questRowTemplate;
    public ScrollRect detailsScroll;
    public TMP_Text questTitle;
    public TMP_Text questStatus;
    public TMP_Text questDescription;
    public TMP_Text questObjectives;
    public TMP_Text questRewards;

    [Header("Dialogue")]
    public Canvas dialogueCanvas;
    public Image npcPortrait;
    public ScrollRect dialogueActionsScroll;
    public GameObject dialoguePanel;
    [Tooltip("Optional legacy X button. Disabled at runtime; Leave now closes the dialogue.")]
    public Button dialogueClose;
    public TMP_Text npcName;
    public TMP_Text dialogueBody;
    public TMP_Text dialogueFeedback;
    public ScrollRect dialogueScroll;
    public RectTransform dialogueActions;
    public Button dialogueButtonTemplate;

    [Header("Button Texts")]
    [Tooltip("Edit the labels of dynamically created quest and dialogue buttons here.")]
    public QuestButtonTexts buttonTexts = new QuestButtonTexts();

    [Header("Interaction")]
    public TMP_Text interactionPrompt;

    [Header("Editable Quest Markers")]
    public RectTransform questMarkerContainer;
    public QuestMarkerView availableQuestMarkerTemplate;
    public QuestMarkerView turnInQuestMarkerTemplate;

    [Header("Dialogue Rewards")]
    public GameObject dialogueRewardsPanel;
    public TMP_Text dialogueRewardsText;

    public bool HasQuestMarkerTemplates =>
        questMarkerContainer != null &&
        availableQuestMarkerTemplate != null && availableQuestMarkerTemplate.IsConfigured &&
        availableQuestMarkerTemplate.transform != questMarkerContainer &&
        availableQuestMarkerTemplate.transform.IsChildOf(questMarkerContainer) &&
        turnInQuestMarkerTemplate != null && turnInQuestMarkerTemplate.IsConfigured &&
        turnInQuestMarkerTemplate.transform != questMarkerContainer &&
        turnInQuestMarkerTemplate.transform.IsChildOf(questMarkerContainer) &&
        availableQuestMarkerTemplate != turnInQuestMarkerTemplate;

    public bool HasDialogueRewards =>
        dialoguePanel != null && dialogueRewardsPanel != null && dialogueRewardsText != null &&
        dialogueRewardsPanel != dialoguePanel && dialogueRewardsText != dialogueBody &&
        dialogueRewardsText.transform.IsChildOf(dialogueRewardsPanel.transform) &&
        dialogueRewardsPanel.transform.IsChildOf(dialoguePanel.transform);

    public bool IsConfigured =>
        journalPanel != null && mainTab != null && destinyTab != null &&
        hubTab != null && boardTab != null && journalClose != null &&
        questListScroll != null && questListContent != null &&
        questRowTemplate != null && questRowTemplate.IsConfigured &&
        detailsScroll != null && questTitle != null && questStatus != null &&
        questDescription != null && questObjectives != null && questRewards != null &&
        dialoguePanel != null && npcName != null &&
        dialogueBody != null && dialogueFeedback != null && dialogueScroll != null &&
        dialogueActions != null && dialogueButtonTemplate != null &&
        dialogueButtonTemplate.GetComponentInChildren<TMP_Text>(true) != null &&
        (dialogueCanvas == null || (npcPortrait != null && dialogueActionsScroll != null)) &&
        interactionPrompt != null;
}
