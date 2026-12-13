using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;

public class ExperienceOrbTester : MonoBehaviour
{
    [SerializeField] private ExperienceOrbSpawner spawner;
    [SerializeField] private int testExperience = 500;
    [SerializeField] private float spawnDistance = 6f;

    private void Update()
    {
        if (Keyboard.current == null)
            return;

        if (Keyboard.current.numpad4Key.wasPressedThisFrame)
            SpawnTestExperience(false);

        if (Keyboard.current.numpad5Key.wasPressedThisFrame)
            SpawnTestExperience(true);
    }

    private void SpawnTestExperience(bool forParty)
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            !manager.IsServer ||
            spawner == null)
            return;

        NetworkObject player =
            manager.LocalClient?.PlayerObject;

        if (player == null)
            return;

        Vector3 position = player.transform.position
            + Vector3.right * spawnDistance;

      if (forParty)
{
    if (PartyExperienceManager.Instance == null)
    {
        Debug.LogError("Missing PartyExperienceManager!");
        return;
    }

    PartyExperienceManager.Instance.GrantExperience(
        testExperience,
        position
    );

    Debug.Log("[TEST] Party Experience Integration");
}
        else
        {
            spawner.SpawnForPlayer(
                testExperience,
                manager.LocalClientId,
                position
            );
        }
    }
}