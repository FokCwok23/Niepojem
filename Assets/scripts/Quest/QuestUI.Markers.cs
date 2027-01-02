using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public partial class QuestUI
{
    // Hidden serialized settings are retained solely for the non-destructive
    // editor upgrade. The generated marker templates own the new visual settings.
    [SerializeField, HideInInspector] private Sprite availableQuestMarkerSprite;
    [SerializeField, HideInInspector] private Sprite turnInQuestMarkerSprite;
    [SerializeField, HideInInspector] private bool tintQuestMarkerSprites;
    [SerializeField, HideInInspector] private Vector2 questMarkerSpriteSize = new Vector2(32f, 32f);
    [SerializeField, HideInInspector] private Color availableQuestMarkerColor = new Color(1f, 0.79f, 0.18f);
    [SerializeField, HideInInspector] private Color turnInQuestMarkerColor = new Color(0.35f, 1f, 0.45f);
    [SerializeField, HideInInspector] private Vector2 questMarkerOffset = new Vector2(0f, 42f);
    [SerializeField, HideInInspector] private float questMarkerFontSize = 34f;

    private sealed class QuestMarkerVisual
    {
        public QuestMarkerView instance;
        public QuestMarkerView template;
    }

    private readonly Dictionary<QuestNpc, QuestMarkerVisual> questIndicators =
        new Dictionary<QuestNpc, QuestMarkerVisual>();

    private void PrepareQuestIndicatorTemplates()
    {
        if (canvasView == null || !canvasView.HasQuestMarkerTemplates)
        {
            Debug.LogWarning("[QuestUI] Run Tools > Quests > Upgrade Quest Canvas Layout to enable editable markers.", this);
            return;
        }

        canvasView.availableQuestMarkerTemplate.gameObject.SetActive(false);
        canvasView.turnInQuestMarkerTemplate.gameObject.SetActive(false);
    }

    private void RefreshQuestIndicators(QuestDatabase db, QuestViewer viewer)
    {
        if (db == null || db.quests == null || viewer == null ||
            canvasView == null || !canvasView.HasQuestMarkerTemplates)
        {
            ClearQuestIndicators();
            return;
        }

        HashSet<QuestNpc> wanted = new HashSet<QuestNpc>();
        foreach (QuestNpc npc in FindObjectsByType<QuestNpc>(FindObjectsSortMode.None))
        {
            if (npc.gameObject.scene != SafeLocationTravel.GetLocalGameplayScene() || !npc.CanSee(viewer))
                continue;

            bool available = false;
            bool turnIn = false;
            foreach (QuestData quest in db.quests)
            {
                if (quest == null) continue;
                if (npc.CanTurnIn(quest) &&
                    viewer.Status(quest) == QuestStatus.ReadyToTurnIn)
                {
                    turnIn = true;
                    break; // Turn-in ALWAYS wins over an available quest.
                }

                // A delivery NPC uses the existing turn-in marker once the
                // owner has all the remaining items for an unlocked objective.
                if (quest.objectives != null)
                {
                    for (int i = 0; i < quest.objectives.Length; i++)
                    {
                        if (CanWorldObjective(quest, viewer, i, npc))
                        {
                            turnIn = true;
                            break;
                        }
                        if (!CanDeliverObjective(quest, viewer, i, npc)) continue;
                        int remaining = GetRecord(viewer, quest).RemainingObjectiveAmount(quest, i);
                        if (remaining > 0 && OwnedDeliveryAmount(quest.objectives[i]) >= remaining)
                        {
                            turnIn = true;
                            break;
                        }
                    }
                    if (turnIn) break;
                }

                if (npc.CanOffer(quest) && viewer.CanAccept(quest))
                    available = true;
            }

            if (!available && !turnIn)
                continue;

            wanted.Add(npc);
            QuestMarkerView template = turnIn
                ? canvasView.turnInQuestMarkerTemplate : canvasView.availableQuestMarkerTemplate;

            if (!questIndicators.TryGetValue(npc, out QuestMarkerVisual marker) ||
                marker.instance == null || marker.template != template)
            {
                RemoveMarker(marker);
                QuestMarkerView instance = Instantiate(template, canvasView.questMarkerContainer, false);
                instance.name = "QuestMarker_" + npc.npcId;
                instance.gameObject.SetActive(false);
                instance.RefreshVisual();

                marker = new QuestMarkerVisual { instance = instance, template = template };
                questIndicators[npc] = marker;
            }
        }

        List<QuestNpc> remove = new List<QuestNpc>();
        foreach (KeyValuePair<QuestNpc, QuestMarkerVisual> pair in questIndicators)
            if (pair.Key == null || !wanted.Contains(pair.Key))
            {
                RemoveMarker(pair.Value);
                remove.Add(pair.Key);
            }

        foreach (QuestNpc npc in remove)
            questIndicators.Remove(npc);
    }

    private void PositionQuestIndicators()
    {
        if (canvasView == null || canvasView.questMarkerContainer == null)
            return;

        Camera camera = promptCamera != null && promptCamera.isActiveAndEnabled
            ? promptCamera : Camera.main;

        bool show = window == Window.None && player != null && camera != null;
        Canvas canvas = canvasView.questMarkerContainer.GetComponentInParent<Canvas>();
        Camera uiCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera : null;

        foreach (KeyValuePair<QuestNpc, QuestMarkerVisual> pair in questIndicators)
        {
            QuestNpc npc = pair.Key;
            QuestMarkerView marker = pair.Value.instance;
            if (marker == null) continue;

            bool visible = false;
            if (show && npc != null && npc.gameObject.scene == SafeLocationTravel.GetLocalGameplayScene())
            {
                Vector3 screenPoint = camera.WorldToScreenPoint(npc.GetPromptWorldPosition());
                RectTransform parent = marker.Rect.parent as RectTransform;
                if (parent != null && screenPoint.z > 0f &&
                    camera.pixelRect.Contains(new Vector2(screenPoint.x, screenPoint.y)) &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        parent, new Vector2(screenPoint.x, screenPoint.y), uiCamera, out Vector2 position))
                {
                    position += marker.screenOffset;
                    marker.Rect.localPosition = new Vector3(position.x, position.y, 0f);
                    visible = true;
                }
            }

            if (marker.gameObject.activeSelf != visible)
                marker.gameObject.SetActive(visible);
        }
    }

    private static void RemoveMarker(QuestMarkerVisual visual)
    {
        if (visual == null || visual.instance == null) return;
        visual.instance.gameObject.SetActive(false);
        Destroy(visual.instance.gameObject);
    }

    private void ClearQuestIndicators()
    {
        foreach (QuestMarkerVisual visual in questIndicators.Values)
            RemoveMarker(visual);
        questIndicators.Clear();
    }
}
