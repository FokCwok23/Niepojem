using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(PlayerInventory))]
[RequireComponent(typeof(PlayerCharacter))]
public class InventoryDeathHandler : NetworkBehaviour
{
    private PlayerStats playerStats;
    private PlayerInventory playerInventory;
    private PlayerCharacter playerCharacter;

    private bool serverDeathHandled;
    private bool localDeathHandled;

    private void Awake()
    {
        playerStats = GetComponent<PlayerStats>();
        playerInventory = GetComponent<PlayerInventory>();
        playerCharacter = GetComponent<PlayerCharacter>();
    }

    public override void OnNetworkSpawn()
    {
        serverDeathHandled = false;
        localDeathHandled = false;

        playerStats.LifeState.OnValueChanged +=
            OnLifeStateChanged;

        HandlePermanentDeath();
    }

    public override void OnNetworkDespawn()
    {
        if (playerStats != null)
        {
            playerStats.LifeState.OnValueChanged -=
                OnLifeStateChanged;
        }

        serverDeathHandled = false;
        localDeathHandled = false;

        base.OnNetworkDespawn();
    }

    private void Update()
    {
        if (!IsSpawned)
            return;

        if (!playerStats.IsPermanentlyDead)
            return;

        HandlePermanentDeath();
    }

    private void OnLifeStateChanged(
        PlayerLifeState previous,
        PlayerLifeState current)
    {
        if (current != PlayerLifeState.Dead)
            return;

        HandlePermanentDeath();
    }

    private void HandlePermanentDeath()
    {
        if (!IsSpawned ||
            playerStats == null ||
            !playerStats.IsInitialized.Value ||
            !playerStats.IsPermanentlyDead)
            return;

        if (IsServer && !serverDeathHandled)
        {
            serverDeathHandled =
                ClearServerInventory();
        }

        if (IsOwner && !localDeathHandled)
        {
            localDeathHandled =
                ClearLocalCharacterInventory();
        }
    }

    // ==============================
    // SERVER INVENTORY REMOVAL
    // ==============================

    private bool ClearServerInventory()
    {
        if (!IsServer ||
            !IsSpawned ||
            !playerStats.IsPermanentlyDead ||
            playerInventory == null)
            return false;

        if (!playerInventory.IsInventoryLoaded.Value)
            return false;

        int removedStacks = 0;
        long removedItems = 0;

        for (int i = 0; i < playerInventory.Capacity; i++)
        {
            InventorySlot slot =
                playerInventory.GetSlot(i);

            if (slot == null || slot.IsEmpty)
                continue;

            removedStacks++;
            removedItems += slot.stack.amount;

            slot.Clear();
        }

        // Synchronize empty slots with the owner.

        var networkSlots =
            playerInventory.NetworkSlots;

        for (int i = 0; i < networkSlots.Count; i++)
        {
            networkSlots[i] = default;
        }

        CharacterData serverCharacter =
            playerCharacter.GetServerCharacter();

        if (serverCharacter != null)
        {
            ClearCharacterData(serverCharacter);
        }

        Debug.LogWarning(
            $"[InventoryDeath] Player {OwnerClientId} " +
            $"permanently lost {removedItems} items " +
            $"from {removedStacks} stacks."
        );

        return true;
    }

    // ==============================
    // LOCAL CHARACTER CLEANUP
    // ==============================

    private bool ClearLocalCharacterInventory()
    {
        if (!IsOwner ||
            !playerStats.IsPermanentlyDead)
            return false;

        CharacterData character =
            GameSession.SelectedCharacter;

        if (character == null)
            return false;

        string characterId =
            playerCharacter.CharacterId.Value.ToString();

        if (string.IsNullOrEmpty(characterId) ||
            character.characterId != characterId)
            return false;

        ClearCharacterData(character);

        Debug.Log(
            "[InventoryDeath] Local character " +
            "inventory cleared."
        );

        return true;
    }

    // ==============================
    // CHARACTER DATA CLEANUP
    // ==============================

    private void ClearCharacterData(
        CharacterData character)
    {
        if (character == null)
            return;

        character.isPermanentlyDead = true;

        if (character.inventorySave != null)
        {
            character.inventorySave.slots?.Clear();
        }

        character.inventory?.Clear();
        character.equipment?.Clear();

        character.hasSavedResources = true;
        character.savedHealth = 0;
        character.savedMana = 0;
    }
}