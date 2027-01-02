using System;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using Unity.Collections;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(PlayerInventory))]
[RequireComponent(typeof(InventorySaveProtection))]
[RequireComponent(typeof(InventorySynchronization))]
[RequireComponent(typeof(InventoryTransitionLock))]
public partial class PlayerCharacter : NetworkBehaviour
{
    [Header("Database")]
    [SerializeField] private CharacterDatabase database;

    [Header("Autosave")]
    [SerializeField, Min(1f)]
    private float resourceAutosaveInterval = 30f;

    [Header("Transition Save")]
    [SerializeField, Min(5f)]
    private float transitionSaveTimeout = 30f;

    // CHARACTER IDENTITY

    public NetworkVariable<FixedString128Bytes> CharacterId = new();
    public NetworkVariable<FixedString128Bytes> CharacterName = new();

    // CHARACTER CUSTOMIZATION

    public NetworkVariable<FixedString64Bytes> RaceId = new();
    public NetworkVariable<FixedString64Bytes> OriginId = new();
    public NetworkVariable<FixedString64Bytes> DestinyId = new();
    public NetworkVariable<FixedString64Bytes> FirstRuneId = new();
    public NetworkVariable<FixedString64Bytes> SecondRuneId = new();
    public NetworkVariable<FixedString128Bytes> ClassName = new();

    // CHARACTER PROGRESSION

    public NetworkVariable<int> Level = new(1);
    public NetworkVariable<int> Experience = new(0);
    public NetworkVariable<int> Gold = new(0);

    public NetworkVariable<int> AvailableStatPoints = new(0);
    public NetworkVariable<int> RequiredExperience = new(500);

    public NetworkVariable<int> AllocatedStrength = new(0);
    public NetworkVariable<int> AllocatedDexterity = new(0);
    public NetworkVariable<int> AllocatedIntelligence = new(0);
    public NetworkVariable<int> AllocatedVitality = new(0);
    public NetworkVariable<int> AllocatedPrecision = new(0);
    public NetworkVariable<int> AllocatedFaith = new(0);

    public NetworkVariable<int> AllocationRevision = new(0);

    public event Action<bool> AllocationResult;

    // REFERENCES

    private PlayerStats playerStats;
    private PlayerInventory playerInventory;
    private InventorySaveProtection inventorySaveProtection;
    private InventorySynchronization inventorySynchronization;
    private InventoryTransitionLock transitionLock;

    private CharacterData serverCharacter;

    private bool deathSaveHandled;
    private string localCharacterId;
    private float nextDungeonSave;
    private bool returnPending;

    private float nextResourceSave;
    private float nextSaveAttempt;

    // CHARACTER TRANSFER

    private const int CharacterChunkSize = 768;
    private const int MaxCharacterTransferBytes = 524288;
    private const float CharacterTransferTimeout = 30f;

    private byte[] characterTransferBuffer;

    private int receivedCharacterBytes;
    private int expectedCharacterChunk;

    private float characterTransferDeadline;

    private bool characterTransferInProgress;
    private bool characterTransferCompleted;

    // TRANSITION SAVE STATE

    private bool serverReturnSavePending;
    private bool localReturnSavePending;

    private ulong serverReturnRevision;
    private int serverReturnCapacity;
    private FixedString128Bytes serverReturnHash;

    private ulong localReturnRevision;
    private int localReturnCapacity;
    private FixedString128Bytes localReturnHash;

    private float serverReturnDeadline;
    private float localReturnDeadline;
    private float nextReturnSaveAttempt;

    private int returnHealth;
    private int returnMana;
    private int returnLevel;
    private int returnExperience;
    private int returnGold;
    private int returnPoints;

    private int returnStrength;
    private int returnDexterity;
    private int returnIntelligence;
    private int returnVitality;
    private int returnPrecision;
    private int returnFaith;

    // ==============================
    // UNITY LIFECYCLE
    // ==============================

    private void Awake()
    {
        playerStats = GetComponent<PlayerStats>();
        playerInventory = GetComponent<PlayerInventory>();

        inventorySaveProtection =
            GetComponent<InventorySaveProtection>();

        inventorySynchronization =
            GetComponent<InventorySynchronization>();

        transitionLock =
            GetComponent<InventoryTransitionLock>();
    }

    public override void OnNetworkSpawn()
    {
        ResetQuestSync();
        if (IsServer)
        {
            QuestRewardRevision.Value = 0;
            SafeAreaLocation.Value = 0;
        }
        ResetCharacterTransfer();
        ResetTransitionSave();

        characterTransferCompleted = false;
        deathSaveHandled = false;
        localCharacterId = null;
        nextDungeonSave = 0f;

        nextResourceSave = 0f;
        nextSaveAttempt = 0f;

        if (IsServer && !IsOwner)
        {
            characterTransferDeadline =
                Time.realtimeSinceStartup +
                CharacterTransferTimeout;
        }

        RaceId.OnValueChanged += OnRaceIdChanged;
        OnRaceIdChanged(default, RaceId.Value);

        if (!IsOwner)
            return;

        playerStats.LifeState.OnValueChanged +=
            OnLocalLifeChanged;

        CharacterData character =
            GameSession.SelectedCharacter;

        if (character == null || database == null)
        {
            Debug.LogError(
                "[PlayerCharacter] Missing character or database!"
            );

            NetworkManager.Singleton.Shutdown();
            return;
        }

        if (character.isInDungeon ||
            character.isPermanentlyDead ||
            !Guid.TryParse(character.characterId, out _) ||
            CharacterSaveSystem.IsDungeonLocked(
                character.characterId) ||
            CharacterSaveSystem.IsDownedLocked(character.characterId) ||
            CharacterSaveSystem.IsDeathLocked(character.characterId) ||
            !database.ValidateCharacter(character))
        {
            Debug.LogError(
                "[PlayerCharacter] Invalid character!"
            );

            NetworkManager.Singleton.Shutdown();
            return;
        }

        localCharacterId = character.characterId;

        if (IsServer)
        {
            if (!InitializeCharacter(character))
            {
                Debug.LogError(
                    "[PlayerCharacter] Host initialization failed!"
                );

                NetworkManager.Singleton.Shutdown();
                return;
            }

            characterTransferCompleted = true;
            return;
        }

        SendCharacterData(character);
    }

    private void Update()
    {
        if (!IsSpawned)
            return;

        if (IsServer &&
            !characterTransferCompleted &&
            !playerStats.IsInitialized.Value &&
            characterTransferDeadline > 0f &&
            Time.realtimeSinceStartup >=
                characterTransferDeadline)
        {
            RejectCharacterTransfer(
                "Character transfer timed out."
            );

            return;
        }

        if (IsOwner &&
            playerStats.IsPermanentlyDead &&
            !deathSaveHandled)
        {
            OnLocalLifeChanged(
                PlayerLifeState.Dead,
                PlayerLifeState.Dead
            );
        }

        if (IsServer)
            UpdateServerReturnSave();

        if (IsOwner)
            UpdateLocalReturnSave();
    }

