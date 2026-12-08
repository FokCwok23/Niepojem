using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public class PlayerDeathUI : MonoBehaviour
{
    [Header("UI References")]

    [SerializeField]
    private GameObject deathPanel;

    [SerializeField]
    private Button returnButton;

    private PlayerStats playerStats;

    private bool deathScreenShown;
    private bool isReturning;

    private void Start()
    {
        deathPanel.SetActive(false);

        returnButton.onClick.AddListener(
            ReturnToMainMenu
        );
    }

    private void Update()
    {
        if (deathScreenShown || isReturning)
            return;

        if (playerStats == null ||
            !playerStats.IsSpawned)
        {
            FindLocalPlayer();
        }

        if (playerStats == null ||
            !playerStats.IsSpawned ||
            !playerStats.IsInitialized.Value)
            return;

        if (playerStats.IsPermanentlyDead)
        {
            ShowDeathScreen();
        }
    }

    private void FindLocalPlayer()
    {
        playerStats = null;

        if (NetworkManager.Singleton == null)
            return;

        if (!NetworkManager.Singleton.IsListening)
            return;

        NetworkObject localPlayer =
            NetworkManager.Singleton
                .LocalClient?.PlayerObject;

        if (localPlayer == null)
            return;

        playerStats =
            localPlayer.GetComponent<PlayerStats>();
    }

    private void ShowDeathScreen()
    {
        if (deathScreenShown)
            return;

        deathScreenShown = true;

        deathPanel.SetActive(true);

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        Debug.Log("[DeathUI] Death screen opened.");
    }

    public void ReturnToMainMenu()
{
    if (isReturning)
        return;

    if (SessionManager.Instance == null)
    {
        Debug.LogError("Missing SessionManager!");
        return;
    }

    isReturning = true;
    returnButton.interactable = false;

    SessionManager.Instance.LeaveGame();
}
    private IEnumerator ReturnToMenuRoutine()
    {
        NetworkManager manager =
            NetworkManager.Singleton;

        if (manager != null && manager.IsListening)
        {
            manager.Shutdown();

            while (manager != null &&
                   manager.ShutdownInProgress)
            {
                yield return null;
            }
        }

        Time.timeScale = 1f;

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;

        if (SceneManager.GetActiveScene().name != "Menu")
        {
            SceneManager.LoadScene("Menu");
        }
    }

    private void OnDestroy()
    {
        if (returnButton != null)
        {
            returnButton.onClick.RemoveListener(
                ReturnToMainMenu
            );
        }
    }
}