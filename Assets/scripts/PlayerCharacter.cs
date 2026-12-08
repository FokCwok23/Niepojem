using UnityEngine;
using Unity.Netcode;
using Unity.Collections;

[RequireComponent(typeof(PlayerStats))]
public class PlayerCharacter : NetworkBehaviour
{
    [Header("Database")]
    [SerializeField] private CharacterDatabase database;

    // Character identity

    public NetworkVariable<FixedString128Bytes> CharacterId =
        new();

    public NetworkVariable<FixedString128Bytes> CharacterName =
        new();

    // Character customization

    public NetworkVariable<FixedString64Bytes> RaceId =
        new();

    public NetworkVariable<FixedString64Bytes> OriginId =
        new();

    public NetworkVariable<FixedString64Bytes> FirstRuneId =
        new();

    public NetworkVariable<FixedString64Bytes> SecondRuneId =
        new();

    public NetworkVariable<FixedString128Bytes> ClassName =
        new();

    // Character progression

    public NetworkVariable<int> Level = new(1);
    public NetworkVariable<int> Experience = new(0);
    public NetworkVariable<int> Gold = new(0);
    public NetworkVariable<int> AvailableStatPoints = new(0);

    public NetworkVariable<int> RequiredExperience = new(500);

    public NetworkVariable<int> AllocatedStrength = new(0);
    public NetworkVariable<int> AllocatedDexterity = new(0);
    public NetworkVariable<int> AllocatedIntelligence = new(0);
    public NetworkVariable<int> AllocatedVitality = new(0);
    public NetworkVariable<int> AllocatedLuck = new(0);
    public NetworkVariable<int> AllocationRevision = new(0);
    public event System.Action<bool> AllocationResult;

    private void SyncAllocation()
    {
        AllocatedStrength.Value = serverCharacter.allocatedStats.strength;
        AllocatedDexterity.Value = serverCharacter.allocatedStats.dexterity;
        AllocatedIntelligence.Value = serverCharacter.allocatedStats.intelligence;
        AllocatedVitality.Value = serverCharacter.allocatedStats.vitality;
        AllocatedLuck.Value = serverCharacter.allocatedStats.luck;
    }

