using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Unity.Netcode;
using TMPro;

public class CharacterStatsPanel : MonoBehaviour
{
    [System.Serializable]
    public class StatRow
    {
        public TMP_Text statValue;
        public TMP_Text pendingValue;
        public Button minusButton;
        public Button plusButton;
    }

    [Header("Panel")]
    [SerializeField] private GameObject characterPanel;
    [SerializeField] private TMP_Text characterNameText, classText, levelText, availablePointsText;
    [Header("Stats")]
    [SerializeField] private StatRow strength, dexterity, intelligence, vitality;
    [FormerlySerializedAs("luck")]
    [SerializeField] private StatRow precision;
    [SerializeField] private StatRow faith;
    [Header("Buttons")]
    [SerializeField] private Button applyButton, cancelButton, closeButton;

    private PlayerCharacter character;
    private PlayerStats stats;
    private StatRow[] rows;
    private readonly int[] pending = new int[6];
    private bool waiting;
    private int submittedRevision;
    private bool accepted;
    private int Total => pending[0]+pending[1]+pending[2]+pending[3]+pending[4]+pending[5];
    public bool IsOpen => characterPanel != null && characterPanel.activeSelf;

    private void Start()
    {
        rows = new[] { strength, dexterity, intelligence, vitality, precision, faith };
        for (int i = 0; i < rows.Length; i++)
        {
            if (!HasRow(rows[i]))
            {
                Debug.LogWarning("[CharacterStatsPanel] Missing stat row at index " + i, this);
                continue;
            }

            int index = i;
            rows[i].plusButton.onClick.AddListener(() => Change(index, 1));
            rows[i].minusButton.onClick.AddListener(() => Change(index, -1));
        }
        applyButton.onClick.AddListener(Apply);
        cancelButton.onClick.AddListener(Cancel);
        closeButton.onClick.AddListener(Close);
        characterPanel.SetActive(false);
    }

    private static bool HasRow(StatRow row)
    {
        return row != null && row.statValue != null &&
            row.pendingValue != null && row.minusButton != null &&
            row.plusButton != null;
    }

    private void Update()
    {
        var manager = NetworkManager.Singleton;
        var obj = manager != null && manager.IsListening ? manager.LocalClient?.PlayerObject : null;
        var next = obj != null ? obj.GetComponent<PlayerCharacter>() : null;
        if (next != character)
        {
            if (character != null) character.AllocationResult -= OnResult;
            character = next;
            stats = obj != null ? obj.GetComponent<PlayerStats>() : null;
            if (character != null) character.AllocationResult += OnResult;
            waiting = false;
            accepted = false;
            Close();
        }
        bool ready = character != null && character.IsSpawned && character.IsOwner && stats != null && stats.IsInitialized.Value && stats.IsAlive;
        if (!ready) { Close(); return; }
        if (waiting && accepted && character.AllocationRevision.Value != submittedRevision)
        {
            waiting = false;
            accepted = false;
            System.Array.Clear(pending, 0, pending.Length);
        }
        if (Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame)
        {
            if (IsOpen) Close();
            else if (!PauseMenu.IsPaused && !(stats.GetComponent<PlayerSkillBook>()?.IsAnyPanelOpen??false)) characterPanel.SetActive(true);
        }
        if (IsOpen && PauseMenu.IsPaused) Close();
        if (IsOpen) Refresh();
    }

    private void Change(int index, int delta)
    {
        if (waiting || character == null || !IsOpen) return;
        if (delta > 0 && Total >= character.AvailableStatPoints.Value) return;
        if (delta < 0 && pending[index] == 0) return;
        pending[index] += delta;
        Refresh();
    }

    private void Refresh()
    {
        characterNameText.text = character.CharacterName.Value.ToString();
        classText.text = character.ClassName.Value.ToString();
        levelText.text = "Level " + character.Level.Value;
        int remaining = Mathf.Max(0, character.AvailableStatPoints.Value - Total);
        availablePointsText.text = "Available points: " + remaining;
        int[] values = { stats.Strength.Value, stats.Dexterity.Value, stats.Intelligence.Value, stats.Vitality.Value, stats.Precision.Value, stats.Faith.Value };
        for (int i = 0; i < rows.Length; i++)
        {
            if (!HasRow(rows[i])) continue;
            rows[i].statValue.text = values[i].ToString();
            rows[i].pendingValue.text = pending[i] > 0 ? "+" + pending[i] : "";
            rows[i].plusButton.interactable = !waiting && remaining > 0;
            rows[i].minusButton.interactable = !waiting && pending[i] > 0;
        }
        applyButton.interactable = !waiting && Total > 0 && Total <= character.AvailableStatPoints.Value;
        cancelButton.interactable = !waiting && Total > 0;
    }

    private void Apply()
    {
        if (waiting || character == null || !IsOpen || Total <= 0 || Total > character.AvailableStatPoints.Value) return;
        waiting = true;
        accepted = false;
        submittedRevision = character.AllocationRevision.Value;
        character.AllocateStatsRpc(pending[0], pending[1], pending[2], pending[3], pending[4], pending[5], submittedRevision);
        Refresh();
    }

    private void OnResult(bool success)
    {
        if (!waiting) return;
        if (success) accepted = true;
        else
        {
            waiting = false;
            System.Array.Clear(pending, 0, pending.Length);
            Debug.LogWarning("[CharacterStatsPanel] Allocation rejected by server.");
        }
    }

    private void Cancel()
    {
        if (waiting) return;
        System.Array.Clear(pending, 0, pending.Length);
        if (IsOpen && character != null) Refresh();
    }

    private void Close()
    {
        if (!waiting) System.Array.Clear(pending, 0, pending.Length);
        if (characterPanel != null) characterPanel.SetActive(false);
    }

    private void OnDestroy()
    {
        if (character != null) character.AllocationResult -= OnResult;
    }
}
