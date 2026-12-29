using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

// This view is generated once in edit mode, then edited freely in the Canvas.
[DisallowMultipleComponent]
public class DungeonMapSelectionUI : MonoBehaviour
{
    private static DungeonMapSelectionUI instance;
    public static bool IsOpen => instance != null && instance.portal != null &&
        instance.panel != null && instance.panel.activeInHierarchy;

    [Header("Canvas references")]
    public GameObject panel;
    public Transform listContent;
    public DungeonMapRowView rowTemplate;
    public TMP_Text title;
    public Image preview;
    public TMP_Text mapName;
    public TMP_Text description;
    public TMP_Text availability;
    public TMP_Text partySelection;
    public TMP_Text readyCount;
    public TMP_Text message;
    public Button selectButton;
    public TMP_Text selectLabel;
    public Button readyButton;
    public TMP_Text readyLabel;
    public Button leaveButton;
    public TMP_Text leaveLabel;

    [Header("Expedition options")]
    public GameObject tierOptionsPanel;
    public Button tier1Button;
    public Button tier2Button;
    public Button tier3Button;
    public Button normalModeButton;
    public Button depthModeButton;
    public TMP_Text expeditionProgress;
    public Button dayButton;
    public Button nightButton;
    public TMP_Text timePreview;

    [Header("Editable text")]
    public string titleText = "Choose expedition";
    public string availableText = "Available";
    public string lockedText = "Locked";
    public string selectedText = "Selected";
    public string noMapText = "Choose a map";
    public string noPartyMapText = "Host has not selected a map";
    public string hostWaitingText = "Only the host can select a map";
    public string selectText = "Select map";
    public string selectedButtonText = "Selected";
    public string readyText = "Ready";
    public string unreadyText = "Not ready";
    public string preparingText = "Preparing...";
    public string leaveText = "Leave";
    public string readyCountFormat = "Ready: {ready}/{total}";
    public string partyMapFormat = "Party map: {map}";
    public string portalInstruction = "W at the portal to ready";
    public string entryCountFormat = "Entries: {count}";
    public string unlimitedEntriesText = "Unlimited";
    public string storyEntriesText = "Story access";
    public string unknownEntriesText = "Checking entries...";

    [Header("Editable status colors")]
    public Color availableColor = new Color(0.65f, 0.87f, 0.59f);
    public Color lockedColor = new Color(0.92f, 0.50f, 0.47f);
    public Color selectedColor = new Color(0.96f, 0.79f, 0.47f);
    public Color selectedRowColor = new Color(0.35f, 0.29f, 0.19f);
    public Color defaultRowColor = new Color(0.18f, 0.17f, 0.16f);

    private readonly List<DungeonMapRowView> rows = new List<DungeonMapRowView>();
    private DungeonPortal portal;
    private ExpeditionStation station;
    private int previewIndex = -1;
    private float nextRefresh;
    private DungeonTier previewTier = DungeonTier.T1;
    private ExpeditionMode previewMode = ExpeditionMode.Normal;
    private uint observedRevision;
    private ExpeditionTimeOfDay previewTime;

    private bool HasTierControls =>
        tier1Button != null && tier2Button != null && tier3Button != null &&
        normalModeButton != null && depthModeButton != null && expeditionProgress != null;


