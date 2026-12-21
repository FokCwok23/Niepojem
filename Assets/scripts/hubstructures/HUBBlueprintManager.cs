using System;
using UnityEngine;
using Unity.Netcode;

[DisallowMultipleComponent]
public class HUBBlueprintManager : MonoBehaviour
{
    [Header("References")]
    [SerializeField]
    private HUBStructureRegistry registry;

    [Header("Testing")]
    [SerializeField]
    private string testBlueprintId =
        "blueprint_extractor";

    public event Action<string> OnBlueprintUnlocked;

    private void Awake()
    {
        if (registry == null)
        {
            registry =
                GetComponent<HUBStructureRegistry>();
        }
    }

    private bool IsServerAvailable()
    {
        return NetworkManager.Singleton != null &&
               NetworkManager.Singleton.IsListening &&
               NetworkManager.Singleton.IsServer;
    }

    public bool IsBlueprintUnlocked(string blueprintId)
    {
        HUBStructure structure =
            GetStructureByBlueprint(blueprintId);

        return structure != null &&
               structure.BlueprintUnlocked;
    }

    public HUBStructure GetStructureByBlueprint(
        string blueprintId)
    {
        if (registry == null ||
            registry.Database == null)
            return null;

        HUBStructureData data =
            registry.Database.GetStructureByBlueprint(
                blueprintId
            );

        if (data == null)
            return null;

        return registry.GetStructure(
            data.StructureId
        );
    }

    public bool UnlockBlueprint(string blueprintId)
    {
        if (!IsServerAvailable())
            return false;

        HUBStructure structure =
            GetStructureByBlueprint(blueprintId);

        if (structure == null ||
            !structure.IsConfigurationValid() ||
            !structure.State.IsSpawned)
            return false;

        if (structure.BlueprintUnlocked)
            return true;

        if (!structure.State.UnlockBlueprint())
            return false;

        Debug.Log(
            $"[HUB Blueprint] Unlocked: {blueprintId}"
        );

        OnBlueprintUnlocked?.Invoke(blueprintId);

        return true;
    }

    public bool UnlockBlueprintForStructure(
        string structureId)
    {
        if (!IsServerAvailable() ||
            registry == null)
            return false;

        HUBStructure structure =
            registry.GetStructure(structureId);

        if (structure == null ||
            structure.Data == null ||
            !structure.Data.RequiresBlueprint)
            return false;

        return UnlockBlueprint(
            structure.Data.BlueprintId
        );
    }

#if UNITY_EDITOR

    [ContextMenu("TEST/Unlock Blueprint")]
    private void TestUnlockBlueprint()
    {
        bool result =
            UnlockBlueprint(testBlueprintId);

        Debug.Log(
            $"[HUB Blueprint] Test " +
            $"{testBlueprintId}: {result}"
        );
    }

#endif
}