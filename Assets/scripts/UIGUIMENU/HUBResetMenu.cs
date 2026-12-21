using System;
using System.IO;
using UnityEngine;
using Unity.Netcode;
using TMPro;

public class HUBResetMenu : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private GameObject confirmationPanel;
    [SerializeField] private TMP_Text statusText;

    private bool confirmationPending;

    private void Awake()
    {
        if (confirmationPanel != null)
            confirmationPanel.SetActive(false);

        SetStatus("");
    }

    public void RequestReset()
    {
        if (IsSessionRunning())
        {
            SetStatus(
                "Close the current session first."
            );

            return;
        }

        if (confirmationPanel == null)
        {
            Debug.LogError(
                "[HUBReset] Confirmation panel not assigned."
            );

            return;
        }

        confirmationPending = true;

        confirmationPanel.SetActive(true);

        SetStatus("");
    }

    public void CancelReset()
    {
        confirmationPending = false;

        if (confirmationPanel != null)
            confirmationPanel.SetActive(false);
    }

    public void ConfirmReset()
    {
        if (!confirmationPending)
            return;

        if (IsSessionRunning())
        {
            CancelReset();

            SetStatus(
                "Cannot reset HUB during an active session."
            );

            return;
        }

        string savePath = HUBSaveSystem.SavePath;
        string backupPath = savePath + ".bak";
        string temporaryPath = savePath + ".tmp";

        try
        {
            bool saveExists =
                File.Exists(savePath) ||
                File.Exists(backupPath) ||
                File.Exists(temporaryPath);

            if (!saveExists)
            {
                CancelReset();

                SetStatus("No HUB save found.");

                return;
            }

            // Delete backup first so it cannot be restored.

            DeleteIfExists(backupPath);
            DeleteIfExists(temporaryPath);
            DeleteIfExists(savePath);

            CancelReset();

            SetStatus("HUB successfully reset.");

            Debug.Log(
                "[HUBReset] HUB save deleted successfully."
            );
        }
        catch (Exception exception)
        {
            CancelReset();

            SetStatus("Failed to reset HUB.");

            Debug.LogError(
                "[HUBReset] " + exception.Message
            );
        }
    }

    private void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private bool IsSessionRunning()
    {
        NetworkManager manager =
            NetworkManager.Singleton;

        return manager != null &&
               (manager.IsListening ||
                manager.ShutdownInProgress);
    }

    private void SetStatus(string message)
    {
        if (statusText != null)
            statusText.text = message;
    }
}