    [Rpc(SendTo.Server)]
    public void AllocateStatsRpc(int strength, int dexterity, int intelligence, int vitality, int luck, int revision, RpcParams rpcParams = default)
    {
        if (!IsServer || rpcParams.Receive.SenderClientId != OwnerClientId) return;
        long total = (long)strength + dexterity + intelligence + vitality + luck;
        string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (!IsSpawned || !playerStats.IsInitialized.Value || !playerStats.IsAlive ||
            serverCharacter == null || database == null || returnPending || DungeonPortal.EntryInProgress ||
            (scene != "MapaHUB" && scene != "MapaTEST") || revision != AllocationRevision.Value ||
            strength < 0 || dexterity < 0 || intelligence < 0 || vitality < 0 || luck < 0 ||
            total <= 0 || total > serverCharacter.availableStatPoints)
        {
            AllocationResultRpc(false); return;
        }
        var old = serverCharacter.allocatedStats;
        var next = old + new CharacterStats(strength, dexterity, intelligence, vitality, luck);
        serverCharacter.allocatedStats = next;
        serverCharacter.availableStatPoints -= (int)total;
        var calculated = database.CalculateStats(serverCharacter);
        if (calculated == null)
        {
            serverCharacter.allocatedStats = old;
            serverCharacter.availableStatPoints += (int)total;
            AllocationResultRpc(false); return;
        }
        playerStats.RefreshProgressionStats(calculated);
        SyncAllocation();
        AvailableStatPoints.Value = serverCharacter.availableStatPoints;
        AllocationRevision.Value++;
        AllocationResultRpc(true);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void AllocationResultRpc(bool accepted)
    {
        AllocationResult?.Invoke(accepted);
    }

    public bool AddExperience(int amount)
    {
        if (!IsServer || !IsSpawned || !playerStats.IsInitialized.Value ||
            playerStats.IsPermanentlyDead || serverCharacter == null || amount <= 0)
            return false;
        int oldLevel = serverCharacter.level;
        if (!ExperienceSystem.Add(serverCharacter, database, amount)) return false;
        if (serverCharacter.level != oldLevel)
            playerStats.RefreshProgressionStats(database.CalculateStats(serverCharacter));
        Level.Value = serverCharacter.level;
        Experience.Value = serverCharacter.experience;
        AvailableStatPoints.Value = serverCharacter.availableStatPoints;
        RequiredExperience.Value = ExperienceSystem.Required(Level.Value, database.maxLevel);
        return true;
    }

    private void CaptureProgression(CharacterData character, int level, int xp, int points, int strength, int dexterity, int intelligence, int vitality, int luck)
    {
        character.allocatedStats = new CharacterStats(strength, dexterity, intelligence, vitality, luck);
        character.level = level;
        character.experience = xp;
        character.availableStatPoints = points;
    }

    private PlayerStats playerStats;
    private CharacterData serverCharacter;
    private bool deathSaveHandled;
    [SerializeField, Min(1f)] private float resourceAutosaveInterval = 30f;
    private float nextResourceSave;

    private CharacterData GetLocalLivingCharacter()
    {
        if (!IsSpawned || !IsOwner || !playerStats.IsInitialized.Value ||
            !playerStats.IsAlive || playerStats.CurrentHealth.Value <= 0) return null;
        var character = GameSession.SelectedCharacter;
        if (character == null || character.isPermanentlyDead ||
            character.characterId != CharacterId.Value.ToString()) return null;
        return character;
    }

    private void CaptureResources(CharacterData character, int health, int mana)
    {
        character.hasSavedResources = true;
        character.savedHealth = Mathf.Clamp(health, 1, playerStats.MaxHealth.Value);
        character.savedMana = Mathf.Clamp(mana, 0, playerStats.MaxMana.Value);
    }

    public bool SaveHubResources()
    {
        var character = GetLocalLivingCharacter();
        if (character == null || character.isInDungeon ||
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "MapaHUB" ||
            CharacterSaveSystem.IsDungeonLocked(character.characterId)) return false;
        CaptureProgression(character, Level.Value, Experience.Value, AvailableStatPoints.Value, AllocatedStrength.Value, AllocatedDexterity.Value, AllocatedIntelligence.Value, AllocatedVitality.Value, AllocatedLuck.Value);
        CaptureResources(character, playerStats.CurrentHealth.Value, playerStats.CurrentMana.Value);
        return CharacterSaveSystem.SaveCharacter(character, database);
    }

    private void LateUpdate()
    {
        var character = GetLocalLivingCharacter();
        if (character == null || character.isInDungeon ||
            CharacterSaveSystem.IsDungeonLocked(character.characterId) ||
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "MapaHUB") return;
        bool changed = !character.hasSavedResources ||
            character.savedHealth != playerStats.CurrentHealth.Value ||
            character.savedMana != playerStats.CurrentMana.Value ||
            character.level != Level.Value || character.experience != Experience.Value ||
            character.availableStatPoints != AvailableStatPoints.Value ||
            character.allocatedStats.strength != AllocatedStrength.Value ||
            character.allocatedStats.dexterity != AllocatedDexterity.Value ||
            character.allocatedStats.intelligence != AllocatedIntelligence.Value ||
            character.allocatedStats.vitality != AllocatedVitality.Value ||
            character.allocatedStats.luck != AllocatedLuck.Value;
        if (changed || Time.unscaledTime >= nextResourceSave)
        {
            // Retry failed writes at the periodic interval; do not write every frame.
            SaveHubResources();
            nextResourceSave = Time.unscaledTime + resourceAutosaveInterval;
        }
    }

    private void OnApplicationQuit()
    {
        SaveHubResources();
    }


    private void OnLocalLifeChanged(PlayerLifeState previous, PlayerLifeState current)
    {
        if (!IsOwner || current != PlayerLifeState.Dead || deathSaveHandled) return;
        var character = GameSession.SelectedCharacter;
        if (character == null || character.characterId != CharacterId.Value.ToString()) return;
        character.isPermanentlyDead = true;
        deathSaveHandled = CharacterSaveSystem.DeleteCharacter(character.characterId);
    }

    private void Update()
    {
        if (IsSpawned && IsOwner && playerStats.IsPermanentlyDead && !deathSaveHandled)
            OnLocalLifeChanged(PlayerLifeState.Dead, PlayerLifeState.Dead);
    }

    private void Awake()
    {
        playerStats = GetComponent<PlayerStats>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsOwner)
            return;

        playerStats.LifeState.OnValueChanged += OnLocalLifeChanged;

        CharacterData character =
            GameSession.SelectedCharacter;

        if (character == null)
        {
            Debug.LogError(
                "[PlayerCharacter] No character selected!"
            );

            return;
        }

        if (database == null)
        {
            Debug.LogError(
                "[PlayerCharacter] Missing database!"
            );

            return;
        }

        if (character.isInDungeon || character.isPermanentlyDead ||
            !System.Guid.TryParse(character.characterId, out _) ||
            CharacterSaveSystem.IsDungeonLocked(character.characterId) ||
            !database.ValidateCharacter(character))
        {
            Debug.LogError(
                "[PlayerCharacter] Invalid character!"
            );

            return;
        }

        // Singleplayer and multiplayer host

        if (IsServer)
        {
            InitializeCharacter(character);
            return;
        }

        // Multiplayer client

        string json = JsonUtility.ToJson(character);

        if (System.Text.Encoding.UTF8.GetByteCount(json) > 3500)
        {
            Debug.LogError(
                "[PlayerCharacter] Character data too large!"
            );

            return;
        }

        SubmitCharacterRpc(
            new FixedString4096Bytes(json)
        );
    }

