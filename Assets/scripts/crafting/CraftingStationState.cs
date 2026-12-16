using System;
using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(NetworkObject))]
public class CraftingStationState : NetworkBehaviour
{
    [Header("Identification")]
    [SerializeField] private string stationId;
    [SerializeField] private CraftingStationType stationType;

    [Header("NPC")]
    [SerializeField] private bool requiresNPC = true;
    [SerializeField] private GameObject npcVisual;

    [Header("Station Visual")]
    [SerializeField] private GameObject stationVisual;

    [Header("Testing")]
    [SerializeField] private bool startWithBlueprint;
    [SerializeField] private bool startBuilt;
    [SerializeField] private bool startWithNPC;

    private readonly NetworkVariable<int> level = new(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private readonly NetworkVariable<bool> blueprint = new(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private readonly NetworkVariable<bool> built = new(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private readonly NetworkVariable<bool> npc = new(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    public string StationId => stationId;

    public CraftingStationType StationType =>
        stationType;

    public CraftingStationLevel Level =>
        (CraftingStationLevel)level.Value;

    public bool BlueprintUnlocked =>
        blueprint.Value;

    public bool IsBuilt => built.Value;

    public bool NPCUnlocked => npc.Value;

    public bool RequiresNPC => requiresNPC;

    public bool CanUse =>
        GetAccessResult() ==
        CraftingStationAccessResult.Available;

    public event Action OnStateChanged;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (IsServer)
        {
            level.Value = 0;

            blueprint.Value =
                startWithBlueprint || startBuilt;

            built.Value = startBuilt;

            npc.Value = startWithNPC;
        }

        level.OnValueChanged += HandleLevelChanged;

        blueprint.OnValueChanged += HandleBoolChanged;
        built.OnValueChanged += HandleBoolChanged;
        npc.OnValueChanged += HandleBoolChanged;

        RefreshVisuals();
    }

    public override void OnNetworkDespawn()
    {
        level.OnValueChanged -= HandleLevelChanged;

        blueprint.OnValueChanged -= HandleBoolChanged;
        built.OnValueChanged -= HandleBoolChanged;
        npc.OnValueChanged -= HandleBoolChanged;

        base.OnNetworkDespawn();
    }

    public CraftingStationAccessResult GetAccessResult()
    {
        if (!IsSpawned ||
            string.IsNullOrWhiteSpace(stationId) ||
            !Enum.IsDefined(
                typeof(CraftingStationType),
                stationType) ||
            !Enum.IsDefined(
                typeof(CraftingStationLevel),
                Level))
        {
            return CraftingStationAccessResult.InvalidStation;
        }

        if (!BlueprintUnlocked)
            return CraftingStationAccessResult.BlueprintLocked;

        if (!IsBuilt)
            return CraftingStationAccessResult.NotBuilt;

        if (requiresNPC && !NPCUnlocked)
            return CraftingStationAccessResult.MissingNPC;

        return CraftingStationAccessResult.Available;
    }

    public bool UnlockBlueprint()
    {
        if (!IsServer || !IsSpawned)
            return false;

        blueprint.Value = true;

        return true;
    }

    public bool UnlockNPC()
    {
        if (!IsServer || !IsSpawned)
            return false;

        npc.Value = true;

        return true;
    }

    public bool BuildStation()
    {
        if (!IsServer ||
            !IsSpawned ||
            !BlueprintUnlocked ||
            IsBuilt)
            return false;

        level.Value = 0;
        built.Value = true;

        return true;
    }

    public bool UpgradeStationLevel()
    {
        if (!IsServer ||
            !IsSpawned ||
            !CanUse ||
            level.Value >= 3)
            return false;

        level.Value++;

        return true;
    }

    public bool DemolishStation()
    {
        if (!IsServer ||
            !IsSpawned ||
            !IsBuilt)
            return false;

        built.Value = false;
        level.Value = 0;

        return true;
    }

    public CraftingStationProgressData CaptureState()
    {
        if (!IsServer || !IsSpawned)
            return null;

        return new CraftingStationProgressData
        {
            stationId = stationId,
            stationType = stationType,
            level = Level,
            blueprintUnlocked = BlueprintUnlocked,
            isBuilt = IsBuilt,
            npcUnlocked = NPCUnlocked
        };
    }

    public bool RestoreState(
        CraftingStationProgressData data)
    {
        if (!IsServer ||
            !IsSpawned ||
            data == null ||
            !data.IsValid())
            return false;

        if (data.stationId != stationId ||
            data.stationType != stationType)
            return false;

        built.Value = false;

        blueprint.Value =
            data.blueprintUnlocked;

        npc.Value =
            data.npcUnlocked;

        level.Value =
            (int)data.level;

        built.Value =
            data.isBuilt;

        RefreshVisuals();

        return true;
    }

    private void HandleLevelChanged(
        int previous,
        int current)
    {
        RefreshVisuals();
    }

    private void HandleBoolChanged(
        bool previous,
        bool current)
    {
        RefreshVisuals();
    }

    private void RefreshVisuals()
    {
        if (stationVisual != null &&
            stationVisual != gameObject)
        {
            stationVisual.SetActive(IsBuilt);
        }

        if (npcVisual != null &&
            npcVisual != gameObject)
        {
            npcVisual.SetActive(
                IsBuilt && NPCUnlocked
            );
        }

        OnStateChanged?.Invoke();
    }

    [ContextMenu("TEST/Unlock Blueprint")]
    private void TestUnlockBlueprint()
    {
        UnlockBlueprint();
    }

    [ContextMenu("TEST/Unlock NPC")]
    private void TestUnlockNPC()
    {
        UnlockNPC();
    }

    [ContextMenu("TEST/Build Station")]
    private void TestBuildStation()
    {
        BuildStation();
    }

[ContextMenu("TEST/Upgrade Station")]
private void TestUpgradeStation()
{
    if (UpgradeStationLevel())
    {
        Debug.Log(
            $"[Station] {stationId} upgraded to Level {(int)Level}"
        );
    }
    else
    {
        Debug.LogWarning(
            $"[Station] Upgrade failed! " +
            $"Server: {IsServer}, " +
            $"Spawned: {IsSpawned}, " +
            $"Level: {(int)Level}, " +
            $"Access: {GetAccessResult()}"
        );
    }
}

    [ContextMenu("TEST/Demolish Station")]
    private void TestDemolishStation()
    {
        DemolishStation();
    }
}