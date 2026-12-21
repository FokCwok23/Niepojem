using System;
using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(NetworkObject))]
public class CraftingStationState : NetworkBehaviour
{
    [Header("Identity")]
    [SerializeField]
    private string stationId;

    [SerializeField]
    private CraftingStationType stationType;

    [Header("Requirements")]
    [SerializeField]
    private bool requiresNPC = true;

    [Header("Legacy Visuals")]
    [SerializeField]
    private GameObject npcVisual;

    [SerializeField]
    private GameObject stationVisual;

    [Header("Testing")]
    [SerializeField]
    private bool startWithBlueprint;

    [SerializeField]
    private bool startBuilt;

    [SerializeField]
    private bool startWithNPC;

    private readonly NetworkVariable<int> level =
        new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    private readonly NetworkVariable<bool> blueprint =
        new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    private readonly NetworkVariable<bool> built =
        new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    private readonly NetworkVariable<bool> npc =
        new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    public string StationId => stationId;

    public CraftingStationType StationType => stationType;

    public CraftingStationLevel Level =>
        (CraftingStationLevel)level.Value;

    public bool BlueprintUnlocked => blueprint.Value;

    public bool IsBuilt => built.Value;

    public bool NPCUnlocked => npc.Value;

    public bool RequiresNPC => requiresNPC;

    public bool CanUse =>
        GetAccessResult() ==
        CraftingStationAccessResult.Available;

    public bool CanRestore =>
        IsSpawned &&
        IsConfigurationValid() &&
        BlueprintUnlocked &&
        !IsBuilt;

    public bool CanUpgrade =>
        IsSpawned &&
        IsConfigurationValid() &&
        BlueprintUnlocked &&
        IsBuilt &&
        level.Value >= 0 &&
        level.Value < 3;

    public HUBStructureLevel VisualLevel =>
        HUBStructureConstants.GetVisualLevel(
            IsBuilt,
            Level
        );

    public event Action OnStateChanged;

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            level.Value = 0;

            blueprint.Value =
                startWithBlueprint || startBuilt;

            built.Value = startBuilt;

            npc.Value = startWithNPC;
        }

        level.OnValueChanged += OnLevelChanged;
        blueprint.OnValueChanged += OnFlagChanged;
        built.OnValueChanged += OnFlagChanged;
        npc.OnValueChanged += OnFlagChanged;

        if (!IsConfigurationValid())
        {
            Debug.LogError(
                $"[CraftingStationState] Invalid " +
                $"configuration: {stationId}",
                this
            );
        }

        RefreshState();
    }

    public override void OnNetworkDespawn()
    {
        level.OnValueChanged -= OnLevelChanged;
        blueprint.OnValueChanged -= OnFlagChanged;
        built.OnValueChanged -= OnFlagChanged;
        npc.OnValueChanged -= OnFlagChanged;
    }

    private void OnLevelChanged(int previous, int current)
    {
        RefreshState();
    }

    private void OnFlagChanged(bool previous, bool current)
    {
        RefreshState();
    }

    private void RefreshState()
    {
        RefreshVisuals();

        OnStateChanged?.Invoke();
    }

    private void RefreshVisuals()
    {
        if (stationVisual != null &&
            stationVisual != gameObject &&
            stationVisual.transform.IsChildOf(transform))
        {
            stationVisual.SetActive(IsBuilt);
        }

        if (npcVisual != null &&
            npcVisual != gameObject &&
            npcVisual.transform.IsChildOf(transform))
        {
            npcVisual.SetActive(
                IsBuilt && NPCUnlocked
            );
        }
    }

    public bool IsConfigurationValid()
    {
        return
            HUBStructureConstants.IsValidId(stationId) &&
            Enum.IsDefined(
                typeof(CraftingStationType),
                stationType
            ) &&
            HUBStructureConstants.IsValidBuiltLevel(
                level.Value
            );
    }

    public CraftingStationAccessResult GetAccessResult()
    {
        if (!IsSpawned || !IsConfigurationValid())
        {
            return CraftingStationAccessResult.InvalidStation;
        }

        if (!BlueprintUnlocked)
        {
            return CraftingStationAccessResult.BlueprintLocked;
        }

        if (!IsBuilt)
        {
            return CraftingStationAccessResult.NotBuilt;
        }

        if (RequiresNPC && !NPCUnlocked)
        {
            return CraftingStationAccessResult.MissingNPC;
        }

        return CraftingStationAccessResult.Available;
    }

    // Called only by trusted server-side systems.
    public bool UnlockBlueprint()
    {
        if (!IsServer ||
            !IsSpawned ||
            !IsConfigurationValid() ||
            BlueprintUnlocked)
            return false;

        blueprint.Value = true;

        return true;
    }

    // Called by the future NPC rescue / quest system.
    public bool UnlockNPC()
    {
        if (!IsServer ||
            !IsSpawned ||
            !IsConfigurationValid() ||
            NPCUnlocked)
            return false;

        npc.Value = true;

        return true;
    }

    // The construction transaction will call this
    // after validating and consuming materials.
    public bool BuildStation()
    {
        if (!IsServer ||
            !IsHost ||
            !CanRestore)
            return false;

        level.Value = 0;

        built.Value = true;

        return true;
    }

    // Does NOT require the target station's NPC.
    public bool UpgradeStationLevel()
    {
        if (!IsServer ||
            !IsHost ||
            !CanUpgrade)
            return false;

        level.Value++;

        return true;
    }

    // Demolishing is intentionally disabled.
    // Kept for compatibility with older scripts.
    public bool DemolishStation()
    {
        return false;
    }

    public CraftingStationProgressData CaptureState()
    {
        return new CraftingStationProgressData
        {
            stationId = StationId,
            stationType = StationType,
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

        if (data.stationId != StationId ||
            data.stationType != StationType)
            return false;

        if (!HUBStructureConstants.IsValidStationLevel(
            data.level))
            return false;

        if (data.isBuilt &&
            !data.blueprintUnlocked)
            return false;

        if (!data.isBuilt &&
            data.level != CraftingStationLevel.Level0)
            return false;

        blueprint.Value = data.blueprintUnlocked;

        npc.Value = data.npcUnlocked;

        level.Value = (int)data.level;

        built.Value = data.isBuilt;

        RefreshState();

        return true;
    }

#if UNITY_EDITOR

    [ContextMenu("TEST/Unlock Blueprint")]
    private void TestUnlockBlueprint()
    {
        Debug.Log(
            $"[{stationId}] Unlock Blueprint: " +
            UnlockBlueprint()
        );
    }

    [ContextMenu("TEST/Unlock NPC")]
    private void TestUnlockNPC()
    {
        Debug.Log(
            $"[{stationId}] Unlock NPC: " +
            UnlockNPC()
        );
    }

    [ContextMenu("TEST/Build Station")]
    private void TestBuildStation()
    {
        Debug.Log(
            $"[{stationId}] Build Station: " +
            BuildStation()
        );
    }

    [ContextMenu("TEST/Upgrade Station")]
    private void TestUpgradeStation()
    {
        Debug.Log(
            $"[{stationId}] Upgrade Station: " +
            UpgradeStationLevel()
        );
    }

    [ContextMenu("TEST/Reset Station")]
    private void TestResetStation()
    {
        if (!IsServer || !IsSpawned)
            return;

        built.Value = false;
        level.Value = 0;
        blueprint.Value = false;
        npc.Value = false;

        RefreshState();

        Debug.Log($"[{stationId}] Station reset.");
    }

#endif
}