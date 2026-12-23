using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public struct DungeonMapAvailability : INetworkSerializable, IEquatable<DungeonMapAvailability>
{
    public FixedString128Bytes ProfileId;
    public FixedString512Bytes Reason;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref ProfileId);
        serializer.SerializeValue(ref Reason);
    }

    public bool Equals(DungeonMapAvailability other)
    {
        return ProfileId.Equals(other.ProfileId) && Reason.Equals(other.Reason);
    }
}

public partial class DungeonPortal
{
    [Header("Map selection (optional)")]
    [Tooltip("Profiles selected at the linked Expedition Station. Empty preserves the single fixed-map portal.")]
    [SerializeField] private QuestDungeonProfile[] mapChoices = Array.Empty<QuestDungeonProfile>();

    private const int MaxMapChoices = 32;
    private NetworkList<DungeonMapAvailability> mapAvailability;
    private readonly NetworkVariable<FixedString128Bytes> selectedMapId =
        new NetworkVariable<FixedString128Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<uint> selectionRevision = new NetworkVariable<uint>(0,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public uint SelectionRevision => selectionRevision.Value;
    private float nextMapRefresh;
    private QuestDungeonProfile entrySelectedProfile;
    private string entryResolvedScene;

    public bool UsesMapSelection => mapChoices != null && mapChoices.Length > 0;
    public int MapCount => UsesMapSelection ? Mathf.Min(mapChoices.Length, MaxMapChoices) : 0;
    public string SelectedMapId => selectedMapId.Value.ToString();
    public bool IsPreparing => readySystem != null && readySystem.IsLocked.Value;
    public PortalReadySystem ReadySystem => readySystem;

    private void InitializeMapSelection()
    {
        mapAvailability = new NetworkList<DungeonMapAvailability>(null,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    }

    private void SpawnMapSelection()
    {
        entrySelectedProfile = null;
        entryResolvedScene = null;
        nextMapRefresh = 0f;
        if (IsServer)
        {
            selectedMapId.Value = default;
            selectionRevision.Value = 0;
            mapAvailability.Clear();
            if (UsesMapSelection && mapChoices.Length > MaxMapChoices)
                Debug.LogError("[MapSelection] At most 32 maps are supported per portal.", this);
        }
    }

    public QuestDungeonProfile GetMap(int index)
    {
        return index >= 0 && index < MapCount ? mapChoices[index] : null;
    }

    public int FindMap(string id)
    {
        if (string.IsNullOrEmpty(id)) return -1;
        int found = -1;
        for (int i = 0; i < MapCount; i++)
        {
            QuestDungeonProfile map = GetMap(i);
            if (map == null || map.profileId != id) continue;
            if (found >= 0) return -1;
            found = i;
        }
        return found;
    }

    public string GetMapBlockReason(int index)
    {
        QuestDungeonProfile map = GetMap(index);
        if (map == null || !map.IsValidId || FindMap(map.profileId) != index)
            return "Missing or duplicate map profile ID.";
        if (!IsSpawned || mapAvailability == null || mapAvailability.Count != MapCount)
            return "Checking party requirements...";
        DungeonMapAvailability status = mapAvailability[index];
        if (status.ProfileId.ToString() != map.profileId)
            return "Map configuration differs from the host.";
        return status.Reason.ToString();
    }

    private bool CanEditSelection
    {
        get
        {
            return IsServer && IsSpawned && readySystem != null && !readySystem.IsLocked.Value &&
                phase == EntryPhase.Idle && !EntryInProgress && !HubReturnPortal.ReturnInProgress &&
                SceneManager.GetActiveScene().name == "MapaHUB";
        }
    }

    private bool TryGetMapSnapshot(bool requiresQuestManager,
        out QuestExpeditionSnapshot snapshot, out string reason)
    {
        snapshot = null;
        reason = null;

        if (!TryResolveDungeonScene(out _, out reason))
            return false;

        QuestManager manager = QuestManager.Instance;
        if (manager == null)
        {
            if (!requiresQuestManager) return true;
            reason = "QuestManager is unavailable.";
            return false;
        }

        return manager.TryCaptureExpedition(out snapshot, out reason);
    }

    private bool TryResolveDungeonScene(out string sceneName, out string reason)
    {
        sceneName = null;
        reason = "Set Dungeon Scene to MapaTEST and include the MapaTEST scene in Build Profiles.";
        // Allow case variations and a full asset path in the Inspector, but require
        // the actual loaded scene name used by the inventory and extraction systems.
        string requested = (dungeonScene ?? "").Trim().Replace('\\', '/');
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (name != "MapaTEST") continue;
            bool matches = string.Equals(requested, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(requested, path, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(requested, name + ".unity", StringComparison.OrdinalIgnoreCase);
            if (!matches) continue;
            if (sceneName != null)
            {
                sceneName = null;
                reason = "Keep exactly one MapaTEST scene in Build Profiles.";
                return false;
            }
            // NGO uses scene names. Require one unique supported scene name.
            sceneName = name;
        }
        if (sceneName == null) return false;
        int count = 0;
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            if (System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i)) == sceneName)
                count++;
        if (count != 1)
        {
            sceneName = null;
            reason = "Keep exactly one MapaTEST scene in Build Profiles.";
            return false;
        }
        reason = null;
        return true;
    }

    private bool EvaluateMap(QuestDungeonProfile profile, QuestExpeditionSnapshot snapshot,
        out string reason)
    {
        reason = null;
        if (profile != null && !profile.IsValidId)
        {
            reason = "Invalid dungeon profile ID.";
            return false;
        }

        if (profile != null && !profile.TryValidateGenerationOverrides(out reason))
            return false;

        if (snapshot == null)
        {
            if (profile != null || (entryRequirements != null && entryRequirements.HasConditions))
            {
                reason = "Party quest data is not synchronized.";
                return false;
            }
            return true;
        }

        return snapshot.Allows(entryRequirements, out reason) &&
            (profile == null || snapshot.Allows(profile.entryRequirements, out reason));
    }

    private static FixedString512Bytes ToFixedReason(string reason)
    {
        string message = reason ?? "";
        if (System.Text.Encoding.UTF8.GetByteCount(message) > 509)
            message = "Map requirements are not met.";
        return new FixedString512Bytes(message);
    }

    private void RefreshMapAvailability()
    {
        if (!UsesMapSelection || !CanEditSelection || Time.unscaledTime < nextMapRefresh)
            return;
        nextMapRefresh = Time.unscaledTime + 0.75f;

        bool captured = TryGetMapSnapshot(true, out QuestExpeditionSnapshot snapshot, out string captureError);
        if (mapAvailability.Count != MapCount)
        {
            mapAvailability.Clear();
            for (int i = 0; i < MapCount; i++) mapAvailability.Add(default);
        }

        for (int i = 0; i < MapCount; i++)
        {
            QuestDungeonProfile profile = GetMap(i);
            string reason;
            if (mapChoices.Length > MaxMapChoices)
                reason = "Too many map profiles.";
            else if (profile == null || !profile.IsValidId || FindMap(profile.profileId) != i)
                reason = "Missing or duplicate map profile ID.";
            else if (!captured)
                reason = captureError ?? "Party quest data unavailable.";
            else if (!EvaluateMap(profile, snapshot, out reason))
                reason = reason ?? "Map requirements are not met.";
            else reason = "";

            DungeonMapAvailability next = new DungeonMapAvailability
            {
                ProfileId = profile != null && profile.IsValidId
                    ? new FixedString128Bytes(profile.profileId) : default,
                Reason = ToFixedReason(reason)
            };
            if (!mapAvailability[i].Equals(next))
                mapAvailability[i] = next;
        }

        int selected = FindMap(SelectedMapId);
        string selectedReason = selected >= 0 ? GetMapBlockReason(selected) : "Select a map first.";
        if (readySystem.ReadyCount.Value > 0 && !string.IsNullOrEmpty(selectedReason))
        {
            readySystem.ResetReadyState();
            readySystem.SetQuestBlockReason(selectedReason);
        }
    }

    public bool CanSelectMapLocally()
    {
        ExpeditionStation station = ExpeditionStation.FindFor(this);
        return station != null && station.CanInteractLocally();
    }

    private bool CanSelectMapOnServer(ulong clientId)
    {
        ExpeditionStation station = ExpeditionStation.FindFor(this);
        return station != null && station.CanClientInteract(clientId);
    }

    public void RequestMapSelection(int index)
    {
        if (!IsSpawned || !IsHost || IsPreparing || readySystem == null ||
            !CanSelectMapLocally()) return;

        QuestDungeonProfile profile = GetMap(index);
        if (profile == null || !profile.IsValidId || FindMap(profile.profileId) != index) return;
        SelectMapRpc(new FixedString128Bytes(profile.profileId));
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void SelectMapRpc(FixedString128Bytes id, RpcParams rpc = default)
    {
        if (!CanEditSelection || !UsesMapSelection || mapChoices.Length > MaxMapChoices ||
            rpc.Receive.SenderClientId != Unity.Netcode.NetworkManager.ServerClientId ||
            !CanSelectMapOnServer(rpc.Receive.SenderClientId))
            return;

        int index = FindMap(id.ToString());
        if (index < 0) return;

        if (!TryGetMapSnapshot(true, out QuestExpeditionSnapshot snapshot, out string reason) ||
            !EvaluateMap(GetMap(index), snapshot, out reason))
        {
            readySystem.SetQuestBlockReason(reason ?? "Map unavailable.");
            nextMapRefresh = 0f;
            return;
        }

        if (!selectedMapId.Value.Equals(id))
        {
            readySystem.ResetReadyState();
            selectedMapId.Value = id;
            selectionRevision.Value++;
        }
        readySystem.SetQuestBlockReason("");
        nextMapRefresh = 0f;
    }

    internal bool CanReadyForSelectedMap(out string reason)
    {
        reason = null;
        if (!UsesMapSelection) return true;
        int index = FindMap(SelectedMapId);
        if (index < 0 || mapChoices.Length > MaxMapChoices)
        {
            reason = "Host must select a valid map.";
            return false;
        }
        if (!TryGetMapSnapshot(true, out QuestExpeditionSnapshot snapshot, out reason))
            return false;
        return EvaluateMap(GetMap(index), snapshot, out reason);
    }
}
