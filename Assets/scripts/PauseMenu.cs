using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;

public class PauseMenu : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private GameObject settingsPanel;

    public static bool IsPaused { get; private set; }

    private void Start()
    {
        IsPaused = false;
        pausePanel.SetActive(false);

        if (settingsPanel != null)
            settingsPanel.SetActive(false);
    }

    private void Update()
{
    if (Input.GetKeyDown(KeyCode.Escape))
    {
        Debug.Log("ESC zostal nacisniety!");

        if (IsPaused)
        {
            ResumeGame();
        }
        else
        {
            PauseGame();
        }
    }
}

    public void PauseGame()
    {
        IsPaused = true;

        pausePanel.SetActive(true);

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    public void ResumeGame()
    {
        IsPaused = false;

        pausePanel.SetActive(false);

        if (settingsPanel != null)
            settingsPanel.SetActive(false);
    }

    public void OpenSettings()
    {
        if (settingsPanel == null)
            return;

        pausePanel.SetActive(false);
        settingsPanel.SetActive(true);
    }

    public void CloseSettings()
    {
        if (settingsPanel != null)
            settingsPanel.SetActive(false);

        pausePanel.SetActive(true);
    }

    public void LeaveGame()
    {
        IsPaused = false;

        if (SessionManager.Instance != null)
        {
            SessionManager.Instance.LeaveGame();
        }
    }

    private void OnDestroy()
    {
        IsPaused = false;
    }
}