    private bool IsConfigured => panel != null && panel != gameObject &&
        listContent != null && rowTemplate != null && rowTemplate.IsConfigured &&
        mapName != null && description != null && availability != null &&
        partySelection != null && readyCount != null && message != null &&
        selectButton != null && selectLabel != null && leaveButton != null;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            if (panel != null) panel.SetActive(false);
            enabled = false;
            return;
        }
        if (!IsConfigured)
        {
            Debug.LogError("[MapSelection] Generate and assign the map Canvas in edit mode.", this);
            if (panel != null && panel != gameObject) panel.SetActive(false);
            enabled = false;
            return;
        }
        instance = this;
        rowTemplate.gameObject.SetActive(false);
        panel.SetActive(false);

        selectButton.onClick.AddListener(SelectPreview);
        if (readyButton != null) readyButton.gameObject.SetActive(false);
        leaveButton.onClick.AddListener(Leave);
        SceneManager.activeSceneChanged += OnSceneChanged;
        if (tier1Button != null) tier1Button.onClick.AddListener(PreviewTier1);
        if (tier2Button != null) tier2Button.onClick.AddListener(PreviewTier2);
        if (tier3Button != null) tier3Button.onClick.AddListener(PreviewTier3);
        if (normalModeButton != null) normalModeButton.onClick.AddListener(PreviewNormal);
        if (depthModeButton != null) depthModeButton.onClick.AddListener(PreviewDepth);
        if (dayButton != null) dayButton.onClick.AddListener(PreviewDay);
        if (nightButton != null) nightButton.onClick.AddListener(PreviewNight);
        if (!HasTierControls)
            Debug.LogWarning("[MapSelection] Assign all tier/mode buttons and Expedition Progress in the Canvas.", this);
    }

    private void OnDestroy()
    {
        if (instance != this) return;
        instance = null;
        SceneManager.activeSceneChanged -= OnSceneChanged;
        selectButton.onClick.RemoveListener(SelectPreview);
        leaveButton.onClick.RemoveListener(Leave);
        if (tier1Button != null) tier1Button.onClick.RemoveListener(PreviewTier1);
        if (tier2Button != null) tier2Button.onClick.RemoveListener(PreviewTier2);
        if (tier3Button != null) tier3Button.onClick.RemoveListener(PreviewTier3);
        if (normalModeButton != null) normalModeButton.onClick.RemoveListener(PreviewNormal);
        if (depthModeButton != null) depthModeButton.onClick.RemoveListener(PreviewDepth);
        if (dayButton != null) dayButton.onClick.RemoveListener(PreviewDay);
        if (nightButton != null) nightButton.onClick.RemoveListener(PreviewNight);
    }

    private void OnDisable()
    {
        if (instance == this) Close();
    }

    private void OnSceneChanged(Scene previous, Scene next) => Close();

    public static void OpenFor(DungeonPortal requested)
    {
        if (instance == null || !instance.isActiveAndEnabled)
        {
            Debug.LogWarning("[MapSelection] Generate Map Selection Canvas from Tools/Quests in Menu.");
            return;
        }
        if (requested == null || !requested.UsesMapSelection || requested.IsPreparing ||
            requested.ReadySystem == null || !requested.CanSelectMapLocally() ||
            PauseMenu.IsPaused)
            return;
        instance.Open(requested);
    }

    private void Open(DungeonPortal requested)
    {
        if (portal == requested && IsOpen) return;

        if (portal != null && portal != requested)
            Leave();

        QuestUI quest = FindFirstObjectByType<QuestUI>();
        if (quest != null) quest.Close();

        station = ExpeditionStation.FindFor(requested);
        if (station == null) return;
        portal = requested;
        observedRevision = requested.SelectionRevision;
        int selected = requested.FindMap(requested.SelectedMapId);
        SetPreviewIndex(selected >= 0 ? selected :
            requested.MapCount > 0 ? 0 : -1);
        BuildRows();
        panel.SetActive(true);
        nextRefresh = 0f;
        Refresh();
    }

    private void BuildRows()
    {
        ClearRows();
        for (int i = 0; i < portal.MapCount; i++)
        {
            int index = i;
            DungeonMapRowView row = Instantiate(rowTemplate, listContent);
            row.gameObject.SetActive(true);
            row.button.onClick.AddListener(() =>
            {
                SetPreviewIndex(index);
                Refresh();
            });
            rows.Add(row);
        }
    }

    private void SetPreviewIndex(int index)
    {
        previewIndex = index;
        bool selected = portal != null && index >= 0 &&
            index == portal.FindMap(portal.SelectedMapId);
        previewTier = selected ? portal.SelectedTier : DungeonTier.T1;
        previewMode = selected ? portal.SelectedMode : ExpeditionMode.Normal;
        previewTime = selected ? portal.SelectedTime : ExpeditionTimeOfDay.Day;
    }

    private bool CanEditOptions => HasTierControls && portal != null && portal.IsHost &&
        !portal.IsPreparing && !PauseMenu.IsPaused && portal.CanSelectMapLocally();

    private void PreviewDay() => SetTime(ExpeditionTimeOfDay.Day);
    private void PreviewNight() => SetTime(ExpeditionTimeOfDay.Night);
    private void SetTime(ExpeditionTimeOfDay time)
    {
        if (!CanEditOptions || portal.GetMap(previewIndex) == null ||
            portal.GetMap(previewIndex).RequiresStoryAccess) return;
        previewTime = time;
        Refresh();
    }

    private void PreviewTier1() => SetPreviewTier(DungeonTier.T1);
    private void PreviewTier2() => SetPreviewTier(DungeonTier.T2);
    private void PreviewTier3() => SetPreviewTier(DungeonTier.T3);
    private void PreviewNormal() => SetPreviewMode(ExpeditionMode.Normal);
    private void PreviewDepth() => SetPreviewMode(ExpeditionMode.Depth);

    private void SetPreviewTier(DungeonTier tier)
    {
        if (!CanEditOptions || !portal.IsTierUnlocked(previewIndex, tier)) return;
        previewTier = tier;
        if (tier != DungeonTier.T3) previewMode = ExpeditionMode.Normal;
        Refresh();
    }

    private void SetPreviewMode(ExpeditionMode mode)
    {
        if (!CanEditOptions || portal.GetMap(previewIndex) == null) return;
        if (mode == ExpeditionMode.Depth &&
            (previewTier != DungeonTier.T3 || !portal.IsDepthModeUnlocked(previewIndex)))
            return;
        previewMode = mode;
        Refresh();
    }

    private void ClearRows()
    {
        foreach (DungeonMapRowView row in rows)
            if (row != null)
            {
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
        rows.Clear();
    }

    private void Update()
    {
        if (portal == null)
        {
            if (panel != null && panel.activeSelf) Close();
            return;
        }
        if (!portal.IsSpawned || portal.ReadySystem == null ||
            station == null || !station.CanInteractLocally() ||
            SceneManager.GetActiveScene().name != "MapaHUB")
        {
            Close();
            return;
        }
        if (PauseMenu.IsPaused && !portal.IsPreparing)
        {
            Leave();
            return;
        }
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.15f;
        Refresh();
    }

    private void Refresh()
    {
        if (portal == null) return;
        PortalReadySystem ready = portal.ReadySystem;
        if (ready == null) return;

        if (observedRevision != portal.SelectionRevision)
        {
            observedRevision = portal.SelectionRevision;
            if (!portal.IsHost)
                SetPreviewIndex(portal.FindMap(portal.SelectedMapId));
        }

        if (title != null) title.text = titleText;
        if (leaveLabel != null) leaveLabel.text = leaveText;
        int selected = portal.FindMap(portal.SelectedMapId);
        for (int i = 0; i < rows.Count; i++)
        {
            DungeonMapRowView row = rows[i];
            QuestDungeonProfile profile = portal.GetMap(i);
            bool open = string.IsNullOrEmpty(portal.GetMapBlockReason(i));
            row.mapName.text = profile != null ? profile.DisplayName : "Missing map";
            row.status.text = i == selected ? selectedText + (open ? "" : " / " + lockedText)
                : open ? availableText : lockedText;
            if (profile != null)
                row.status.text += " | " + EntryLabel(i, profile);
            row.status.color = !open ? lockedColor : i == selected ? selectedColor : availableColor;
            if (row.icon != null)
            {
                row.icon.sprite = profile != null ? profile.mapPreview : null;
                row.icon.enabled = row.icon.sprite != null;
            }
            if (row.button.targetGraphic is Image bg)
                bg.color = i == previewIndex ? selectedRowColor : defaultRowColor;
        }

        QuestDungeonProfile shown = portal.GetMap(previewIndex);
        QuestDungeonProfile chosen = portal.GetMap(selected);
        string reason = shown != null
            ? portal.GetExpeditionBlockReason(previewIndex, previewTier, previewMode)
            : noMapText;
        bool canShow = shown != null && string.IsNullOrEmpty(reason);
        mapName.text = shown != null ? shown.DisplayName : noMapText;
        description.text = shown != null ? shown.description : "";
        availability.text = canShow ? availableText : lockedText + " — " + reason;
        if (shown != null)
            availability.text = EntryLabel(previewIndex, shown) + "\n" + availability.text;
        availability.color = canShow ? availableColor : lockedColor;
        if (preview != null)
        {
            preview.sprite = shown != null ? shown.mapPreview : null;
            preview.enabled = preview.sprite != null;
        }

        partySelection.text = chosen != null
            ? partyMapFormat.Replace("{map}", chosen.RequiresStoryAccess ? chosen.DisplayName :
                $"{chosen.DisplayName} {portal.SelectedTier} / {portal.SelectedMode} / {portal.SelectedTime}")
            : noPartyMapText;
        RefreshTierOptions(shown);
        bool showTime = shown != null && !shown.RequiresStoryAccess;
        if (dayButton != null) { dayButton.gameObject.SetActive(showTime); dayButton.interactable = showTime && CanEditOptions; }
        if (nightButton != null) { nightButton.gameObject.SetActive(showTime); nightButton.interactable = showTime && CanEditOptions; }
        if (timePreview != null) timePreview.text = showTime ? previewTime.ToString() : "";
        readyCount.text = portalInstruction;

        bool selecting = portal.IsHost && !portal.IsPreparing && !PauseMenu.IsPaused;
        bool sameSelection = previewIndex == selected && selected >= 0 &&
            previewTier == portal.SelectedTier && previewMode == portal.SelectedMode && previewTime == portal.SelectedTime;
        selectButton.interactable = selecting && canShow && !sameSelection;
        selectLabel.text = sameSelection ? selectedButtonText
            : portal.IsHost ? selectText : hostWaitingText;

        bool selectedAvailable = selected >= 0 && string.IsNullOrEmpty(portal.GetMapBlockReason(selected));
        leaveButton.interactable = true;

        message.text = portal.IsPreparing ? preparingText :
            !string.IsNullOrEmpty(ready.QuestBlockReason) ? ready.QuestBlockReason :
            chosen != null && !selectedAvailable ? portal.GetMapBlockReason(selected) : "";
    }

    private void RefreshTierOptions(QuestDungeonProfile profile)
    {
        bool show = profile != null && !profile.RequiresStoryAccess;
        if (tierOptionsPanel != null && tierOptionsPanel != panel)
            tierOptionsPanel.SetActive(show);

        bool edit = show && CanEditOptions;
        if (tier1Button != null)
            tier1Button.interactable = edit && portal.IsTierUnlocked(previewIndex, DungeonTier.T1);
        if (tier2Button != null)
            tier2Button.interactable = edit && portal.IsTierUnlocked(previewIndex, DungeonTier.T2);
        if (tier3Button != null)
            tier3Button.interactable = edit && portal.IsTierUnlocked(previewIndex, DungeonTier.T3);
        if (normalModeButton != null)
            normalModeButton.interactable = edit;
        if (depthModeButton != null)
            depthModeButton.interactable = edit && previewTier == DungeonTier.T3 &&
                portal.IsDepthModeUnlocked(previewIndex);

        if (expeditionProgress == null) return;
        if (!show)
        {
            expeditionProgress.text = "";
            return;
        }

        string header = $"Selected options: {previewTier} / {previewMode}";
        if (!portal.TryGetDisplayedProgress(previewIndex, out MapCompletionCounts counts))
        {
            expeditionProgress.text = header + "\nChecking HUB map progression...";
            return;
        }

        int required1 = Mathf.Max(1, profile.tierProgression != null ?
            profile.tierProgression.tier2RequiredT1Completions : 5);
        int required2 = Mathf.Max(1, profile.tierProgression != null ?
            profile.tierProgression.tier3RequiredT2Completions : 10);

        expeditionProgress.text = header +
            $"\nT1 clears: {counts.Tier1}/{required1}" +
            $"\nT2 clears: {counts.Tier2}/{required2}" +
            $"\nT3 clears: {counts.Tier3}";
    }

    private string EntryLabel(int index, QuestDungeonProfile profile)
    {
        long balance = portal.GetMapEntryBalance(index);
        if (balance == -2) return unknownEntriesText;
        if (profile.RequiresStoryAccess) return storyEntriesText;
        if (balance == -1) return unlimitedEntriesText;
        return entryCountFormat.Replace("{count}", balance.ToString());
    }

    private void SelectPreview()
    {
        if (portal != null && portal.IsHost && !PauseMenu.IsPaused)
            portal.RequestMapSelection(previewIndex, previewTier, previewMode, previewTime);
    }

    private void Leave()
    {
        Close();
    }

    private void Close()
    {
        portal = null;
        station = null;
        previewIndex = -1;
        previewTier = DungeonTier.T1;
        previewMode = ExpeditionMode.Normal;
        observedRevision = 0;
        if (panel != null) panel.SetActive(false);
        ClearRows();
    }
}
