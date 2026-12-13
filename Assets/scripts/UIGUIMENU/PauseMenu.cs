using UnityEngine;
using UnityEngine.InputSystem;

public class PauseMenu : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private GameObject settingsPanel;

    public static bool IsPaused { get; private set; }

    private void Start()
    {
        IsPaused = false;

        if (pausePanel == null)
        {
            Debug.LogError("[PauseMenu] PausePanel not assigned!", this);
            return;
        }

        pausePanel.SetActive(false);

        if (settingsPanel != null)
            settingsPanel.SetActive(false);

        Debug.Log("[PauseMenu] Initialized: " +
            gameObject.scene.name);
    }

    private void Update()
    {
        if (Keyboard.current == null)
            return;

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            Debug.Log("[PauseMenu] ESC pressed");

            if (IsPaused)
                ResumeGame();
            else
                PauseGame();
        }
    }

    public void PauseGame()
    {
        if (pausePanel == null)
        {
            Debug.LogError("[PauseMenu] Missing PausePanel!");
            return;
        }

        IsPaused = true;

        pausePanel.SetActive(true);

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    public void ResumeGame()
    {
        IsPaused = false;

        if (pausePanel != null)
            pausePanel.SetActive(false);

        if (settingsPanel != null)
            settingsPanel.SetActive(false);
    }

    public void OpenSettings()
    {
        if (settingsPanel == null || pausePanel == null)
            return;

        pausePanel.SetActive(false);
        settingsPanel.SetActive(true);
    }

    public void CloseSettings()
    {
        if (settingsPanel != null)
            settingsPanel.SetActive(false);

        if (pausePanel != null)
            pausePanel.SetActive(true);
    }

    public void LeaveGame()
    {
        IsPaused = false;

        if (SessionManager.Instance != null)
            SessionManager.Instance.LeaveGame();
    }

    private void OnDestroy()
    {
        IsPaused = false;
    }
}