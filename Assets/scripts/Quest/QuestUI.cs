using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DisallowMultipleComponent]
public partial class QuestUI : MonoBehaviour
{
    [Header("Generated Canvas")]
    [SerializeField] private QuestCanvasView canvasView;

    [Header("Controls")]
#if ENABLE_INPUT_SYSTEM
    [SerializeField] private Key interactionKey = Key.F;
    [SerializeField] private Key journalKey = Key.J;
#else
    [SerializeField] private KeyCode interactionKey = KeyCode.F;
    [SerializeField] private KeyCode journalKey = KeyCode.J;
#endif

    [Header("Interaction Prompt")]
    [Tooltip("Optional camera override. If empty, the current MainCamera is used.")]
    [SerializeField] private Camera promptCamera;

    private static readonly QuestButtonTexts DefaultButtonTexts = new QuestButtonTexts();
    private QuestButtonTexts ButtonTexts => canvasView != null && canvasView.buttonTexts != null
        ? canvasView.buttonTexts : DefaultButtonTexts;

    // Replace only known tokens supplied for this particular button.
    // Replace in a single pass so literal tokens in item/quest names remain untouched.
    private static string LabelText(string configured, string fallback, string custom = null,
        QuestData quest = null, QuestObjectiveData objective = null, int? amount = null,
        string npc = null, string key = null, string status = null)
    {
        string template = !string.IsNullOrWhiteSpace(custom) ? custom
            : !string.IsNullOrWhiteSpace(configured) ? configured : fallback;
        return Regex.Replace(template ?? "", @"\{(quest|objective|item|amount|npc|key|status)\}", match =>
        {
            switch (match.Groups[1].Value)
            {
                case "quest": return quest != null ? quest.questName : match.Value;
                case "objective": return objective != null
                    ? (string.IsNullOrWhiteSpace(objective.description) ? objective.objectiveId : objective.description)
                    : match.Value;
                case "item": return objective != null && objective.objectiveType == QuestObjectiveType.DeliverItem
                    ? DeliveryItemName(objective) : match.Value;
                case "amount": return amount.HasValue ? amount.Value.ToString() : match.Value;
                case "npc": return npc ?? match.Value;
                case "key": return key ?? match.Value;
                case "status": return status ?? match.Value;
                default: return match.Value;
            }
        });
    }

    private enum Window { None, Dialogue, Journal }
    private enum ConversationStep
    {
        Normal, SmallTalk, SmallTalkLines, OfferLines, OfferReview, ObjectiveLines, CompletionLines, DeliveryLines,
        BoardDetails, WorldObjectiveLines
    }

    private QuestNpc promptNpc;
    private ConversationStep conversationStep;
    private string offerQuestId;
    private int offerPageIndex;
    private int objectiveIndex = -1;
    private int requestCounter;
    private int pendingRequest;
    private QuestNpcAction pendingAction;
    private string smallTalkTopicId;
    private float pendingUntil;
    private Window window;
    private PlayerCharacter player;
    private QuestNpc currentNpc;
    private Sprite dialoguePagePortrait;
    private QuestType category = QuestType.MainStory;
    private string selectedQuestId;
    private readonly Dictionary<QuestType, string> selections = new Dictionary<QuestType, string>();
    private readonly Dictionary<string, QuestListRowView> rows = new Dictionary<string, QuestListRowView>();
    private readonly List<Button> dialogueButtons = new List<Button>();
    private string listSignature = "";
    private string detailsSignature = "";
    private string dialogueSignature = "";
    private string message = "";
    private float nextRefresh;

    private sealed class Option
    {
        public string label;
        public string key;
        public Action invoke;
    }

    // Used by the Edit Mode generator; no UnityEditor dependency.
    public void SetCanvasView(QuestCanvasView view)
    {
        canvasView = view;
    }

    private void Awake()
    {
        if (canvasView == null)
            canvasView = GetComponentInChildren<QuestCanvasView>(true);

        if (canvasView == null || !canvasView.IsConfigured)
        {
            Debug.LogError("[QuestUI] Generate and assign QuestCanvas before Play Mode.", this);
            enabled = false;
            return;
        }

        canvasView.questRowTemplate.gameObject.SetActive(false);
        canvasView.dialogueButtonTemplate.gameObject.SetActive(false);
        PrepareQuestIndicatorTemplates();
        if (canvasView.HasDialogueRewards)
            canvasView.dialogueRewardsPanel.SetActive(false);
        canvasView.mainTab.onClick.AddListener(SelectMain);
        canvasView.destinyTab.onClick.AddListener(SelectDestiny);
        canvasView.hubTab.onClick.AddListener(SelectHub);
        canvasView.boardTab.onClick.AddListener(SelectBoard);
        canvasView.journalClose.onClick.AddListener(Close);
        // Preserve old scene objects but hide the legacy dialogue X.
        // Leave is generated with the other conversation choices.
        if (canvasView.dialogueClose != null)
            canvasView.dialogueClose.gameObject.SetActive(false);

        SceneManager.activeSceneChanged += OnSceneChanged;
        Close();
    }

    private void OnDestroy()
    {
        ClearQuestIndicators();
        if (player != null)
            player.QuestConversationResult -= OnResult;

        SceneManager.activeSceneChanged -= OnSceneChanged;

        if (canvasView != null && canvasView.IsConfigured)
        {
            canvasView.mainTab.onClick.RemoveListener(SelectMain);
            canvasView.destinyTab.onClick.RemoveListener(SelectDestiny);
            canvasView.hubTab.onClick.RemoveListener(SelectHub);
            canvasView.boardTab.onClick.RemoveListener(SelectBoard);
            canvasView.journalClose.onClick.RemoveListener(Close);
        }
    }

    private void OnDisable()
    {
        ClearQuestIndicators();
    }

    private void OnSceneChanged(Scene previous, Scene next)
    {
        ClearQuestIndicators();
        Close();
        nextRefresh = 0f;
    }

    private int individualCityViewScene = -1;

