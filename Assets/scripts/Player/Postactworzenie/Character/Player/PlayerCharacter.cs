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

    private PlayerStats playerStats;
    private CharacterData serverCharacter;
    private bool deathSaveHandled;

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

        serverCharacter = character;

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
        Gold.Value = character.gold;

        AvailableStatPoints.Value =
            character.availableStatPoints;

        // Initialize statistics

        playerStats.InitializeStats(stats);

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
        CompleteHubReturnRpc();
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void CompleteHubReturnRpc()
    {
        if (!IsOwner || !playerStats.IsAlive ||
            !UnityEngine.SceneManagement.SceneManager.GetSceneByName("MapaHUB").isLoaded) return;
        var character = GameSession.SelectedCharacter;
        if (character == null || character.characterId != CharacterId.Value.ToString()) return;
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