    private void LateUpdate()
    {
        if (IsOwner && playerStats.IsInitialized.Value && !string.IsNullOrEmpty(localCharacterId))
        {
            if (playerStats.IsDowned && !CharacterSaveSystem.IsDownedLocked(localCharacterId))
                CharacterSaveSystem.MarkDowned(localCharacterId);
            else if (playerStats.IsAlive && CharacterSaveSystem.IsDownedLocked(localCharacterId))
                CharacterSaveSystem.ClearDowned(localCharacterId);
        }
        if (ExpeditionScenes.IsDungeon())
        {
            if (Time.unscaledTime >= nextDungeonSave)
            {
                nextDungeonSave = Time.unscaledTime + resourceAutosaveInterval;
                SaveDungeonCheckpoint();
            }
            return;
        }
        CharacterData character =
            GetLocalLivingCharacter();

        if (character == null ||
            character.isInDungeon ||
            CharacterSaveSystem.IsDungeonLocked(
                character.characterId) ||
            !ExpeditionScenes.IsSafe())
            return;

        if (IsTransitionLocked())
            return;

        if (inventorySaveProtection == null ||
            inventorySynchronization == null)
            return;

        if (Time.unscaledTime < nextSaveAttempt)
            return;

        if (!inventorySaveProtection.CanSaveInventory() ||
            !inventorySynchronization.CanCaptureInventory())
            return;

PlayerEquipment equipment =
    GetComponent<PlayerEquipment>();

if (equipment == null ||
    !equipment.IsEquipmentInitialized.Value)
    return;

EquipmentSaveData currentEquipment =
    equipment.CaptureEquipment();

if (currentEquipment == null)
    return;

bool equipmentChanged =
    !EquipmentSerializer.AreEqual(
        character.equipmentSave,
        currentEquipment
    );

bool inventoryChanged =
    inventorySaveProtection.HasInventoryChanged(
        character.inventorySave
    ) || equipmentChanged;

        bool changed =
            questProgressDirty ||
            inventoryChanged ||
            !character.hasSavedResources ||

            character.savedHealth !=
                playerStats.CurrentHealth.Value ||

            character.savedMana !=
                playerStats.CurrentMana.Value ||

            character.level != Level.Value ||
            character.experience != Experience.Value ||
            character.gold != Gold.Value ||

            character.availableStatPoints !=
                AvailableStatPoints.Value ||

            character.allocatedStats.strength !=
                AllocatedStrength.Value ||

            character.allocatedStats.dexterity !=
                AllocatedDexterity.Value ||

            character.allocatedStats.intelligence !=
                AllocatedIntelligence.Value ||

            character.allocatedStats.vitality !=
                AllocatedVitality.Value ||

            character.allocatedStats.precision !=
                AllocatedPrecision.Value ||

            character.allocatedStats.faith !=
                AllocatedFaith.Value;

        if (!changed &&
            Time.unscaledTime < nextResourceSave)
            return;

        if (SaveHubResources())
        {
            nextResourceSave =
                Time.unscaledTime +
                resourceAutosaveInterval;

            nextSaveAttempt = 0f;
        }
        else
        {
            nextSaveAttempt =
                Time.unscaledTime + 1f;
        }
    }

    private void OnApplicationQuit()
    {
        if (HandleDownedExit()) return;
        if (!IsTransitionLocked())
        {
            SaveDungeonCheckpoint();
            SaveHubResources();
        }
    }

    public override void OnNetworkDespawn()
    {
        RaceId.OnValueChanged -= OnRaceIdChanged;
        if (IsServer && QuestManager.Instance != null)
            QuestManager.Instance.UnregisterPlayer(this);
        ResetQuestSync();
        HandleDownedExit();
        if (playerStats != null)
        {
            playerStats.LifeState.OnValueChanged -=
                OnLocalLifeChanged;
        }

        CancelHubReturn();

        ResetCharacterTransfer();
        ResetTransitionSave();

        characterTransferCompleted = false;

        nextResourceSave = 0f;
        nextSaveAttempt = 0f;

        serverCharacter = null;

        base.OnNetworkDespawn();
    }

    private void OnRaceIdChanged(FixedString64Bytes previous, FixedString64Bytes current)
    {
        string raceId = current.ToString();
        if (string.IsNullOrEmpty(raceId))
            return;

        if (TryGetComponent<PlayerRaceSprite>(out var raceSprite))
            raceSprite.ApplyCharacter(new CharacterData { raceId = raceId });
    }

    // ==============================
    // TRANSITION LOCK
    // ==============================

    private bool IsTransitionLocked()
    {
        return transitionLock == null ||
               transitionLock.IsLocked.Value ||
               returnPending ||
               serverReturnSavePending ||
               localReturnSavePending ||
               DungeonPortal.EntryInProgress ||
               HubReturnPortal.ReturnInProgress ||
               SafeLocationTravel.IsPlayerTraveling(OwnerClientId);
    }

    // ==============================
    // CHARACTER TRANSFER - CLIENT
    // ==============================

    private void SendCharacterData(
        CharacterData character)
    {
        if (!IsSpawned ||
            !IsOwner ||
            IsServer ||
            character == null)
            return;

        string json =
            JsonUtility.ToJson(character);

        byte[] data =
            Encoding.UTF8.GetBytes(json);

        if (data.Length <= 0 ||
            data.Length > MaxCharacterTransferBytes)
        {
            Debug.LogError(
                "[CharacterTransfer] Invalid data size!"
            );

            NetworkManager.Singleton.Shutdown();
            return;
        }

        int chunkCount =
            (data.Length + CharacterChunkSize - 1) /
            CharacterChunkSize;

        BeginCharacterTransferRpc(data.Length);

        for (int i = 0; i < chunkCount; i++)
        {
            int offset =
                i * CharacterChunkSize;

            int length = Mathf.Min(
                CharacterChunkSize,
                data.Length - offset
            );

            byte[] chunk = new byte[length];

            Buffer.BlockCopy(
                data,
                offset,
                chunk,
                0,
                length
            );

            SubmitCharacterChunkRpc(
                i,
                new FixedString4096Bytes(
                    Convert.ToBase64String(chunk)
                )
            );
        }

        Debug.Log(
            $"[CharacterTransfer] Sent {data.Length} bytes " +
            $"in {chunkCount} chunks."
        );
    }