    private void Update()
    {
        int locationHandle = SafeLocationTravel.GetLocalGameplayScene().handle;
        if (individualCityViewScene != locationHandle)
        {
            individualCityViewScene = locationHandle;
            ClearQuestIndicators();
            Close();
            nextRefresh = 0f;
        }
        PlayerCharacter local = FindLocalPlayer();
        if (local != player)
        {
            ClearQuestIndicators();
            if (player != null)
                player.QuestConversationResult -= OnResult;

            player = local;
            if (player != null)
                player.QuestConversationResult += OnResult;
            else
                foreach (QuestNpc npc in FindObjectsByType<QuestNpc>(FindObjectsSortMode.None))
                    npc.SetLocalVisibility(false);

            selections.Clear();
            selectedQuestId = null;
            category = QuestType.MainStory;
            Close();
            nextRefresh = 0f;
        }

        if (player == null)
        {
            ClearQuestIndicators();
            Close();
            return;
        }

        if (!DungeonMapSelectionUI.IsOpen && PressedJournal())
        {
            if (window == Window.Journal)
                Close();
            else
                OpenJournal();
        }

        if (!DungeonMapSelectionUI.IsOpen && PressedInteraction())
        {
            if (window == Window.Dialogue)
                Close();
            else
            {
                QuestViewer view = player.GetLocalQuestViewer();
                QuestNpc nearest = view != null ? RefreshNpcVisibility(view) : null;
                if (nearest != null)
                    OpenDialogue(nearest);
            }
        }

        if (Time.unscaledTime < nextRefresh)
            return;
        nextRefresh = Time.unscaledTime + 0.25f;

        QuestViewer viewer = player.GetLocalQuestViewer();
        promptNpc = RefreshNpcVisibility(viewer);
        if (promptNpc != null)
        {
            string template = promptNpc.IsBoard ? ButtonTexts.boardPrompt
                : promptNpc.IsQuestObject ? ButtonTexts.interactPrompt : ButtonTexts.interactionPrompt;
            string fallback = promptNpc.IsBoard ? DefaultButtonTexts.boardPrompt
                : promptNpc.IsQuestObject ? DefaultButtonTexts.interactPrompt : DefaultButtonTexts.interactionPrompt;
            canvasView.interactionPrompt.text = LabelText(template, fallback, npc: promptNpc.npcName,
                key: interactionKey.ToString());
        }

        if (viewer == null)
        {
            ClearQuestIndicators();
            Close();
            return;
        }

        if (window == Window.Dialogue &&
            (currentNpc == null || !currentNpc.CanSee(viewer) || !currentNpc.IsInRange(player.transform)))
        {
            Close();
            return;
        }

        QuestDatabase db = QuestManager.Instance != null ? QuestManager.Instance.Database : null;
        RefreshQuestIndicators(db, viewer);
        if (db == null || db.quests == null)
            return;

        if (window == Window.Journal)
            RefreshJournal(db, viewer);
        else if (window == Window.Dialogue)
            RefreshDialogue(db, viewer);
    }

    // Follow the NPC and the rendering camera, not a fixed spot on the screen.
    private void LateUpdate()
    {
        PositionQuestIndicators();
        TMP_Text hint = canvasView.interactionPrompt;

        if (DungeonMapSelectionUI.IsOpen || window != Window.None || player == null || promptNpc == null ||
            !promptNpc.IsInRange(player.transform))
        {
            hint.gameObject.SetActive(false);
            return;
        }

        Camera camera = promptCamera != null && promptCamera.isActiveAndEnabled
            ? promptCamera : Camera.main;

        if (camera == null)
        {
            hint.gameObject.SetActive(false);
            return;
        }

        Vector3 screenPoint = camera.WorldToScreenPoint(promptNpc.GetPromptWorldPosition());
        if (screenPoint.z <= 0f || !camera.pixelRect.Contains(new Vector2(screenPoint.x, screenPoint.y)))
        {
            hint.gameObject.SetActive(false);
            return;
        }

        RectTransform hintRect = hint.rectTransform;
        RectTransform parent = hintRect.parent as RectTransform;
        Canvas canvas = canvasView.GetComponentInParent<Canvas>();
        Camera uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera : null;

        if (parent == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parent, new Vector2(screenPoint.x, screenPoint.y), uiCamera, out Vector2 position))
        {
            hint.gameObject.SetActive(false);
            return;
        }

        hintRect.localPosition = new Vector3(position.x, position.y, 0f);
        if (!hint.gameObject.activeSelf)
            hint.gameObject.SetActive(true);
    }

    private static PlayerCharacter FindLocalPlayer()
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsListening || !manager.IsClient ||
            manager.ShutdownInProgress)
            return null;

        NetworkObject obj = manager.LocalClient?.PlayerObject;
        if (obj == null || !obj.IsSpawned || !obj.IsOwner)
            return null;
        return obj.GetComponent<PlayerCharacter>();
    }

    private QuestNpc RefreshNpcVisibility(QuestViewer viewer)
    {
        QuestNpc closest = null;
        float distance = float.MaxValue;
        foreach (QuestNpc npc in FindObjectsByType<QuestNpc>(FindObjectsSortMode.None))
        {
            bool visible = npc.gameObject.scene == SafeLocationTravel.GetLocalGameplayScene() && npc.CanSee(viewer);
            npc.SetLocalVisibility(visible);

            if (!visible || !npc.IsInRange(player.transform))
                continue;

            float d = Vector2.Distance(npc.transform.position, player.transform.position);
            if (d < distance)
            {
                closest = npc;
                distance = d;
            }
        }
        return closest;
    }

    private bool PressedInteraction()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current[interactionKey].wasPressedThisFrame;
#else
        return Input.GetKeyDown(interactionKey);
#endif
    }

    private bool PressedJournal()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current[journalKey].wasPressedThisFrame;
#else
        return Input.GetKeyDown(journalKey);
