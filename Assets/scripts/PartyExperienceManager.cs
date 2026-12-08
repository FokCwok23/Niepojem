using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

public static class PartyExperienceManager
{
    public static void GrantExperience(int amount)
    {
        var manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsListening || !manager.IsServer || amount <= 0 ||
            SceneManager.GetActiveScene().name != "MapaTEST") return;
        foreach (var client in manager.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;
            var character = client.PlayerObject.GetComponent<PlayerCharacter>();
            if (character != null) character.AddExperience(amount);
        }
    }
}
