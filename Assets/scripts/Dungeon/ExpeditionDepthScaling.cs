using System;
using Unity.Netcode;
using UnityEngine;

// Optional per-scene balance settings. Without this component, the built-in
// default curve still works. Put one in DungeonMap and EncounterMap when using
// a custom asset. Map overrides use the logical Forest/Cave profile, not a layout.
[DisallowMultipleComponent]
public sealed class ExpeditionDepthScaling : MonoBehaviour
{
    [Serializable]
    public sealed class MapOverride
    {
        public QuestDungeonProfile map;
        public ExpeditionDepthScalingProfile scaling;
    }

    [SerializeField] private ExpeditionDepthScalingProfile defaultScaling;
    [SerializeField] private MapOverride[] mapOverrides = Array.Empty<MapOverride>();

    private ExpeditionDepthScalingProfile FindProfile(string profileId)
    {
        foreach (MapOverride entry in mapOverrides ?? Array.Empty<MapOverride>())
            if (entry != null && entry.map != null && entry.scaling != null &&
                entry.map.profileId == profileId)
                return entry.scaling;
        return defaultScaling;
    }

    // False means the local authoritative generator has not finished yet.
    // Never use a previous scene's static generator or the total run depth.
    public static bool TryCapture(Component owner, out DepthScalingSnapshot snapshot)
    {
        snapshot = DepthScalingSnapshot.Identity;
        if (owner == null) return true;
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening || !nm.IsServer || nm.ShutdownInProgress) return true;

        var scene = owner.gameObject.scene;
        ExpeditionSessionState state;
        if (scene.name == "DungeonMap")
        {
            var rooms = RoomManager.Instance;
            if (rooms == null || rooms.gameObject.scene != scene || !rooms.GenerationComplete) return false;
            state = rooms.CurrentExpedition;
        }
        else if (scene.name == "EncounterMap")
        {
            var encounter = EncounterMapGenerator.Instance;
            if (encounter == null || encounter.gameObject.scene != scene || !encounter.GenerationComplete) return false;
            state = encounter.CurrentExpedition;
        }
        else return true; // HUB, story scenes, menu, other scenes: no scaling.

        if (!state.IsValid || state.tier != DungeonTier.T3 || !state.IsDepthMode || state.ScalingDepth <= 0)
            return true;

        ExpeditionDepthScalingProfile profile = null;
        foreach (var settings in FindObjectsByType<ExpeditionDepthScaling>(FindObjectsSortMode.None))
        {
            if (settings.gameObject.scene != scene || !settings.isActiveAndEnabled) continue;
            profile = settings.FindProfile(state.profileId);
            break;
        }
        snapshot = DepthScalingSnapshot.Calculate(state.ScalingDepth, profile);
        return true;
    }

#if UNITY_EDITOR
    [ContextMenu("Debug/Print Current Scaling (Host)")]
    private void DebugPrint()
    {
        if (!Application.isPlaying || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
        {
            Debug.LogWarning("[Depth Scaling] Run a dungeon as host.", this);
            return;
        }
        if (!TryCapture(this, out var snapshot))
        {
            Debug.LogWarning("[Depth Scaling] Waiting for generated expedition.", this);
            return;
        }
        Debug.Log("[Depth Scaling] " + snapshot, this);
    }
#endif
}