#endif
    }

    public void OpenJournal()
    {
        if (player == null || player.GetLocalQuestViewer() == null)
            return;

        window = Window.Journal;
        pendingRequest = 0;
        currentNpc = null;
        canvasView.dialoguePanel.SetActive(false);
        canvasView.journalPanel.SetActive(true);
        canvasView.interactionPrompt.gameObject.SetActive(false);
        listSignature = "";
        detailsSignature = "";
        RefreshTabs();
        nextRefresh = 0f;
    }

    private void OpenDialogue(QuestNpc npc)
    {
        currentNpc = npc;
        window = Window.Dialogue;
        conversationStep = ConversationStep.Normal;
        pendingRequest = 0;
        smallTalkTopicId = null;
        objectiveIndex = -1;
        offerQuestId = null;
        offerPageIndex = 0;
        message = "";
        dialogueSignature = "";
        canvasView.journalPanel.SetActive(false);

        if (canvasView.dialogueCanvas != null)
            canvasView.dialogueCanvas.gameObject.SetActive(true);

        ApplyDialoguePortrait(npc.dialoguePortrait);

        if (canvasView.HasDialogueRewards)
            canvasView.dialogueRewardsPanel.SetActive(false);
        canvasView.dialoguePanel.SetActive(true);
        canvasView.interactionPrompt.gameObject.SetActive(false);
        nextRefresh = 0f;
    }

    public void Close()
    {
        window = Window.None;
        pendingRequest = 0;
        smallTalkTopicId = null;
        objectiveIndex = -1;
        currentNpc = null;
        promptNpc = null;
        offerQuestId = null;
        offerPageIndex = 0;

        if (canvasView == null)
            return;

        if (canvasView.journalPanel != null) canvasView.journalPanel.SetActive(false);
        if (canvasView.dialoguePanel != null) canvasView.dialoguePanel.SetActive(false);
        if (canvasView.HasDialogueRewards) canvasView.dialogueRewardsPanel.SetActive(false);
        if (canvasView.interactionPrompt != null) canvasView.interactionPrompt.gameObject.SetActive(false);
    }

    private void SelectMain() => SelectCategory(QuestType.MainStory);
    private void SelectDestiny() => SelectCategory(QuestType.Destiny);
    private void SelectHub() => SelectCategory(QuestType.Hub);
    private void SelectBoard() => SelectCategory(QuestType.Board);

    private void SelectCategory(QuestType next)
    {
        if (category == next)
            return;

        category = next;
        selections.TryGetValue(category, out selectedQuestId);
        listSignature = "";
        detailsSignature = "";
        RefreshTabs();
        nextRefresh = 0f;
    }

    private void RefreshTabs()
    {
        canvasView.mainTab.interactable = category != QuestType.MainStory;
        canvasView.destinyTab.interactable = category != QuestType.Destiny;
        canvasView.hubTab.interactable = category != QuestType.Hub;
        canvasView.boardTab.interactable = category != QuestType.Board;
    }

    private void RefreshJournal(QuestDatabase db, QuestViewer viewer)
    {
        List<QuestData> visible = new List<QuestData>();
        StringBuilder signature = new StringBuilder(category.ToString());

        foreach (QuestData quest in db.quests)
        {
            if (quest == null || quest.questType != category)
                continue;

            QuestRecord record = GetRecord(viewer, quest);
            if (record == null)
                continue;

            visible.Add(quest);
            signature.Append('|').Append(quest.questId).Append('|')
                .Append(LabelText(ButtonTexts.journalEntry, DefaultButtonTexts.journalEntry,
                    quest: quest, status: StatusName(record.status)))
                .Append('|').Append((int)record.status);
        }

        QuestData selected = visible.Find(q => q.questId == selectedQuestId);
        if (selected == null)
        {
            selected = visible.Count > 0 ? visible[0] : null;
            selectedQuestId = selected != null ? selected.questId : null;
        }

        if (selectedQuestId != null)
            selections[category] = selectedQuestId;

        if (signature.ToString() != listSignature)
        {
            listSignature = signature.ToString();

            foreach (QuestListRowView row in rows.Values)
            {
                if (row == null) continue;
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
            rows.Clear();

            foreach (QuestData quest in visible)
            {
                string id = quest.questId;
                QuestRecord record = GetRecord(viewer, quest);
                QuestListRowView row = Instantiate(canvasView.questRowTemplate,
                    canvasView.questListContent, false);
                row.name = "QuestRow_" + id;
                row.Setup(LabelText(ButtonTexts.journalEntry, DefaultButtonTexts.journalEntry,
                    quest: quest, status: StatusName(record.status)), StatusName(record.status),
                    id == selectedQuestId, () => SelectQuest(id));
                row.gameObject.SetActive(true);
                rows.Add(id, row);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(canvasView.questListContent);
            canvasView.questListScroll.verticalNormalizedPosition = 1f;
        }

        foreach (var pair in rows)
            if (pair.Value != null) pair.Value.SetSelected(pair.Key == selectedQuestId);

        RefreshDetails(selected, selected != null ? GetRecord(viewer, selected) : null);
    }

    private void SelectQuest(string id)
    {
        if (rows.ContainsKey(id))
        {
            selectedQuestId = id;
            selections[category] = id;
            detailsSignature = "";
            nextRefresh = 0f;
        }
    }

    private void RefreshDetails(QuestData quest, QuestRecord record)
    {
        string title = quest != null ? quest.questName : "No quests";
        string status = record != null ? StatusName(record.status) : "";
        string description = quest != null ? quest.description :
            "No accepted quests in this category.";
        string objectives = quest != null ? ObjectivesText(quest, record) : "";
        string rewards = quest != null ? RewardsText(quest) : "";

        string signature = title + "|" + status + "|" + description + "|" + objectives + "|" + rewards;
        if (signature == detailsSignature)
            return;

        bool resetScroll = string.IsNullOrEmpty(detailsSignature);
        detailsSignature = signature;
        canvasView.questTitle.text = title;
        SetOptionalText(canvasView.questStatus, status);
        SetOptionalText(canvasView.questDescription, description);
        SetOptionalText(canvasView.questObjectives, objectives);
        SetOptionalText(canvasView.questRewards, rewards);

        if (resetScroll)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(canvasView.detailsScroll.content);
            canvasView.detailsScroll.verticalNormalizedPosition = 1f;
        }
    }

    private static void SetOptionalText(TMP_Text text, string value)
    {
        text.text = value;
        text.gameObject.SetActive(!string.IsNullOrWhiteSpace(value));
    }

    private void RefreshDialogue(QuestDatabase db, QuestViewer viewer)
    {
        if (pendingRequest != 0 && Time.unscaledTime >= pendingUntil)
        {
            pendingRequest = 0;
            message = "No response. Please try again.";
        }

        List<QuestData> offers = new List<QuestData>();
        foreach (QuestData quest in db.quests)
        {
            if (currentNpc.CanOffer(quest) && viewer.CanAccept(quest))
                offers.Add(quest);
        }

        QuestData selected = string.IsNullOrEmpty(offerQuestId)
            ? null : db.GetQuest(offerQuestId);
        bool offering = conversationStep == ConversationStep.OfferLines ||
            conversationStep == ConversationStep.OfferReview;

        if (pendingRequest == 0)
        {
            if ((offering && (selected == null || !offers.Contains(selected))) ||
                (conversationStep == ConversationStep.ObjectiveLines &&
                    !CanTalkObjective(selected, viewer, objectiveIndex)) ||
                (conversationStep == ConversationStep.DeliveryLines &&
                    !CanDeliverObjective(selected, viewer, objectiveIndex, currentNpc)) ||
                (conversationStep == ConversationStep.WorldObjectiveLines &&
                    !CanWorldObjective(selected, viewer, objectiveIndex, currentNpc)) ||
                (conversationStep == ConversationStep.BoardDetails &&
                    !CanReviewBoardQuest(selected, viewer)) ||
                (conversationStep == ConversationStep.CompletionLines &&
                    !CanTurnIn(selected, viewer)))
            {
                ResetConversation();
                selected = null;
            }
        }

        // Each refresh starts from the default, then the current page can override it.
        // Never leak the previous NPC's art into a different conversation.
        dialoguePagePortrait = currentNpc.dialoguePortrait;
        string speaker = currentNpc.npcName;
        string rewardPreview = "";
        StringBuilder body = new StringBuilder();
        List<Option> options = new List<Option>();

        switch (conversationStep)
        {
            case ConversationStep.OfferLines:
                RenderLines(GetLines(selected?.offerDialogue), selected?.questName ?? "", ref speaker, body, options,
                    () => SetConversationStep(ConversationStep.OfferReview));
                break;

            case ConversationStep.OfferReview:
                if (selected == null) break;
                List<QuestOfferDialogueLine> offerLines = GetLines(selected.offerDialogue);
                dialoguePagePortrait = selected.offerReviewPortrait != null
                    ? selected.offerReviewPortrait
                    : ResolveDialoguePortrait(offerLines, offerLines.Count - 1, currentNpc.dialoguePortrait);
                AppendQuest(body, selected, null, QuestStatus.NotStarted);
                rewardPreview = RewardsText(selected);
                ServerOption(options, LabelText(ButtonTexts.acceptQuest, DefaultButtonTexts.acceptQuest,
                    selected.acceptButtonText, quest: selected), QuestNpcAction.Accept, selected.questId);
                LocalOption(options, LabelText(ButtonTexts.declineQuest, DefaultButtonTexts.declineQuest,
                    selected.declineButtonText, quest: selected), "decline", ResetConversation);
                break;

            case ConversationStep.SmallTalk:
                BuildSmallTalkMenu(body, options);
                break;

            case ConversationStep.SmallTalkLines:
                RenderSmallTalk(viewer, ref speaker, body, options, ref rewardPreview);
                break;

            case ConversationStep.ObjectiveLines:
                if (selected == null || objectiveIndex < 0 ||
                    objectiveIndex >= selected.objectives.Length) break;
                RenderQuestActionLines(
                    GetLines(selected.objectives[objectiveIndex].objectiveDialogue),
                    selected.questName + "\n" + selected.objectives[objectiveIndex].description,
                    ref speaker, body, options,
                    LabelText(ButtonTexts.finishObjective, DefaultButtonTexts.finishObjective,
                        selected.objectives[objectiveIndex].finishButtonText,
                        quest: selected, objective: selected.objectives[objectiveIndex]),
                    QuestNpcAction.FinishObjective,
                    selected.questId, objectiveIndex);
                break;

            case ConversationStep.DeliveryLines:
                RenderDelivery(selected, viewer, ref speaker, body, options);
                break;

            case ConversationStep.BoardDetails:
                if (selected == null) break;
                AppendQuest(body, selected, GetRecord(viewer, selected), viewer.Status(selected));
                rewardPreview = RewardsText(selected);
                LocalOption(options, LabelText(ButtonTexts.back, DefaultButtonTexts.back), "back", ResetConversation);
                break;

            case ConversationStep.WorldObjectiveLines:
                if (selected == null || selected.objectives == null || objectiveIndex < 0 ||
                    objectiveIndex >= selected.objectives.Length) break;
                QuestObjectiveData worldObjective = selected.objectives[objectiveIndex];
                bool rescue = worldObjective.objectiveType == QuestObjectiveType.RescueNPC;
                RenderQuestActionLines(GetLines(worldObjective.objectiveDialogue),
                    selected.questName + "\n" + worldObjective.description,
                    ref speaker, body, options,
                    LabelText(rescue ? ButtonTexts.finishRescueObjective : ButtonTexts.finishInteractObjective,
                        rescue ? DefaultButtonTexts.finishRescueObjective : DefaultButtonTexts.finishInteractObjective,
                        worldObjective.finishButtonText, quest: selected, objective: worldObjective),
                    rescue ? QuestNpcAction.RescueObjective : QuestNpcAction.InteractObjective,
                    selected.questId, objectiveIndex);
                break;

            case ConversationStep.CompletionLines:
                if (selected == null) break;
                List<QuestOfferDialogueLine> completionLines = GetLines(selected.completionDialogue);
                string completionSummary = "";
                if (completionLines.Count == 0)
                {
                    StringBuilder summary = new StringBuilder();
                    AppendQuest(summary, selected, GetRecord(viewer, selected), QuestStatus.ReadyToTurnIn);
                    completionSummary = summary.ToString();
                }
                if (offerPageIndex + 1 >= completionLines.Count)
                    rewardPreview = RewardsText(selected);
                RenderQuestActionLines(completionLines,
                    completionSummary, ref speaker, body, options,
                    LabelText(ButtonTexts.completeQuest, DefaultButtonTexts.completeQuest,
                        selected.completeButtonText, quest: selected), QuestNpcAction.Complete,
                    selected.questId);
                break;

            default:
                BuildNormalDialogue(db, viewer, offers, body, options);
                break;
        }

        if (pendingRequest != 0)
        {
            options.Clear();
            body.AppendLine().Append("Waiting for confirmation...");
        }
        else
        {
            LocalOption(options, LabelText(ButtonTexts.leave, DefaultButtonTexts.leave), "leave", Close);
        }
        // Portrait updates independently of the text signature, including two
        // otherwise identical pages with different art.
        ApplyDialoguePortrait(dialoguePagePortrait);
        RenderDialogue(speaker, body.ToString(), options, rewardPreview);
    }

    private void OpenSmallTalkMenu()
    {
        smallTalkTopicId = null;
        offerQuestId = null;
        objectiveIndex = -1;
        offerPageIndex = 0;
        SetConversationStep(ConversationStep.SmallTalk);
    }

    private void BuildSmallTalkMenu(StringBuilder body, List<Option> options)
    {
        body.Append(currentNpc.idleDialogue);
        int topics = 0;
        if (currentNpc.smallTalkTopics != null)
        {
            foreach (SmallTalkTopic topic in currentNpc.smallTalkTopics)
            {
                if (topic == null || currentNpc.GetSmallTalkTopic(topic.topicId) != topic)
                    continue;

                string id = topic.topicId;
                LocalOption(options, topic.buttonText, "smalltalk_" + id, () =>
                {
                    smallTalkTopicId = id;
                    offerPageIndex = 0;
                    SetConversationStep(ConversationStep.SmallTalkLines);
                });
                topics++;
            }
        }

        // Old NPCs retain their original anecdote when no topics were configured.
        if (topics == 0 && GetLines(currentNpc.smallTalkDialogue).Count > 0)
            LocalOption(options, LabelText(ButtonTexts.legacyChat, DefaultButtonTexts.legacyChat), "smalltalk_legacy", () =>
            {
                smallTalkTopicId = null;
                offerPageIndex = 0;
                SetConversationStep(ConversationStep.SmallTalkLines);
            });

        LocalOption(options, LabelText(ButtonTexts.back, DefaultButtonTexts.back), "back", ResetConversation);

    }

    private void RenderSmallTalk(QuestViewer viewer, ref string speaker,
        StringBuilder body, List<Option> options, ref string rewardPreview)
    {
        SmallTalkTopic topic = currentNpc.GetSmallTalkTopic(smallTalkTopicId);
        if (smallTalkTopicId != null && topic == null)
        {
            OpenSmallTalkMenu();
            return;
        }

        List<QuestOfferDialogueLine> lines = GetLines(
            topic != null ? topic.dialogue : currentNpc.smallTalkDialogue);
        RenderLine(lines, topic != null ? topic.buttonText : currentNpc.idleDialogue, ref speaker, body);

        if (offerPageIndex + 1 < lines.Count)
            LocalOption(options, LabelText(ButtonTexts.next, DefaultButtonTexts.next), "smalltalk_next_" + offerPageIndex, AdvancePage);
        else if (topic != null && topic.HasReward)
        {
            string key = SmallTalkTopic.ClaimKey(currentNpc.npcId, topic.topicId);
            bool alreadyClaimed = viewer.Personal.HasSmallTalkClaim(key);
            bool canClaim = true;

            if (topic.rewardLimit == SmallTalkRewardLimit.OncePerDungeon)
            {
                SmallTalkDungeonScope scope = SmallTalkDungeonScope.FindForScene(currentNpc.gameObject.scene);
                canClaim = scope != null;
                alreadyClaimed = scope != null &&
                    scope.HasLocalClaim(viewer.Participant.CharacterId, key);
            }

            if (alreadyClaimed)
            {
                body.AppendLine().AppendLine().Append("Reward already received.");
                LocalOption(options, LabelText(ButtonTexts.finish, DefaultButtonTexts.finish), "finish", OpenSmallTalkMenu);
            }
            else if (!canClaim)
            {
                // Outside the dungeon, treat this topic as a normal conversation.
                LocalOption(options, LabelText(ButtonTexts.finish, DefaultButtonTexts.finish), "finish", OpenSmallTalkMenu);
            }
            else
            {
                rewardPreview = RewardsText(topic.rewards);
                ServerOption(options, LabelText(ButtonTexts.claimReward, DefaultButtonTexts.claimReward), QuestNpcAction.ClaimSmallTalk, topic.topicId);
            }
        }
        else
            LocalOption(options, LabelText(ButtonTexts.finish, DefaultButtonTexts.finish), "finish", OpenSmallTalkMenu);

        LocalOption(options, LabelText(ButtonTexts.back, DefaultButtonTexts.back), "back", OpenSmallTalkMenu);

    }

    private bool CanTalkObjective(QuestData quest, QuestViewer viewer, int index)
    {
        if (quest == null || quest.objectives == null || currentNpc == null ||
            !currentNpc.SupportsObjective(QuestObjectiveType.TalkToNPC)) return false;
        QuestRecord record = GetRecord(viewer, quest);
        return record != null && record.CanAdvanceObjective(quest, index,
            QuestObjectiveType.TalkToNPC, currentNpc.npcId);
    }

    private static bool CanWorldObjective(QuestData quest, QuestViewer viewer, int index, QuestNpc npc)
    {
        if (quest == null || viewer == null || npc == null || quest.objectives == null ||
            index < 0 || index >= quest.objectives.Length) return false;

        QuestObjectiveData objective = quest.objectives[index];
        if (objective == null ||
            (objective.objectiveType != QuestObjectiveType.Interact &&
             objective.objectiveType != QuestObjectiveType.RescueNPC) ||
            !npc.SupportsObjective(objective.objectiveType))
            return false;

        QuestRecord record = GetRecord(viewer, quest);
        return record != null && record.CanAdvanceObjective(quest, index,
            objective.objectiveType, npc.npcId);
    }

    private bool CanReviewBoardQuest(QuestData quest, QuestViewer viewer)
    {
        if (quest == null || currentNpc == null || !currentNpc.IsBoard || !currentNpc.CanOffer(quest))
            return false;
        QuestStatus status = viewer.Status(quest);
        return status == QuestStatus.Active ||
            (status == QuestStatus.ReadyToTurnIn && !currentNpc.CanTurnIn(quest));
    }

    private static bool CanDeliverObjective(QuestData quest, QuestViewer viewer, int index, QuestNpc npc)
    {
        if (quest == null || viewer == null || npc == null || !npc.SupportsQuest(quest)) return false;
        QuestRecord record = GetRecord(viewer, quest);
        return record != null && record.CanDeliverObjective(quest, index, npc.npcId);
    }

    private static string DeliveryItemName(QuestObjectiveData objective)
    {
        return objective.deliveryItem != null &&
            !string.IsNullOrWhiteSpace(objective.deliveryItem.itemName)
            ? objective.deliveryItem.itemName : objective.TargetId;
    }

    private int OwnedDeliveryAmount(QuestObjectiveData objective)
    {
        PlayerInventory inventory = player != null ? player.GetComponent<PlayerInventory>() : null;
        return inventory != null ? inventory.GetQuestDeliveryAmount(objective.TargetId) : 0;
    }

    private void RenderDelivery(QuestData quest, QuestViewer viewer, ref string speaker,
        StringBuilder body, List<Option> options)
    {
        if (quest == null || quest.objectives == null || objectiveIndex < 0 ||
            objectiveIndex >= quest.objectives.Length) return;
        QuestObjectiveData objective = quest.objectives[objectiveIndex];
        QuestRecord record = GetRecord(viewer, quest);
        if (objective == null || record == null) return;

        List<QuestOfferDialogueLine> lines = GetLines(objective.objectiveDialogue);
        RenderLine(lines, quest.questName + "\n" + objective.description, ref speaker, body);
        if (offerPageIndex + 1 < lines.Count)
            LocalOption(options, LabelText(ButtonTexts.next, DefaultButtonTexts.next), "next_" + offerPageIndex, AdvancePage);
        else
        {
            int remaining = record.RemainingObjectiveAmount(quest, objectiveIndex);
            int owned = OwnedDeliveryAmount(objective);
            string itemName = DeliveryItemName(objective);
            body.AppendLine().AppendLine().Append("Required: ").Append(remaining).Append(" × ").Append(itemName)
                .AppendLine().Append("In inventory: ").Append(owned).Append("/").Append(remaining);
            if (remaining > 0 && owned >= remaining)
            {
                string label = LabelText(ButtonTexts.confirmDelivery, DefaultButtonTexts.confirmDelivery,
                    objective.finishButtonText, quest: quest, objective: objective, amount: remaining);
                ServerOption(options, label, QuestNpcAction.DeliverItem, quest.questId, objectiveIndex);
            }
            else if (remaining > 0)
                body.AppendLine().Append("<color=#EF9999>Not enough items.</color>");
        }
        LocalOption(options, LabelText(ButtonTexts.back, DefaultButtonTexts.back), "back", ResetConversation);
    }

    private bool CanTurnIn(QuestData quest, QuestViewer viewer)
    {
        return quest != null && currentNpc != null &&
            currentNpc.CanTurnIn(quest) &&
            viewer.Status(quest) == QuestStatus.ReadyToTurnIn;
    }

    private void BeginOffer(QuestData quest)
    {
        offerQuestId = quest.questId;
        objectiveIndex = -1;
        offerPageIndex = 0;
        // A quest without an offer conversation goes directly to its review.
        SetConversationStep(GetLines(quest.offerDialogue).Count > 0
            ? ConversationStep.OfferLines : ConversationStep.OfferReview);
    }

    private void BeginQuestAction(QuestData quest, int index, ConversationStep step)
    {
        offerQuestId = quest.questId;
        objectiveIndex = index;
        offerPageIndex = 0;
        SetConversationStep(step);
    }

    private static List<QuestOfferDialogueLine> GetLines(QuestOfferDialogueLine[] source)
    {
        List<QuestOfferDialogueLine> lines = new List<QuestOfferDialogueLine>();
        if (source != null)
            foreach (QuestOfferDialogueLine line in source)
                if (line != null && !string.IsNullOrWhiteSpace(line.text))
                    lines.Add(line);
        return lines;
    }

    private void SetConversationStep(ConversationStep step)
    {
        conversationStep = step;
        dialogueSignature = "";
        message = "";
        nextRefresh = 0f;
    }

    private void ResetConversation()
    {
        smallTalkTopicId = null;
        offerQuestId = null;
        objectiveIndex = -1;
        offerPageIndex = 0;
        SetConversationStep(ConversationStep.Normal);
    }

    private void ApplyDialoguePortrait(Sprite portrait)
    {
        if (canvasView == null || canvasView.npcPortrait == null) return;

        Image image = canvasView.npcPortrait;
        if (image.sprite != portrait)
            image.sprite = portrait;
        if (image.enabled != (portrait != null))
            image.enabled = portrait != null;
    }

    private static Sprite ResolveDialoguePortrait(List<QuestOfferDialogueLine> lines,
        int page, Sprite defaultPortrait)
    {
        // Resolve from the actual sequence, not from stale UI state. This works
        // even after a Back, a new NPC, or an automatic refresh.
        for (int i = Math.Min(page, lines.Count - 1); i >= 0; i--)
        {
            QuestOfferDialogueLine line = lines[i];
            if (line.portraitOverride != null)
                return line.portraitOverride;

            if (!line.keepPreviousPortrait)
                break;
        }
        return defaultPortrait;
    }

    private void RenderLine(List<QuestOfferDialogueLine> lines, string fallback,
        ref string speaker, StringBuilder body)
    {
        if (lines.Count == 0)
        {
            body.Append(fallback);
            return;
        }
        int page = Mathf.Clamp(offerPageIndex, 0, lines.Count - 1);
        dialoguePagePortrait = ResolveDialoguePortrait(lines, page, currentNpc.dialoguePortrait);
        QuestOfferDialogueLine line = lines[page];
        if (line.speaker == QuestDialogueSpeaker.Player)
            speaker = player.CharacterName.Value.ToString();
        body.Append(line.text);
    }

    private void AdvancePage()
    {
        offerPageIndex++;
        dialogueSignature = "";
        nextRefresh = 0f;
    }

    private void RenderLines(List<QuestOfferDialogueLine> lines, string fallback,
        ref string speaker, StringBuilder body, List<Option> options, Action finish)
    {
        RenderLine(lines, fallback, ref speaker, body);
        LocalOption(options, LabelText(ButtonTexts.next, DefaultButtonTexts.next), "next_" + offerPageIndex,
            offerPageIndex + 1 < lines.Count ? (Action)AdvancePage : finish);
        LocalOption(options, LabelText(ButtonTexts.back, DefaultButtonTexts.back), "back", ResetConversation);

    }

    private void RenderQuestActionLines(List<QuestOfferDialogueLine> lines,
        string fallback, ref string speaker, StringBuilder body, List<Option> options,
        string finishLabel, QuestNpcAction action, string id, int index = -1)
    {
        RenderLine(lines, fallback, ref speaker, body);
        if (offerPageIndex + 1 < lines.Count)
            LocalOption(options, LabelText(ButtonTexts.next, DefaultButtonTexts.next), "next_" + offerPageIndex, AdvancePage);
        else
            ServerOption(options, finishLabel, action, id, index);
        LocalOption(options, LabelText(ButtonTexts.back, DefaultButtonTexts.back), "back", ResetConversation);

    }

    private void BuildNormalDialogue(QuestDatabase db, QuestViewer viewer, List<QuestData> offers,
        StringBuilder body, List<Option> options)
    {
        // A neutral greeting, then all available conversation topics.
        body.Append(currentNpc.idleDialogue);

        if (currentNpc.IsNormalNpc)
            LocalOption(options, LabelText(ButtonTexts.talk, DefaultButtonTexts.talk), "talk", OpenSmallTalkMenu);

        // Each new quest starts its own dialogue immediately, without a second menu.
        foreach (QuestData quest in offers)
        {
            QuestData capturedQuest = quest;
            LocalOption(options, LabelText(ButtonTexts.newQuest, DefaultButtonTexts.newQuest,
                quest.offerButtonText, quest: quest),
                "offer_" + quest.questId, () => BeginOffer(capturedQuest));
        }

        // Target NPC need not be the giver or turn-in NPC.
        foreach (QuestData quest in db.quests)
        {
            if (quest == null) continue;
            QuestData capturedQuest = quest;

            if (quest.objectives != null)
            {
                List<int> eligible = new List<int>();
                for (int i = 0; i < quest.objectives.Length; i++)
                    if (CanTalkObjective(quest, viewer, i)) eligible.Add(i);

                foreach (int i in eligible)
                {
                    int capturedIndex = i;
                    QuestObjectiveData objective = quest.objectives[i];
                    string label = LabelText(
                        eligible.Count > 1 ? ButtonTexts.multipleObjectives : ButtonTexts.objective,
                        eligible.Count > 1 ? DefaultButtonTexts.multipleObjectives : DefaultButtonTexts.objective,
                        objective.menuButtonText, quest: quest, objective: objective);

                    LocalOption(options, label, "objective_" + quest.questId + "_" + i,
                        () => BeginQuestAction(capturedQuest, capturedIndex, ConversationStep.ObjectiveLines));
                }

                for (int i = 0; i < quest.objectives.Length; i++)
                {
                    if (!CanWorldObjective(quest, viewer, i, currentNpc)) continue;
                    int capturedIndex = i;
                    QuestObjectiveData objective = quest.objectives[i];
                    bool rescue = objective.objectiveType == QuestObjectiveType.RescueNPC;
                    LocalOption(options, LabelText(
                        rescue ? ButtonTexts.rescueObjective : ButtonTexts.interactObjective,
                        rescue ? DefaultButtonTexts.rescueObjective : DefaultButtonTexts.interactObjective,
                        objective.menuButtonText, quest: quest, objective: objective),
                        "world_objective_" + quest.questId + "_" + i,
                        () => BeginQuestAction(capturedQuest, capturedIndex, ConversationStep.WorldObjectiveLines));
                }

                for (int i = 0; i < quest.objectives.Length; i++)
                {
                    if (!CanDeliverObjective(quest, viewer, i, currentNpc)) continue;
                    int capturedIndex = i;
                    QuestObjectiveData objective = quest.objectives[i];
                    int remaining = GetRecord(viewer, quest).RemainingObjectiveAmount(quest, i);
                    LocalOption(options, LabelText(ButtonTexts.delivery, DefaultButtonTexts.delivery,
                        objective.menuButtonText, quest: quest, objective: objective, amount: remaining),
                        "delivery_" + quest.questId + "_" + i,
                        () => BeginQuestAction(capturedQuest, capturedIndex, ConversationStep.DeliveryLines));
                }
            }

            if (CanReviewBoardQuest(quest, viewer))
            {
                LocalOption(options, LabelText(ButtonTexts.boardActive, DefaultButtonTexts.boardActive,
                    quest: quest, status: StatusName(viewer.Status(quest))), "board_review_" + quest.questId,
                    () => BeginQuestAction(capturedQuest, -1, ConversationStep.BoardDetails));
            }

            if (CanTurnIn(quest, viewer))
            {
                LocalOption(options, LabelText(ButtonTexts.turnInQuest, DefaultButtonTexts.turnInQuest,
                    quest.turnInButtonText, quest: quest),
                    "turnin_" + quest.questId,
                    () => BeginQuestAction(capturedQuest, -1, ConversationStep.CompletionLines));
            }
        }

    }

    private static void LocalOption(List<Option> options, string label, string key, Action invoke)
    {
        options.Add(new Option { label = label, key = key, invoke = invoke });
    }

    private void ServerOption(List<Option> options, string label, QuestNpcAction action,
        string id, int index = -1)
    {
        QuestNpc npc = currentNpc;
        LocalOption(options, label, action + "_" + id + "_" + index, () =>
        {
            if (player == null || currentNpc != npc || pendingRequest != 0) return;
            if (requestCounter == int.MaxValue) requestCounter = 0;
            pendingRequest = ++requestCounter;
            pendingAction = action;
            pendingUntil = Time.unscaledTime + 10f;
            message = "";
            dialogueSignature = "";
            nextRefresh = 0f;
            player.RequestQuestNpc(npc, action, id, index, pendingRequest);
        });
    }

    private void RenderDialogue(string speaker, string body, List<Option> options, string rewardPreview)
    {
        // Old canvases still display reward text inline until upgraded.
        if (!canvasView.HasDialogueRewards && !string.IsNullOrWhiteSpace(rewardPreview))
            body += "\n\n" + rewardPreview;

        StringBuilder signature = new StringBuilder(speaker + "|" + body + "|" + message + "|" + rewardPreview);
        foreach (Option option in options)
            signature.Append('|').Append(option.key).Append('|').Append(option.label);

        if (signature.ToString() == dialogueSignature)
            return;
        dialogueSignature = signature.ToString();

        canvasView.npcName.text = speaker;
        canvasView.dialogueBody.text = body;
        canvasView.dialogueFeedback.text = message;
        if (canvasView.HasDialogueRewards)
        {
            canvasView.dialogueRewardsText.text = rewardPreview;
            canvasView.dialogueRewardsPanel.SetActive(!string.IsNullOrWhiteSpace(rewardPreview));
        }

        foreach (Button button in dialogueButtons)
        {
            if (button == null) continue;
            button.gameObject.SetActive(false);
            Destroy(button.gameObject);
        }
        dialogueButtons.Clear();

        foreach (Option option in options)
        {
            Option captured = option;
            Button button = Instantiate(canvasView.dialogueButtonTemplate,
                canvasView.dialogueActions, false);
            button.name = option.key;
            button.GetComponentInChildren<TMP_Text>(true).text = option.label;
            string renderedSignature = dialogueSignature;
            button.onClick.AddListener(() =>
            {
                if (window == Window.Dialogue && pendingRequest == 0 &&
                    dialogueSignature == renderedSignature)
                    captured.invoke?.Invoke();
            });
            button.gameObject.SetActive(true);
            dialogueButtons.Add(button);
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(canvasView.dialogueScroll.content);
        canvasView.dialogueScroll.verticalNormalizedPosition = 1f;

        if (canvasView.dialogueActionsScroll != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(canvasView.dialogueActionsScroll.content);
            canvasView.dialogueActionsScroll.verticalNormalizedPosition = 1f;
        }
    }

    private void OnResult(int requestId, bool ok, string detail)
    {
        if (window != Window.Dialogue || pendingRequest == 0 ||
            pendingRequest != requestId) return;

        pendingRequest = 0;
        if (ok)
        {
            if (pendingAction == QuestNpcAction.ClaimSmallTalk)
                OpenSmallTalkMenu();
            else
                ResetConversation();
        }
        bool showReceipt = pendingAction == QuestNpcAction.ClaimSmallTalk ||
            pendingAction == QuestNpcAction.DeliverItem ||
            (pendingAction == QuestNpcAction.Complete && detail != "Done.");
        message = !ok || showReceipt ? detail : "";
        dialogueSignature = "";
        nextRefresh = 0f;
    }

    private static QuestRecord GetRecord(QuestViewer viewer, QuestData quest)
    {
        return (quest.IsSharedHubQuest ? viewer.Hub : viewer.Personal).GetRecord(quest.questId);
    }

    private static string StatusName(QuestStatus status)
    {
        return status == QuestStatus.NotStarted ? "Available" :
            status == QuestStatus.ReadyToTurnIn ? "Ready to turn in" : status.ToString();
    }

    private static string ObjectivesText(QuestData quest, QuestRecord record)
    {
        if (quest.objectives == null || quest.objectives.Length == 0)
            return "";

        StringBuilder body = new StringBuilder("<b>Objectives</b>\n");

        foreach (QuestObjectiveData objective in quest.objectives)
        {
            if (objective == null) continue;
            int amount = record?.GetObjective(objective.objectiveId)?.amount ?? 0;
            string description = !string.IsNullOrWhiteSpace(objective.description)
                ? objective.description
                : objective.objectiveType == QuestObjectiveType.DeliverItem
                    ? "Deliver " + DeliveryItemName(objective)
                    : objective.objectiveType + " " + objective.TargetId;
            bool done = amount >= objective.requiredAmount;
            body.Append(done ? "<color=#8AC58C>  ✓ " : "  • ")
                .Append(description).Append("  ").Append(amount).Append("/").Append(objective.requiredAmount);
            if (done) body.Append("</color>");
            body.AppendLine();
        }

        return body.ToString().TrimEnd();
    }

    private static string RewardsText(QuestData quest) => RewardsText(quest.rewards);

    private static string RewardsText(QuestRewardData rewards)
    {
        if (rewards == null || !rewards.HasRewards)
            return "";

        StringBuilder body = new StringBuilder("<b>Rewards</b>\n");
        if (rewards.experience > 0) body.AppendLine(rewards.experience + " XP");
        if (rewards.items != null)
            foreach (QuestItemReward line in rewards.items)
                if (line != null && line.item != null)
                    body.AppendLine(line.amount + "× " + line.item.itemName);

        if (rewards.HasRandomRewards)
        {
            body.AppendLine().Append("<b>Random rewards (")
                .Append(rewards.randomRolls).AppendLine(rewards.randomRolls == 1 ? " roll)</b>" : " rolls)</b>");
            foreach (RandomQuestRewardEntry entry in rewards.randomPool)
            {
                if (entry == null || !entry.IsValid()) continue;

                string amount = entry.minAmount == entry.maxAmount
                    ? entry.minAmount.ToString()
                    : entry.minAmount + "–" + entry.maxAmount;
                if (entry.kind == RandomQuestRewardKind.Experience)
                    body.Append(amount).AppendLine(" XP");
                else
                    body.Append(amount).Append("× ").AppendLine(entry.item.itemName);
            }
        }

        return body.ToString().TrimEnd();
    }

    private static void AppendQuest(StringBuilder body, QuestData quest, QuestRecord record, QuestStatus status)
    {
        body.Append("<b>").Append(quest.questName).Append("</b>  <color=#D1AD70>[")
            .Append(StatusName(status)).AppendLine("]</color>");
        if (!string.IsNullOrWhiteSpace(quest.description))
            body.AppendLine(quest.description);
        body.AppendLine(ObjectivesText(quest, record));
        body.AppendLine();
    }
}
