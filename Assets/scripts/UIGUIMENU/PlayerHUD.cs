using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TMPro;

public class PlayerHUD : MonoBehaviour
{
    [Header("Character")]
    [SerializeField] private TMP_Text characterNameText;
    [SerializeField] private TMP_Text levelText;
    [SerializeField] private TMP_Text classText;

    [Header("Health")]
    [SerializeField] private Slider healthBar;
    [SerializeField] private TMP_Text healthText;

    [Header("Mana")]
    [SerializeField] private Slider manaBar;
    [SerializeField] private TMP_Text manaText;

    [Header("Stamina")]
[SerializeField] private Slider staminaBar;
[SerializeField] private TMP_Text staminaText;

    [Header("Experience")]
    [SerializeField] private Slider experienceBar;
    [SerializeField] private TMP_Text experienceText;

    private PlayerCharacter playerCharacter;
    private PlayerStats playerStats;

    private void Update()
    {
        if (playerCharacter == null || playerStats == null)
        {
            FindLocalPlayer();
            return;
        }

        if (!playerCharacter.IsSpawned ||
            !playerStats.IsInitialized.Value)
            return;

        UpdateHUD();
    }

    private void FindLocalPlayer()
    {
        if (NetworkManager.Singleton == null)
            return;

        if (!NetworkManager.Singleton.IsConnectedClient)
            return;

        NetworkObject player =
            NetworkManager.Singleton.LocalClient.PlayerObject;

        if (player == null)
            return;

        playerCharacter =
            player.GetComponent<PlayerCharacter>();

        playerStats =
            player.GetComponent<PlayerStats>();
    }

    private void UpdateHUD()
    {
        characterNameText.text =
            playerCharacter.CharacterName.Value.ToString();

        levelText.text =
            "Level " + playerCharacter.Level.Value;

        classText.text =
            playerCharacter.ClassName.Value.ToString();

        // Health

        healthBar.maxValue =
            playerStats.MaxHealth.Value;

        healthBar.value =
            playerStats.CurrentHealth.Value;

        healthText.text =
            playerStats.CurrentHealth.Value + " / " +
            playerStats.MaxHealth.Value;

        // Mana

        manaBar.maxValue = Mathf.Max(1,playerStats.UsableManaMax);

        manaBar.value =
            playerStats.CurrentMana.Value;

        manaText.text =
            playerStats.CurrentMana.Value + " / " + playerStats.UsableManaMax +
            (playerStats.UsableManaMax < playerStats.MaxMana.Value ? " ("+(playerStats.MaxMana.Value-playerStats.UsableManaMax)+" reserved)" : "");

            // Stamina

staminaBar.maxValue =
    playerStats.MaxStamina.Value;

staminaBar.value =
    playerStats.CurrentStamina.Value;

staminaText.text =
    playerStats.CurrentStamina.Value + " / " +
    playerStats.MaxStamina.Value;

        // Experience

        int requiredExperience = playerCharacter.RequiredExperience.Value;
        experienceBar.maxValue = Mathf.Max(1, requiredExperience);
        experienceBar.value = requiredExperience == 0 ? 1 : playerCharacter.Experience.Value;
        experienceText.text = requiredExperience == 0 ? "MAX LEVEL" :
            playerCharacter.Experience.Value + " / " + requiredExperience + " EXP";
    }
}