    [Rpc(SendTo.Server)]
    private void SubmitCharacterRpc(
        FixedString4096Bytes characterJson,
        RpcParams rpcParams = default)
    {
        if (!IsServer)
            return;

        ulong senderId =
            rpcParams.Receive.SenderClientId;

        if (senderId != OwnerClientId)
            return;

        if (playerStats.IsInitialized.Value)
            return;

        CharacterData character;

        try
        {
            character = JsonUtility.FromJson<CharacterData>(
                characterJson.ToString()
            );
        }
        catch (System.Exception exception)
        {
            Debug.LogError(
                "[PlayerCharacter] Invalid JSON: " +
                exception.Message
            );

            NetworkManager.Singleton.DisconnectClient(senderId);
            return;
        }

        if (!InitializeCharacter(character))
        {
            Debug.LogWarning(
                "[PlayerCharacter] Rejected client: " +
                senderId
            );

            NetworkManager.Singleton.DisconnectClient(senderId);
        }
    }

    private bool InitializeCharacter(CharacterData character)
    {
        if (!IsServer)
            return false;

        if (playerStats.IsInitialized.Value)
            return false;

        if (database == null || character == null)
            return false;

        if (character.isInDungeon || character.isPermanentlyDead ||
            DungeonPortal.EntryInProgress ||
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "MapaTEST")
            return false;

        if (!database.ValidateCharacter(character))
        {
            Debug.LogError(
                "[PlayerCharacter] Character validation failed!"
            );

            return false;
        }

        if (!System.Guid.TryParse(character.characterId, out _))
            return false;

        if (character.characterName.Length < 3 ||
            character.characterName.Length > 20)
        {
            return false;
        }

        string className = database.GetClassName(character);

        if (!FitsFixedString(character.characterId, 125) ||
            !FitsFixedString(character.characterName, 125) ||
            !FitsFixedString(character.raceId, 61) ||
            !FitsFixedString(character.originId, 61) ||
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

        // Store character data on server

        serverCharacter = JsonUtility.FromJson<CharacterData>(JsonUtility.ToJson(character));
        SyncAllocation();

        // Synchronize identity

        CharacterId.Value = character.characterId;
        CharacterName.Value = character.characterName;

        RaceId.Value = character.raceId;
        OriginId.Value = character.originId;

        FirstRuneId.Value = character.firstRuneId;
        SecondRuneId.Value = character.secondRuneId;

        ClassName.Value = className;

        // Synchronize progression

        Level.Value = character.level;
        Experience.Value = character.experience;
        RequiredExperience.Value = ExperienceSystem.Required(character.level, database.maxLevel);
        Gold.Value = character.gold;

        AvailableStatPoints.Value =
            character.availableStatPoints;

        // Initialize statistics

        playerStats.InitializeStats(stats, character);

        Debug.Log(
            "[PlayerCharacter] Loaded: " +
            CharacterName.Value +
            " | Owner: " + OwnerClientId +
            " | Level: " + Level.Value +
            " | Class: " + ClassName.Value
        );

        return true;
    }

    public bool LockLocalCharacterForDungeon()
    {
        if (!IsSpawned || !IsOwner || !playerStats.IsInitialized.Value ||
            !playerStats.IsAlive)
            return false;

        CharacterData character = GameSession.SelectedCharacter;
        if (character == null || character.characterId != CharacterId.Value.ToString())
            return false;

        CaptureProgression(character, Level.Value, Experience.Value, AvailableStatPoints.Value, AllocatedStrength.Value, AllocatedDexterity.Value, AllocatedIntelligence.Value, AllocatedVitality.Value, AllocatedLuck.Value);
        CaptureResources(character, playerStats.CurrentHealth.Value, playerStats.CurrentMana.Value);
        return CharacterSaveSystem.MarkDungeonEntry(character, database);
    }

    private bool returnPending;

    public void PrepareHubReturn()
    {
        if (!IsServer || !IsSpawned || returnPending) return;
        returnPending = true;
        NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += OnHubLoadCompleted;
    }

    public void CancelHubReturn()
    {
        if (!returnPending) return;
        returnPending = false;
        var manager = NetworkManager.Singleton;
        if (manager != null && manager.SceneManager != null)
            manager.SceneManager.OnLoadEventCompleted -= OnHubLoadCompleted;
    }

    public override void OnNetworkDespawn()
    {
        playerStats.LifeState.OnValueChanged -= OnLocalLifeChanged;
        CancelHubReturn();
        base.OnNetworkDespawn();
    }

    private void OnHubLoadCompleted(string sceneName,
        UnityEngine.SceneManagement.LoadSceneMode mode,
        System.Collections.Generic.List<ulong> completed,
        System.Collections.Generic.List<ulong> timedOut)
    {
        if (!returnPending || sceneName != "MapaHUB") return;
        CancelHubReturn();
        if (!IsServer || !IsSpawned || !playerStats.IsAlive ||
            !completed.Contains(OwnerClientId) || timedOut.Contains(OwnerClientId)) return;
        CompleteHubReturnRpc(playerStats.CurrentHealth.Value, playerStats.CurrentMana.Value, Level.Value, Experience.Value, AvailableStatPoints.Value, AllocatedStrength.Value, AllocatedDexterity.Value, AllocatedIntelligence.Value, AllocatedVitality.Value, AllocatedLuck.Value);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void CompleteHubReturnRpc(int health, int mana, int level, int xp, int points, int strength, int dexterity, int intelligence, int vitality, int luck)
    {
        if (!IsOwner || !playerStats.IsAlive ||
            !UnityEngine.SceneManagement.SceneManager.GetSceneByName("MapaHUB").isLoaded) return;
        var character = GameSession.SelectedCharacter;
        if (character == null || character.characterId != CharacterId.Value.ToString()) return;
        if (health <= 0) return;
        CaptureProgression(character, level, xp, points, strength, dexterity, intelligence, vitality, luck);
        CaptureResources(character, health, mana);
        if (CharacterSaveSystem.CompleteDungeon(character, database))
            Debug.Log("[Dungeon] Safe return saved.");
        else
            Debug.LogError("[Dungeon] Safe return save failed; lock retained.");
    }

    private bool FitsFixedString(string value, int maxBytes)
    {
        return !string.IsNullOrEmpty(value) &&
            System.Text.Encoding.UTF8.GetByteCount(value)
            <= maxBytes;
    }

    public CharacterData GetServerCharacter()
    {
        if (!IsServer)
            return null;

        return serverCharacter;
    }
}