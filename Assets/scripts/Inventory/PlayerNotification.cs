using UnityEngine;
using Unity.Netcode;
using TMPro;

public class PlayerNotification : NetworkBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject notificationCanvas;
    [SerializeField] private TMP_Text notificationText;

    [Header("Settings")]
    [SerializeField, Min(0.1f)]
    private float displayDuration = 2f;
[SerializeField]
private string inventoryFullMessage = "pelne eq jest";
    [SerializeField, Min(0.1f)]
    private float notificationCooldown = 3f;

    private float hideTime;
    private float nextNotificationTime;

    private bool isVisible;

    // ==============================
    // INITIALIZATION
    // ==============================

    private void Awake()
    {
        HideNotification();
    }

    public override void OnNetworkSpawn()
    {
        HideNotification();

        nextNotificationTime = 0f;
    }

    // ==============================
    // UPDATE
    // ==============================

    private void Update()
    {
        if (!IsSpawned || !IsOwner)
            return;

        if (!isVisible)
            return;

        if (Time.unscaledTime >= hideTime)
        {
            HideNotification();
        }
    }

    // ==============================
    // SERVER NOTIFICATION
    // ==============================

    public void NotifyInventoryFull()
{
    Debug.Log("[Notification] NotifyInventoryFull called.");

    if (!IsServer || !IsSpawned)
        return;

    if (Time.unscaledTime < nextNotificationTime)
        return;

    nextNotificationTime =
        Time.unscaledTime +
        Mathf.Max(notificationCooldown, displayDuration);

    Debug.Log("[Notification] Sending RPC.");

    ShowInventoryFullRpc();
}

    // ==============================
    // OWNER RPC
    // ==============================

   [Rpc(SendTo.Owner)]
private void ShowInventoryFullRpc(
    RpcParams rpcParams = default)
{
    Debug.Log(
        $"[Notification] RPC received. " +
        $"IsOwner: {IsOwner}, " +
        $"Sender: {rpcParams.Receive.SenderClientId}"
    );

    if (!IsOwner || !IsSpawned)
        return;

    if (rpcParams.Receive.SenderClientId !=
        Unity.Netcode.NetworkManager.ServerClientId)
        return;

    Debug.Log("[Notification] Showing text.");

ShowNotification(
    inventoryFullMessage,
    new Color32(255, 85, 85, 255)
);
}

    // ==============================
    // SHOW NOTIFICATION
    // ==============================

    private void ShowNotification(string message, Color color)
{
    if (!IsOwner || !IsSpawned)
        return;

    if (notificationCanvas == null)
    {
        Debug.LogError("Missing NotificationCanvas!");
        return;
    }

    if (notificationText == null)
    {
        Debug.LogError("Missing NotificationText!");
        return;
    }

    notificationCanvas.SetActive(true);
    notificationText.gameObject.SetActive(true);
    notificationText.enabled = true;

    notificationText.text = message;
    notificationText.color = color;

    notificationText.ForceMeshUpdate();

    hideTime = Time.unscaledTime + displayDuration;
    isVisible = true;

    Debug.Log("[Notification] Canvas active: " +
        notificationCanvas.activeInHierarchy);
}
    // ==============================
    // HIDE NOTIFICATION
    // ==============================

    private void HideNotification()
    {
        if (notificationCanvas != null)
        {
            notificationCanvas.SetActive(false);
        }

        isVisible = false;
        hideTime = 0f;
    }

    // ==============================
    // NETWORK DESPAWN
    // ==============================

    public override void OnNetworkDespawn()
    {
        HideNotification();

        nextNotificationTime = 0f;

        base.OnNetworkDespawn();
    }
}