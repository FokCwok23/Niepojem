using UnityEngine;
using Unity.Netcode;

public class DamageTester : NetworkBehaviour
{
    private DamageReceiver receiver;
    private PlayerStats stats;

    private void Awake()
    {
        receiver = GetComponent<DamageReceiver>();
        stats = GetComponent<PlayerStats>();
    }
private void DamageAllPlayers()
{
    if (!IsServer)
        return;

    foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
    {
        if (client.PlayerObject == null)
            continue;

        DamageReceiver damageReceiver =
            client.PlayerObject.GetComponent<DamageReceiver>();

        if (damageReceiver == null)
            continue;

        damageReceiver.TakeDamage(
            new DamageInfo(
                100,
                DamageType.True
            )
        );
    }
}
    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.F5))
{
    stats.UseMana(20);
}

if (Input.GetKeyDown(KeyCode.F6))
{
    stats.UseStamina(30);
}

if (Input.GetKeyDown(KeyCode.F7))
{
    stats.RestoreMana(20);
}

if (Input.GetKeyDown(KeyCode.F8))
{
    stats.RestoreStamina(30);
}
if (Input.GetKeyDown(KeyCode.F9))
{
    stats.Revive(0.25f);
}

if (Input.GetKeyDown(KeyCode.F10))
{
    stats.PermanentDeath();
}
        if (!IsSpawned || !IsServer || !IsOwner)
            return;

        if (Input.GetKeyDown(KeyCode.F12))
            PartyExperienceManager.Instance.GrantExperience(
    500,
    transform.position
);

        if (Input.GetKeyDown(KeyCode.F1))
        {
            receiver.TakeDamage(
                new DamageInfo(
                    25,
                    DamageType.Physical
                )
            );
        }

        if (Input.GetKeyDown(KeyCode.F2))
        {
            receiver.TakeDamage(
                new DamageInfo(
                    50,
                    DamageType.Magic
                )
            );
        }

        if (Input.GetKeyDown(KeyCode.F3))
        {
            receiver.TakeDamage(
                new DamageInfo(
                    100,
                    DamageType.True
                )
            );
        }

        if (Input.GetKeyDown(KeyCode.F4))
        {
            stats.Heal(50);
        }
        if (Input.GetKeyDown(KeyCode.F11))
{
    DamageAllPlayers();
}
    }
}