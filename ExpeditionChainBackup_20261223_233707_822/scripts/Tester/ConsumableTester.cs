using UnityEngine;
using Unity.Netcode;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(PlayerStats))]
public class ConsumableTester : NetworkBehaviour
{
    [SerializeField] private ConsumableData healthPotion;
    [SerializeField] private ConsumableData manaPotion;

    private PlayerStats playerStats;

    private void Awake()
    {
        playerStats = GetComponent<PlayerStats>();
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner || !IsServer)
            return;

        if (Input.GetKeyDown(KeyCode.Keypad1))
            TestPotion(healthPotion);

        if (Input.GetKeyDown(KeyCode.Keypad2))
            TestPotion(manaPotion);
    }

    private void TestPotion(ConsumableData potion)
    {
        if (potion == null)
        {
            Debug.LogError("Potion is not assigned!");
            return;
        }

        bool isInDungeon =
            SceneManager.GetActiveScene().name == "DungeonMap";

        bool success = ConsumableEffectExecutor.TryApply(
            potion,
            playerStats,
            isInDungeon
        );

        if (success)
            Debug.Log($"[Consumable] Used: {potion.itemName}");
        else
            Debug.Log($"[Consumable] Cannot use: {potion.itemName}");
    }
}