    // ==============================
    // CHARACTER TRANSFER - BEGIN
    // ==============================

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Owner
    )]
    private void BeginCharacterTransferRpc(
        int totalBytes,
        RpcParams rpcParams = default)
    {
        if (!IsServer ||
            !IsSpawned ||
            rpcParams.Receive.SenderClientId !=
                OwnerClientId)
            return;

        if (characterTransferCompleted ||
            playerStats.IsInitialized.Value)
            return;

        if (characterTransferDeadline > 0f &&
            Time.realtimeSinceStartup >=
                characterTransferDeadline)
        {
            RejectCharacterTransfer(
                "Character transfer timed out."
            );

            return;
        }

        if (characterTransferInProgress)
        {
            RejectCharacterTransfer(
                "Transfer already in progress."
            );

            return;
        }

        if (totalBytes <= 0 ||
            totalBytes > MaxCharacterTransferBytes)
        {
            RejectCharacterTransfer(
                "Invalid transfer size."
            );

            return;
        }

        characterTransferBuffer =
            new byte[totalBytes];

        receivedCharacterBytes = 0;
        expectedCharacterChunk = 0;

        characterTransferDeadline =
            Time.realtimeSinceStartup +
            CharacterTransferTimeout;

        characterTransferInProgress = true;
    }

    // ==============================
    // CHARACTER TRANSFER - CHUNKS
    // ==============================

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Owner
    )]
    private void SubmitCharacterChunkRpc(
        int chunkIndex,
        FixedString4096Bytes encodedChunk,
        RpcParams rpcParams = default)
    {
        if (!IsServer ||
            !IsSpawned ||
            rpcParams.Receive.SenderClientId !=
                OwnerClientId)
            return;

        if (characterTransferCompleted ||
            playerStats.IsInitialized.Value)
            return;

        if (!characterTransferInProgress ||
            characterTransferBuffer == null)
        {
            RejectCharacterTransfer(
                "No active character transfer."
            );

            return;
        }

        if (Time.realtimeSinceStartup >=
            characterTransferDeadline)
        {
            RejectCharacterTransfer(
                "Character transfer timed out."
            );

            return;
        }

        if (chunkIndex != expectedCharacterChunk)
        {
            RejectCharacterTransfer(
                "Invalid chunk order."
            );

            return;
        }

        if (encodedChunk.Length <= 0 ||
            encodedChunk.Length > 1024)
        {
            RejectCharacterTransfer(
                "Invalid encoded chunk size."
            );

            return;
        }

        byte[] chunk;

        try
        {
            chunk = Convert.FromBase64String(
                encodedChunk.ToString()
            );
        }
        catch (Exception)
        {
            RejectCharacterTransfer(
                "Invalid chunk encoding."
            );

            return;
        }

        int remainingBytes =
            characterTransferBuffer.Length -
            receivedCharacterBytes;

        int expectedLength = Mathf.Min(
            CharacterChunkSize,
            remainingBytes
        );

        if (chunk.Length <= 0 ||
            chunk.Length != expectedLength)
        {
            RejectCharacterTransfer(
                "Invalid chunk length."
            );

            return;
        }

        Buffer.BlockCopy(
            chunk,
            0,
            characterTransferBuffer,
            receivedCharacterBytes,
            chunk.Length
        );

        receivedCharacterBytes += chunk.Length;
        expectedCharacterChunk++;

        if (receivedCharacterBytes ==
            characterTransferBuffer.Length)
        {
            CompleteCharacterTransfer();
        }
    }

    // ==============================
    // CHARACTER TRANSFER - COMPLETE
    // ==============================

    private void CompleteCharacterTransfer()
    {
        if (!IsServer ||
            !IsSpawned ||
            !characterTransferInProgress ||
            characterTransferCompleted ||
            characterTransferBuffer == null ||
            receivedCharacterBytes !=
                characterTransferBuffer.Length)
            return;

        CharacterData character;

        try
        {
            UTF8Encoding utf8 =
                new UTF8Encoding(false, true);

            character =
                JsonUtility.FromJson<CharacterData>(
                    utf8.GetString(
                        characterTransferBuffer
                    )
                );
        }
        catch (Exception exception)
        {
            RejectCharacterTransfer(
                "Invalid character JSON: " +
                exception.Message
            );

            return;
        }

        ResetCharacterTransfer();

        if (character == null)
        {
            RejectCharacterTransfer(
                "Character data is empty."
            );

            return;
        }

        try
        {
            if (!InitializeCharacter(character))
            {
                RejectCharacterTransfer(
                    "Character validation failed."
                );

                return;
            }
        }
        catch (Exception exception)
        {
            RejectCharacterTransfer(
                "Character initialization failed: " +
                exception.Message
            );

            return;
        }

        characterTransferCompleted = true;

        Debug.Log(
            $"[CharacterTransfer] Player {OwnerClientId} initialized."
        );
    }

    private void ResetCharacterTransfer()
    {
        characterTransferBuffer = null;

        receivedCharacterBytes = 0;
        expectedCharacterChunk = 0;

        characterTransferDeadline = 0f;
        characterTransferInProgress = false;
    }

    private void RejectCharacterTransfer(
        string reason)
    {
        if (!IsServer)
            return;

        ResetCharacterTransfer();

        characterTransferCompleted = true;

        Debug.LogWarning(
            $"[CharacterTransfer] Rejected player " +
            $"{OwnerClientId}: {reason}"
        );

        var manager = NetworkManager.Singleton;

        if (manager == null)
            return;

        if (OwnerClientId ==
            Unity.Netcode.NetworkManager.ServerClientId)
        {
            manager.Shutdown();
        }
        else
        {
            manager.DisconnectClient(
                OwnerClientId
            );
        }
    }

    // ==============================
    // CHARACTER INITIALIZATION
    // ==============================

    private bool InitializeCharacter(
        CharacterData character)
    {
        if (!IsServer ||
            !IsSpawned ||
            playerStats == null ||
            playerStats.IsInitialized.Value)
            return false;

        if (database == null ||
            character == null)
            return false;

        if (character.isInDungeon ||
            character.isPermanentlyDead ||
            DungeonPortal.EntryInProgress ||
            HubReturnPortal.ReturnInProgress ||
            SafeLocationTravel.IsLoading ||
            SceneManager.GetActiveScene().name == ExpeditionScenes.City ||
            ExpeditionScenes.IsDungeon())
            return false;

        if (!database.ValidateCharacter(character))
            return false;

        QuestManager questManager = QuestManager.Instance;
        if (questManager == null)
        {
            Debug.LogError("[PlayerCharacter] Missing QuestManager on NetworkManager!");
            return false;
        }
        if (!questManager.ValidateJoiningCharacter(character, out string questError))
        {
            Debug.LogError("[PlayerCharacter] Invalid quest progress: " + questError);
            return false;
        }

        if (!Guid.TryParse(
            character.characterId, out _))
            return false;

        if (string.IsNullOrWhiteSpace(
                character.characterName) ||
            character.characterName.Length < 3 ||
            character.characterName.Length > 20)
            return false;

        string className =
            database.GetClassName(character);

        if (!FitsFixedString(character.characterId, 125) ||
            !FitsFixedString(character.characterName, 125) ||
            !FitsFixedString(character.raceId, 61) ||
            !FitsFixedString(character.originId, 61) ||
            (!string.IsNullOrEmpty(character.destinyId) &&
                !FitsFixedString(character.destinyId, 61)) ||
            !FitsFixedString(character.firstRuneId, 61) ||
            !FitsFixedString(character.secondRuneId, 61) ||
            !FitsFixedString(className, 125))
        {
            Debug.LogError(
                "[PlayerCharacter] Invalid text length!"
            );

            return false;
        }

        CharacterStats stats =
            database.CalculateStats(character);

        if (stats == null)
            return false;

        if (playerInventory == null ||
            inventorySaveProtection == null ||
            inventorySynchronization == null ||
            transitionLock == null)
        {
            Debug.LogError(
                "[PlayerCharacter] Missing inventory components!"
            );

            return false;
        }

PlayerEquipment equipment =
    GetComponent<PlayerEquipment>();

if (equipment == null ||
    !equipment.IsSpawned ||
    !database.HasValidItemDatabase() ||
    equipment.Database != database.ItemDatabase)
{
    Debug.LogError(
        "[PlayerCharacter] Invalid equipment configuration!"
    );

    return false;
}

if (!EquipmentSerializer.ValidateCombinedSave(
    character.inventorySave,
    character.equipmentSave,
    database.ItemDatabase))
{
    Debug.LogError(
        "[PlayerCharacter] Invalid combined save!"
    );

    return false;
}

if (!InventoryLoader.TryLoad(
    character.inventorySave,
    database.ItemDatabase,
    out InventoryData loadedInventory))
{
    return false;
}

if (!EquipmentSerializer.TryLoad(
    character.equipmentSave,
    database.ItemDatabase,
    out ItemInstance[] loadedEquipment))
{
    return false;
}

if (!InventoryDuplicateGuard.ValidateCombinedLoad(
    loadedInventory,
    loadedEquipment,
    database.ItemDatabase))
{
    Debug.LogError(
        "[PlayerCharacter] Duplicate item detected!"
    );

    return false;
}

if (!playerInventory.LoadServerInventory(
    character.inventorySave))
{
    Debug.LogError(
        "[PlayerCharacter] Inventory loading failed!"
    );

    return false;
}

if (!equipment.LoadServerEquipment(
    character.equipmentSave))
{
    Debug.LogError(
        "[PlayerCharacter] Equipment loading failed!"
    );

    return false;
}

        serverCharacter =
            JsonUtility.FromJson<CharacterData>(
                JsonUtility.ToJson(character)
            );

        SyncAllocation();

        CharacterId.Value = character.characterId;
        CharacterName.Value = character.characterName;

        RaceId.Value = character.raceId;
        OriginId.Value = character.originId;
        DestinyId.Value = character.destinyId ?? string.Empty;

        FirstRuneId.Value = character.firstRuneId;
        SecondRuneId.Value = character.secondRuneId;

        ClassName.Value = className;

        Level.Value = character.level;
        Experience.Value = character.experience;
        Gold.Value = character.gold;

        RequiredExperience.Value =
            ExperienceSystem.Required(
                character.level,
                database.maxLevel
            );

        AvailableStatPoints.Value =
            character.availableStatPoints;

        playerStats.InitializeStats(
            stats,
            character
        );

        questManager.RegisterPlayer(this);

        Debug.Log(
            $"[PlayerCharacter] Loaded: {CharacterName.Value} " +
            $"| Owner: {OwnerClientId} " +
            $"| Level: {Level.Value} " +
            $"| Class: {ClassName.Value}"
        );

        return true;
    }

    // ==============================
    // STAT ALLOCATION
    // ==============================

    private void SyncAllocation()
    {
        AllocatedStrength.Value =
            serverCharacter.allocatedStats.strength;

        AllocatedDexterity.Value =
            serverCharacter.allocatedStats.dexterity;

        AllocatedIntelligence.Value =
            serverCharacter.allocatedStats.intelligence;

        AllocatedVitality.Value =
            serverCharacter.allocatedStats.vitality;

        AllocatedPrecision.Value =
            serverCharacter.allocatedStats.precision;

        AllocatedFaith.Value =
            serverCharacter.allocatedStats.faith;
    }

    [Rpc(SendTo.Server)]
    public void AllocateStatsRpc(
        int strength,
        int dexterity,
        int intelligence,
        int vitality,
        int precision,
        int faith,
        int revision,
        RpcParams rpcParams = default)
    {
        if (!IsServer ||
            rpcParams.Receive.SenderClientId !=
                OwnerClientId)
            return;

        long total =
            (long)strength +
            dexterity +
            intelligence +
            vitality +
            precision +
            faith;

        string scene =
            SceneManager.GetActiveScene().name;

        if (!IsSpawned ||
            !playerStats.IsInitialized.Value ||
            !playerStats.IsAlive ||
            serverCharacter == null ||
            database == null ||
            IsTransitionLocked() ||
            !ExpeditionScenes.IsGameplay(scene) ||
            revision != AllocationRevision.Value ||
            strength < 0 ||
            dexterity < 0 ||
            intelligence < 0 ||
            vitality < 0 ||
            precision < 0 ||
            faith < 0 ||
            total <= 0 ||
            total > serverCharacter.availableStatPoints)
        {
            AllocationResultRpc(false);
            return;
        }

        CharacterStats old =
            serverCharacter.allocatedStats;

        CharacterStats next =
            old + new CharacterStats(
                strength,
                dexterity,
                intelligence,
                vitality,
                precision,
                faith
            );

        serverCharacter.allocatedStats = next;

        serverCharacter.availableStatPoints -=
            (int)total;

        CharacterStats calculated =
            database.CalculateStats(serverCharacter);

        if (calculated == null)
        {
            serverCharacter.allocatedStats = old;

            serverCharacter.availableStatPoints +=
                (int)total;

            AllocationResultRpc(false);
            return;
        }

        playerStats.RefreshProgressionStats(
            calculated
        );

        SyncAllocation();

        AvailableStatPoints.Value =
            serverCharacter.availableStatPoints;

        AllocationRevision.Value++;

        AllocationResultRpc(true);
    }

    [Rpc(
        SendTo.Owner,
        InvokePermission = RpcInvokePermission.Server
    )]
    private void AllocationResultRpc(
        bool accepted)
    {
        AllocationResult?.Invoke(accepted);
    }

    // ==============================
    // EXPERIENCE & LEVELING
    // ==============================

    public bool AddExperience(int amount)
    {
        if (!IsServer ||
            !IsSpawned ||
            !playerStats.IsInitialized.Value ||
            playerStats.IsPermanentlyDead ||
            serverCharacter == null ||
            IsTransitionLocked() ||
            amount <= 0)
            return false;

        int oldLevel =
            serverCharacter.level;

        if (!ExperienceSystem.Add(
            serverCharacter,
            database,
            amount))
            return false;

        if (serverCharacter.level != oldLevel)
        {
            playerStats.RefreshProgressionStats(
                database.CalculateStats(
                    serverCharacter
                )
            );
        }

        Level.Value =
            serverCharacter.level;

        Experience.Value =
            serverCharacter.experience;

        AvailableStatPoints.Value =
            serverCharacter.availableStatPoints;

        RequiredExperience.Value =
            ExperienceSystem.Required(
                Level.Value,
                database.maxLevel
            );

        return true;
    }

    // ==============================
    // LOCAL CHARACTER ACCESS
    // ==============================

    private CharacterData GetLocalLivingCharacter()
    {
        if (!CanCaptureQuestRewards())
            return null;

        if (!IsSpawned ||
            !IsOwner ||
            !playerStats.IsInitialized.Value ||
            !playerStats.IsAlive ||
            playerStats.CurrentHealth.Value <= 0)
            return null;

        CharacterData character =
            GameSession.SelectedCharacter;

        if (character == null ||
            character.isPermanentlyDead ||
            character.characterId !=
                CharacterId.Value.ToString())
            return null;

        return character;
    }

    private CharacterData CloneCharacter(
        CharacterData character)
    {
        if (character == null)
            return null;

        return JsonUtility.FromJson<CharacterData>(
            JsonUtility.ToJson(character)
        );
    }

    // ==============================
    // PROGRESSION CAPTURE
    // ==============================

    private void CaptureProgression(
        CharacterData character,
        int level,
        int xp,
        int points,
        int strength,
        int dexterity,
        int intelligence,
        int vitality,
        int precision,
        int faith)
    {
        character.allocatedStats =
            new CharacterStats(
                strength,
                dexterity,
                intelligence,
                vitality,
                precision,
                faith
            );

        character.level = level;
        character.experience = xp;
        character.availableStatPoints = points;
    }

    private void CaptureResources(
        CharacterData character,
        int health,
        int mana)
    {
        character.hasSavedResources = true;

        character.savedHealth = Mathf.Clamp(
            health,
            1,
            playerStats.MaxHealth.Value
        );

        character.savedMana = Mathf.Clamp(
            mana,
            0,
            playerStats.MaxMana.Value
        );
    }

    private void CaptureCurrentProgression(
        CharacterData character)
    {
        CaptureProgression(
            character,
            Level.Value,
            Experience.Value,
            AvailableStatPoints.Value,
            AllocatedStrength.Value,
            AllocatedDexterity.Value,
            AllocatedIntelligence.Value,
            AllocatedVitality.Value,
            AllocatedPrecision.Value,
            AllocatedFaith.Value
        );

        CaptureResources(
            character,
            playerStats.CurrentHealth.Value,
            playerStats.CurrentMana.Value
        );

        character.gold = Gold.Value;
    }

    // ==============================
    // INVENTORY SAVE CAPTURE
    // ==============================

   private bool CaptureInventory(
    CharacterData character)
{
    if (!IsSpawned ||
        !IsOwner ||
        character == null ||
        character.isPermanentlyDead ||
        inventorySaveProtection == null ||
        inventorySynchronization == null ||
        database == null ||
        !database.HasValidItemDatabase())
        return false;

    if (character.characterId !=
        CharacterId.Value.ToString())
        return false;

    PlayerEquipment equipment =
        GetComponent<PlayerEquipment>();

    if (equipment == null ||
        !equipment.IsSpawned ||
        !equipment.IsEquipmentInitialized.Value)
        return false;

    if (!inventorySynchronization.CanCaptureInventory())
        return false;

    ulong revision =
        inventorySynchronization.InventoryRevision.Value;

    string hash =
        InventorySyncValidator.Calculate(playerInventory);

    if (!InventorySyncValidator.IsValidHash(hash))
        return false;

    if (!inventorySaveProtection.TryCaptureInventory(
        out InventorySaveData inventorySave))
        return false;

    EquipmentSaveData equipmentSave =
        equipment.CaptureEquipment();

    if (equipmentSave == null)
        return false;

    if (!EquipmentSerializer.ValidateCombinedSave(
        inventorySave,
        equipmentSave,
        database.ItemDatabase))
        return false;

    if (!inventorySynchronization.CanCaptureInventory() ||
        revision != inventorySynchronization.InventoryRevision.Value ||
        hash != InventorySyncValidator.Calculate(playerInventory))
        return false;

    character.inventorySave = inventorySave;
    character.equipmentSave = equipmentSave;

    return true;
}

   private bool CaptureTransitionInventory(
    CharacterData character,
    ulong revision,
    int capacity,
    FixedString128Bytes hash)
{
    if (!IsSpawned ||
        !IsOwner ||
        character == null ||
        character.isPermanentlyDead ||
        inventorySynchronization == null ||
        database == null ||
        !database.HasValidItemDatabase())
        return false;

    if (character.characterId !=
        CharacterId.Value.ToString())
        return false;

    PlayerEquipment equipment =
        GetComponent<PlayerEquipment>();

    if (equipment == null ||
        !equipment.IsSpawned ||
        !equipment.IsEquipmentInitialized.Value)
        return false;

    if (!inventorySynchronization
        .TryCaptureTransitionInventory(
            revision,
            capacity,
            hash,
            out InventorySaveData inventorySave))
        return false;

    EquipmentSaveData equipmentSave =
        equipment.CaptureEquipment();

    if (equipmentSave == null)
        return false;

    if (!EquipmentSerializer.ValidateCombinedSave(
        inventorySave,
        equipmentSave,
        database.ItemDatabase))
        return false;

    if (!inventorySynchronization.MatchesLocalSnapshot(
        revision,
        capacity,
        hash))
        return false;

    character.inventorySave = inventorySave;
    character.equipmentSave = equipmentSave;

    return true;
}

    // ==============================
    // NORMAL HUB SAVE
    // ==============================

    public bool SaveHubResources()
    {
        CharacterData character =
            GetLocalLivingCharacter();

        if (character == null ||
            character.isInDungeon ||
            IsTransitionLocked() ||
            !ExpeditionScenes.IsSafe() ||
            CharacterSaveSystem.IsDungeonLocked(
                character.characterId))
            return false;

        CharacterData pendingSave =
            CloneCharacter(character);

        if (pendingSave == null)
            return false;

        if (!CaptureInventory(pendingSave))
            return false;

        CaptureCurrentProgression(pendingSave);

        if (!CharacterSaveSystem.SaveCharacter(
            pendingSave,
            database))
        {
            Debug.LogWarning(
                "[PlayerCharacter] HUB save failed."
            );

            return false;
        }

        ApplySuccessfulSave(
            character,
            pendingSave
        );

        return true;
    }

    // ==============================
    // EXACT TRANSITION HUB SAVE
    // ==============================

    public bool SaveHubResources(
        ulong revision,
        int capacity,
        FixedString128Bytes hash)
    {
        CharacterData character =
            GetLocalLivingCharacter();

        if (character == null ||
            character.isInDungeon ||
            transitionLock == null ||
            !transitionLock.IsLocked.Value ||
            !ExpeditionScenes.IsSafe() ||
            CharacterSaveSystem.IsDungeonLocked(
                character.characterId))
            return false;

        CharacterData pendingSave =
            CloneCharacter(character);

        if (pendingSave == null)
            return false;

        if (!CaptureTransitionInventory(
            pendingSave,
            revision,
            capacity,
            hash))
            return false;

        CaptureCurrentProgression(pendingSave);

        if (!CharacterSaveSystem.SaveCharacter(
            pendingSave,
            database))
            return false;

        ApplySuccessfulSave(
            character,
            pendingSave
        );

        return true;
    }

    // ==============================
    // APPLY SUCCESSFUL SAVE
    // ==============================

    private void ApplySuccessfulSave(
        CharacterData character,
        CharacterData savedCharacter)
    {
        if (character == null ||
            savedCharacter == null)
            return;

character.inventorySave =
    savedCharacter.inventorySave;

character.equipmentSave =
    savedCharacter.equipmentSave;

        character.allocatedStats =
            savedCharacter.allocatedStats;

        character.level =
            savedCharacter.level;

        character.experience =
            savedCharacter.experience;

        character.availableStatPoints =
            savedCharacter.availableStatPoints;

        character.hasSavedResources =
            savedCharacter.hasSavedResources;

        character.savedHealth =
            savedCharacter.savedHealth;

        character.savedMana =
            savedCharacter.savedMana;

        character.gold =
            savedCharacter.gold;

        character.destinyId =
            savedCharacter.destinyId;

        character.questProgress =
            savedCharacter.questProgress;
        questProgressDirty = false;

        character.saveVersion =
            savedCharacter.saveVersion;

        character.lastPlayedDate =
            savedCharacter.lastPlayedDate;

        character.isInDungeon =
            savedCharacter.isInDungeon;
    }

    // ==============================
    // DUNGEON ENTRY
    // ==============================

    public bool LockLocalCharacterForDungeon()
    {
        if (!IsSpawned ||
            !IsOwner ||
            inventorySynchronization == null)
            return false;

        // Compatibility with the existing portal.
        // The next portal update must provide the
        // exact server revision explicitly.

        return LockLocalCharacterForDungeon(
            inventorySynchronization.InventoryRevision.Value,
            inventorySynchronization.ExpectedCapacity.Value,
            inventorySynchronization.ExpectedHash.Value
        );
    }

    public bool LockLocalCharacterForDungeon(
        ulong revision,
        int capacity,
        FixedString128Bytes hash)
    {
        CharacterData character =
            GetLocalLivingCharacter();

        if (character == null ||
            character.isInDungeon ||
            transitionLock == null ||
            !transitionLock.IsLocked.Value ||
            SceneManager.GetActiveScene().name !=
                "MapaHUB" ||
            CharacterSaveSystem.IsDungeonLocked(
                character.characterId))
            return false;

        CharacterData pendingSave =
            CloneCharacter(character);

        if (pendingSave == null)
            return false;

        if (!CaptureTransitionInventory(
            pendingSave,
            revision,
            capacity,
            hash))
            return false;

        CaptureCurrentProgression(pendingSave);

        if (!CharacterSaveSystem.MarkDungeonEntry(
            pendingSave,
            database))
        {
            // The marker may already exist even if
            // writing the character failed.

            if (CharacterSaveSystem.IsDungeonLocked(
                character.characterId))
            {
                character.isInDungeon = true;
            }

            Debug.LogError(
                "[Dungeon] Entry save failed."
            );

            return false;
        }

        ApplySuccessfulSave(
            character,
            pendingSave
        );

        Debug.Log(
            $"[Dungeon] Entry saved at revision {revision}."
        );

        return true;
    }

    // ==============================
    // PREPARE SAFE HUB RETURN
    // ==============================

    public void PrepareHubReturn()
    {
        if (inventorySynchronization != null &&
            inventorySynchronization.TryGetTransitionSnapshot(
                out ulong revision, out int capacity,
                out FixedString128Bytes hash))
            PrepareHubReturn(revision, capacity, hash);
    }

    public bool PrepareHubReturn(ulong revision, int capacity,
        FixedString128Bytes hash)
    {
        if (!IsServer || !IsSpawned || returnPending ||
            serverReturnSavePending || transitionLock == null ||
            !transitionLock.IsLocked.Value || !playerStats.IsAlive ||
            inventorySynchronization == null ||
            !inventorySynchronization.MatchesServerSnapshot(revision, capacity, hash))
            return false;

        var manager = NetworkManager.Singleton;
        if (manager == null || manager.SceneManager == null ||
            manager.ShutdownInProgress)
            return false;

        // Snapshot quest changes while still on the source floor and locked.
        StageExtractionQuestProgress();
        serverReturnRevision = revision;
        serverReturnCapacity = capacity;
        serverReturnHash = hash;
        returnPending = true;
        manager.SceneManager.OnLoadEventCompleted += OnHubLoadCompleted;
        return true;
    }

    public void CancelHubReturn()
    {
        ClearServerExtractionQuestProgress();
        DetachHubReturnCallback();
    }

    private void DetachHubReturnCallback()
    {
        if (!returnPending)
            return;

        returnPending = false;

        var manager = NetworkManager.Singleton;

        if (manager != null &&
            manager.SceneManager != null)
        {
            manager.SceneManager.OnLoadEventCompleted -=
                OnHubLoadCompleted;
        }
    }

    // ==============================
    // HUB SCENE LOADED
    // ==============================

    private void OnHubLoadCompleted(
        string sceneName,
        LoadSceneMode mode,
        List<ulong> completed,
        List<ulong> timedOut)
    {
        if (!returnPending ||
            sceneName != "MapaHUB" ||
            mode != LoadSceneMode.Single)
            return;

        // The successful scene callback must keep staged quest records.
        DetachHubReturnCallback();

        if (!IsServer || !IsSpawned)
            return;

        if (!playerStats.IsAlive ||
            !completed.Contains(OwnerClientId) ||
            timedOut.Contains(OwnerClientId) ||
            transitionLock == null || !transitionLock.IsLocked.Value ||
            inventorySynchronization == null ||
            !inventorySynchronization.MatchesServerSnapshot(
                serverReturnRevision, serverReturnCapacity, serverReturnHash))
        {
            FailServerReturnSave();
            return;
        }

        serverReturnSavePending = true;

        serverReturnDeadline =
            Time.realtimeSinceStartup +
            transitionSaveTimeout;

        SendExtractionQuestRecords(serverReturnRevision);

        CompleteHubReturnRpc(
            serverReturnRevision,
            serverReturnCapacity,
            serverReturnHash,
            playerStats.CurrentHealth.Value,
            playerStats.CurrentMana.Value,
            Level.Value,
            Experience.Value,
            Gold.Value,
            AvailableStatPoints.Value,
            AllocatedStrength.Value,
            AllocatedDexterity.Value,
            AllocatedIntelligence.Value,
            AllocatedVitality.Value,
            AllocatedPrecision.Value,
            AllocatedFaith.Value
        );
    }

    // ==============================
    // RECEIVE RETURN SAVE REQUEST
    // ==============================

    [Rpc(
        SendTo.Owner,
        InvokePermission = RpcInvokePermission.Server
    )]
    private void CompleteHubReturnRpc(
        ulong revision,
        int capacity,
        FixedString128Bytes hash,
        int health,
        int mana,
        int level,
        int xp,
        int gold,
        int points,
        int strength,
        int dexterity,
        int intelligence,
        int vitality,
        int precision,
        int faith)
    {
        if (!IsSpawned ||
            !IsOwner ||
            localReturnSavePending)
            return;

        if (revision == 0 ||
            health <= 0 ||
            !InventorySyncValidator.IsValidHash(
                hash.ToString()))
            return;

        localReturnRevision = revision;
        localReturnCapacity = capacity;
        localReturnHash = hash;

        returnHealth = health;
        returnMana = mana;

        returnLevel = level;
        returnExperience = xp;
        returnGold = gold;
        returnPoints = points;

        returnStrength = strength;
        returnDexterity = dexterity;
        returnIntelligence = intelligence;
        returnVitality = vitality;
        returnPrecision = precision;
        returnFaith = faith;

        localReturnSavePending = true;

        localReturnDeadline =
            Time.realtimeSinceStartup +
            transitionSaveTimeout;

        nextReturnSaveAttempt = 0f;

        Debug.Log(
            $"[TransitionSave] Received revision {revision}."
        );
    }

    // ==============================
    // LOCAL RETURN SAVE RETRY
    // ==============================

    private void UpdateLocalReturnSave()
    {
        if (!localReturnSavePending ||
            !IsOwner ||
            !IsSpawned)
            return;

        if (Time.realtimeSinceStartup >=
            localReturnDeadline)
        {
            FinishLocalReturnSave(false);
            return;
        }

        if (playerStats.IsPermanentlyDead)
        {
            FinishLocalReturnSave(false);
            return;
        }

        if (Time.realtimeSinceStartup <
            nextReturnSaveAttempt)
            return;

        nextReturnSaveAttempt =
            Time.realtimeSinceStartup + 1f;

        if (SceneManager.GetActiveScene().name != "MapaHUB")
            return;

        CharacterData character =
            GetLocalLivingCharacter();

        if (character == null)
            return;

        if (!character.isInDungeon ||
            !CharacterSaveSystem.IsDungeonLocked(
                character.characterId))
        {
            FinishLocalReturnSave(false);
            return;
        }

        if (!inventorySynchronization
            .MatchesLocalSnapshot(
                localReturnRevision,
                localReturnCapacity,
                localReturnHash))
            return;

        CharacterData pendingSave =
            CloneCharacter(character);

        if (pendingSave == null)
            return;

        if (!CaptureTransitionInventory(
            pendingSave,
            localReturnRevision,
            localReturnCapacity,
            localReturnHash))
            return;

        CaptureProgression(
            pendingSave,
            returnLevel,
            returnExperience,
            returnPoints,
            returnStrength,
            returnDexterity,
            returnIntelligence,
            returnVitality,
            returnPrecision,
            returnFaith
        );

        CaptureResources(
            pendingSave,
            returnHealth,
            returnMana
        );

        pendingSave.gold = returnGold;

        // Include extraction objective progress in the SAME safe-return save.
        // On failed/aborted travel, the live journal is never modified.
        if (!TryApplyExtractionRecordsToSave(pendingSave))
        {
            Debug.LogError("[QuestGameplay] Incomplete extraction quest batch.");
            FinishLocalReturnSave(false);
            return;
        }

        if (!CharacterSaveSystem.CompleteDungeon(
            pendingSave,
            database))
        {
            Debug.LogWarning(
                "[TransitionSave] Save failed. Retrying."
            );

            return;
        }

        ApplySuccessfulSave(
            character,
            pendingSave
        );

        Debug.Log(
            "[TransitionSave] Safe HUB return saved."
        );

        FinishLocalReturnSave(true);
    }

    // ==============================
    // LOCAL SAVE CONFIRMATION
    // ==============================

    private void FinishLocalReturnSave(
        bool success)
    {
        if (!localReturnSavePending)
            return;

        localReturnSavePending = false;

        ClearLocalExtractionQuestProgress();

        ConfirmHubReturnSaveRpc(
            success,
            localReturnRevision,
            localReturnCapacity,
            localReturnHash
        );
    }

    // ==============================
    // SERVER SAVE CONFIRMATION
    // ==============================

    [Rpc(
        SendTo.Server,
        InvokePermission = RpcInvokePermission.Owner
    )]
    private void ConfirmHubReturnSaveRpc(
        bool success,
        ulong revision,
        int capacity,
        FixedString128Bytes hash,
        RpcParams rpcParams = default)
    {
        if (!IsServer ||
            !IsSpawned ||
            !serverReturnSavePending ||
            rpcParams.Receive.SenderClientId !=
                OwnerClientId)
            return;

        if (Time.realtimeSinceStartup >=
            serverReturnDeadline)
        {
            FailServerReturnSave();
            return;
        }

        if (!success ||
            revision != serverReturnRevision ||
            capacity != serverReturnCapacity ||
            !hash.Equals(serverReturnHash))
        {
            FailServerReturnSave();
            return;
        }

        if (!inventorySynchronization
            .MatchesServerSnapshot(
                revision,
                capacity,
                hash))
        {
            FailServerReturnSave();
            return;
        }

if (serverCharacter != null)
{
    PlayerEquipment equipment =
        GetComponent<PlayerEquipment>();

    if (equipment == null)
    {
        FailServerReturnSave();
        return;
    }

    InventorySaveData inventorySave =
        playerInventory.CaptureServerInventory();

    EquipmentSaveData equipmentSave =
        equipment.CaptureEquipment();

    if (inventorySave == null ||
        equipmentSave == null ||
        database == null ||
        !EquipmentSerializer.ValidateCombinedSave(
            inventorySave,
            equipmentSave,
            database.ItemDatabase))
    {
        FailServerReturnSave();
        return;
    }

    if (!inventorySynchronization.MatchesServerSnapshot(
        revision,
        capacity,
        hash))
    {
        FailServerReturnSave();
        return;
    }

    serverCharacter.inventorySave = inventorySave;
    serverCharacter.equipmentSave = equipmentSave;

    CaptureCurrentProgression(
        serverCharacter
    );

    serverCharacter.isInDungeon = false;
    CommitConfirmedExtractionQuestProgress();
}

        if (!transitionLock.CompleteHubReturn())
        {
            FailServerReturnSave();
            return;
        }

        serverReturnSavePending = false;

        // The owner has saved and the host verified the return.
        // Shared HUB progress counts the expedition once, not once per player.
        ReportConfirmedSharedExtraction();

        Debug.Log(
            $"[TransitionSave] Player {OwnerClientId} " +
            "confirmed save. Inventory unlocked."
        );
    }

    // ==============================
    // SERVER SAVE TIMEOUT
    // ==============================

    private void UpdateServerReturnSave()
    {
        if (!serverReturnSavePending)
            return;

        if (!playerStats.IsAlive ||
            Time.realtimeSinceStartup >=
                serverReturnDeadline)
        {
            FailServerReturnSave();
        }
    }

    private void FailServerReturnSave()
    {
        if (!IsServer)
            return;

        serverReturnSavePending = false;
        ClearServerExtractionQuestProgress();

        Debug.LogError(
            $"[TransitionSave] Player {OwnerClientId} " +
            "failed to confirm safe return. " +
            "Inventory remains locked."
        );

        var manager = NetworkManager.Singleton;

        if (manager == null)
            return;

        if (OwnerClientId ==
            Unity.Netcode.NetworkManager.ServerClientId)
        {
            manager.Shutdown();
        }
        else
        {
            manager.DisconnectClient(
                OwnerClientId
            );
        }
    }

    private void ResetTransitionSave()
    {
        ResetSafeTravelSave();
        ClearServerExtractionQuestProgress();
        ClearLocalExtractionQuestProgress();
        serverReturnSavePending = false;
        localReturnSavePending = false;

        serverReturnRevision = 0;
        serverReturnCapacity = 0;
        serverReturnHash = default;

        localReturnRevision = 0;
        localReturnCapacity = 0;
        localReturnHash = default;

        serverReturnDeadline = 0f;
        localReturnDeadline = 0f;

        nextReturnSaveAttempt = 0f;
    }

    // ==============================
    // PERMANENT DEATH
    // ==============================

    public bool HandleDownedExit()
    {
        if (string.IsNullOrEmpty(localCharacterId) || playerStats == null) return false;
        if (!playerStats.IsDowned && !playerStats.IsPermanentlyDead &&
            !CharacterSaveSystem.IsDownedLocked(localCharacterId)) return false;
        var selected = GameSession.SelectedCharacter;
        if (selected != null && selected.characterId == localCharacterId)
            selected.isPermanentlyDead = true;
        deathSaveHandled = CharacterSaveSystem.DeleteCharacter(localCharacterId);
        return true;
    }

    public bool SaveDungeonCheckpoint()
    {
        var character = GetLocalLivingCharacter();
        if (character == null || !character.isInDungeon || IsTransitionLocked() ||
            !ExpeditionScenes.IsDungeon()) return false;
        var pending = CloneCharacter(character);
        if (!CaptureInventory(pending)) return false;
        CaptureCurrentProgression(pending);
        if (!CharacterSaveSystem.SaveDungeonProgress(pending, database)) return false;
        ApplySuccessfulSave(character, pending);
        return true;
    }

    public bool SaveDisconnectResources(ulong revision, int capacity, FixedString128Bytes hash)
    {
        if (ExpeditionScenes.IsSafe())
            return SaveHubResources(revision, capacity, hash);
        var character = GetLocalLivingCharacter();
        if (character == null || !character.isInDungeon || transitionLock == null ||
            !transitionLock.IsLocked.Value || !ExpeditionScenes.IsDungeon()) return false;
        var pending = CloneCharacter(character);
        if (!CaptureTransitionInventory(pending, revision, capacity, hash)) return false;
        CaptureCurrentProgression(pending);
        // Keep the expedition marker until offline recovery in Menu.
        if (!CharacterSaveSystem.SaveDungeonProgress(pending, database)) return false;
        ApplySuccessfulSave(character, pending);
        return true;
    }

    private void OnLocalLifeChanged(
        PlayerLifeState previous,
        PlayerLifeState current)
    {
        if (!IsOwner || string.IsNullOrEmpty(localCharacterId)) return;
        if (current == PlayerLifeState.Downed)
        {
            CharacterSaveSystem.MarkDowned(localCharacterId);
            return;
        }
        if (current == PlayerLifeState.Alive)
        {
            if (previous == PlayerLifeState.Downed) CharacterSaveSystem.ClearDowned(localCharacterId);
            return;
        }
        if (current != PlayerLifeState.Dead || deathSaveHandled) return;

        CharacterData character =
            GameSession.SelectedCharacter;

        if (character == null ||
            character.characterId !=
                CharacterId.Value.ToString())
            return;

        localReturnSavePending = false;

        character.isPermanentlyDead = true;

        deathSaveHandled =
            CharacterSaveSystem.DeleteCharacter(
                character.characterId
            );
    }

    // ==============================
    // VALIDATION
    // ==============================

    private bool FitsFixedString(
        string value,
        int maxBytes)
    {
        return
            !string.IsNullOrEmpty(value) &&
            Encoding.UTF8.GetByteCount(value) <=
                maxBytes;
    }

    // ==============================
    // SERVER CHARACTER ACCESS
    // ==============================

    public CharacterData GetServerCharacter()
    {
        if (!IsServer)
            return null;

        return serverCharacter;
    }
}
