using UnityEngine;
using Unity.Netcode;

public class PartyExperienceManager : MonoBehaviour
{
    public static PartyExperienceManager Instance
    {
        get;
        private set;
    }

    [Header("References")]
    [SerializeField]
    private ExperienceOrbSpawner experienceOrbSpawner;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    public void GrantExperience(
        int amount,
        Vector3 position)
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null ||
            !manager.IsListening ||
            !manager.IsServer)
            return;

        if (amount <= 0)
            return;

        if (experienceOrbSpawner == null)
        {
            Debug.LogError(
                "[PartyEXP] Missing ExperienceOrbSpawner!"
            );

            return;
        }

        experienceOrbSpawner.SpawnForParty(
            ExpeditionGameplayCatalog.ScaleExperience(amount),
            position
        );
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}