using UnityEngine;

public class MainMenuController : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject gameModePanel;
    [SerializeField] private GameObject characterSelectionPanel;
    [SerializeField] private GameObject characterCreationPanel;
    [SerializeField] private GameObject multiplayerPanel;

    private void Start()
    {
        OpenMainMenu();
    }

    private void HideAllPanels()
    {
        mainMenuPanel.SetActive(false);
        gameModePanel.SetActive(false);
        characterSelectionPanel.SetActive(false);
        characterCreationPanel.SetActive(false);
        multiplayerPanel.SetActive(false);
    }

    public void OpenMainMenu()
    {
        GameSession.ResetSession();

        HideAllPanels();
        mainMenuPanel.SetActive(true);
    }

    public void OpenGameModeSelection()
    {
        GameSession.ResetSession();

        HideAllPanels();
        gameModePanel.SetActive(true);
    }

    public void SelectSingleplayer()
    {
        GameSession.SelectMode(GameMode.Singleplayer);

        OpenCharacterSelection();
    }

    public void SelectMultiplayer()
    {
        GameSession.SelectMode(GameMode.Multiplayer);

        OpenCharacterSelection();
    }

    public void OpenCharacterSelection()
    {
        HideAllPanels();
        characterSelectionPanel.SetActive(true);
    }

    public void OpenCharacterCreation()
    {
        HideAllPanels();
        characterCreationPanel.SetActive(true);
    }

    public void OpenMultiplayer()
    {
        if (GameSession.SelectedMode != GameMode.Multiplayer)
            return;

        if (GameSession.SelectedCharacter == null)
            return;

        HideAllPanels();
        multiplayerPanel.SetActive(true);
    }

    public void QuitGame()
    {
        Application.Quit();
    }
}