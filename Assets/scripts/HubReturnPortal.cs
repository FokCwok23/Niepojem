using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public class HubReturnPortal : MonoBehaviour
{
    private bool returning;

    private void OnTriggerEnter2D(Collider2D collision)
    {
        var manager = NetworkManager.Singleton;
        if (returning || manager == null || !manager.IsServer || !manager.IsListening ||
            SceneManager.GetActiveScene().name != "MapaTEST") return;
        var player = collision.GetComponentInParent<NetworkObject>();
        if (player == null || !player.IsSpawned || !player.IsPlayerObject) return;
        var party = new List<PlayerCharacter>();
        foreach (var client in manager.ConnectedClientsList)
        {
            if (client.PlayerObject == null) return;
            var stats = client.PlayerObject.GetComponent<PlayerStats>();
            var character = client.PlayerObject.GetComponent<PlayerCharacter>();
            if (stats == null || character == null || !stats.IsInitialized.Value || !stats.IsAlive)
            {
                Debug.Log("[HubReturnPortal] All players must be alive.");
                return;
            }
            party.Add(character);
        }
        if (party.Count == 0) return;
        returning = true;
        foreach (var character in party) character.PrepareHubReturn();
        var status = manager.SceneManager.LoadScene("MapaHUB", LoadSceneMode.Single);
        if (status != SceneEventProgressStatus.Started)
        {
            foreach (var character in party) character.CancelHubReturn();
            returning = false;
            Debug.LogError("[HubReturnPortal] Load failed: " + status);
        }
    }
}
