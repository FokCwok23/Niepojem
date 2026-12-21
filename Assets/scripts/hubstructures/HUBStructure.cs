using System;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CraftingStationState))]
public class HUBStructure : MonoBehaviour
{
    [Header("Structure Definition")]
    [SerializeField]
    private HUBStructureData data;

    [Header("References")]
    [SerializeField]
    private CraftingStationState stationState;

    [SerializeField]
    private Transform interactionPoint;

    public HUBStructureData Data => data;

    public CraftingStationState State => stationState;

    public string StructureId =>
        data != null
            ? data.StructureId
            : string.Empty;

    public string DisplayName =>
        data != null
            ? data.DisplayName
            : gameObject.name;

    public Transform InteractionPoint =>
        interactionPoint != null
            ? interactionPoint
            : transform;

    public bool IsBuilt =>
        stationState != null &&
        stationState.IsBuilt;

    public bool BlueprintUnlocked =>
        stationState != null &&
        stationState.BlueprintUnlocked;

    public bool NPCUnlocked =>
        stationState != null &&
        stationState.NPCUnlocked;

    public bool CanUse =>
        IsConfigurationValid() &&
        stationState.CanUse;

    public bool CanRestore =>
        IsConfigurationValid() &&
        stationState.CanRestore;

    public bool CanUpgrade =>
        IsConfigurationValid() &&
        stationState.CanUpgrade &&
        data.CanUpgradeFrom((int)stationState.Level);

    public CraftingStationLevel Level =>
        stationState != null
            ? stationState.Level
            : CraftingStationLevel.Level0;

    public HUBStructureLevel VisualLevel =>
        IsBuilt
            ? (HUBStructureLevel)(int)Level
            : HUBStructureLevel.Ruins;

    public event Action OnStructureChanged;

    private void Awake()
    {
        if (stationState == null)
        {
            stationState =
                GetComponent<CraftingStationState>();
        }
    }

    private void OnEnable()
    {
        if (stationState == null)
        {
            stationState =
                GetComponent<CraftingStationState>();
        }

        if (stationState != null)
        {
            stationState.OnStateChanged += HandleStateChanged;
        }
    }

    private void OnDisable()
    {
        if (stationState != null)
        {
            stationState.OnStateChanged -= HandleStateChanged;
        }
    }

    private void HandleStateChanged()
    {
        OnStructureChanged?.Invoke();
    }

    public bool IsConfigurationValid()
    {
        if (data == null ||
            stationState == null ||
            !data.IsCraftingStation)
            return false;

        return
            data.StructureId == stationState.StationId &&
            data.StationType == stationState.StationType &&
            data.RequiresNPC == stationState.RequiresNPC &&
            data.RequiresBlueprint &&
            data.IsValidLevel((int)stationState.Level);
    }

    public bool IsInRange(Transform player)
    {
        if (player == null ||
            data == null ||
            player.gameObject.scene != gameObject.scene)
            return false;

        float distance = Vector2.Distance(
            player.position,
            InteractionPoint.position
        );

        return distance <= data.InteractionRange;
    }

    public ConstructionRecipeData GetCurrentRecipe(
        HUBStructureDatabase database)
    {
        if (database == null ||
            !IsConfigurationValid())
            return null;

        if (!IsBuilt)
        {
            return database.GetRestorationRecipe(
                StructureId
            );
        }

        if (!CanUpgrade)
            return null;

        return database.GetUpgradeRecipe(
            StructureId,
            Level
        );
    }

    [ContextMenu("Validate Structure")]
    private void ValidateStructure()
    {
        if (stationState == null)
        {
            stationState =
                GetComponent<CraftingStationState>();
        }

        if (IsConfigurationValid() &&
            data.IsValid())
        {
            Debug.Log(
                $"[HUBStructure] VALID: {StructureId}",
                this
            );
        }
        else
        {
            Debug.LogError(
                $"[HUBStructure] INVALID: {name}",
                this
            );
        }
    }
}