using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D))]
public class QuestWorldZone : MonoBehaviour
{
    [Header("Objective")]
    [Tooltip("Use EnterLocation or ExploreRoom.")]
    [SerializeField] private QuestObjectiveType objectiveType = QuestObjectiveType.EnterLocation;
    [Tooltip("Match the Target Id on the quest objective.")]
    [SerializeField] private string targetId;

    [Header("Area")]
    [Tooltip("Trigger volume defining the location or room entrance.")]
    [SerializeField] private BoxCollider2D area;

    [SerializeField, Min(0.05f)] private float checkInterval = 0.2f;
    private readonly HashSet<ulong> occupants = new HashSet<ulong>();
    private readonly HashSet<ulong> currentOccupants = new HashSet<ulong>();
    private float nextCheck;

    public QuestObjectiveType ObjectiveType => objectiveType;
    public string TargetId => targetId;

    public bool IsConfigured =>
        (objectiveType == QuestObjectiveType.EnterLocation || objectiveType == QuestObjectiveType.ExploreRoom) &&
        ItemDatabase.IsValidItemId(targetId) && area != null && area.enabled && area.isTrigger &&
        area.gameObject.activeInHierarchy && area.gameObject == gameObject;

    private void Reset()
    {
        area = GetComponent<BoxCollider2D>();
        if (area != null) area.isTrigger = true;
    }

    private void Awake()
    {
        if (area == null) area = GetComponent<BoxCollider2D>();
    }

    public bool Contains(Vector2 position)
    {
        return IsConfigured && area.OverlapPoint(position);
    }

    private void Update()
    {
        NetworkManager network = NetworkManager.Singleton;
        if (network == null || !network.IsHost || !network.IsListening || network.ShutdownInProgress)
        {
            occupants.Clear();
            return;
        }

        if (!IsConfigured || Time.unscaledTime < nextCheck || QuestManager.Instance == null)
            return;

        nextCheck = Time.unscaledTime + Mathf.Max(0.05f, checkInterval);
        QuestManager.Instance.PollWorldZone(this, occupants, currentOccupants);
    }

    private void OnDisable()
    {
        occupants.Clear();
        currentOccupants.Clear();
        nextCheck = 0f;
    }
}
