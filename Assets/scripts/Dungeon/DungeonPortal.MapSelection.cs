using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public struct DungeonMapAvailability : INetworkSerializable, IEquatable<DungeonMapAvailability>
{
    public FixedString128Bytes ProfileId;
    public FixedString512Bytes Reason;
    public long EntryBalance;
    public long Tier1Clears;
    public long Tier2Clears;
    public long Tier3Clears;
    public byte UnlockedTiers;
    public bool DepthUnlocked;
    public bool ProgressAvailable;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref ProfileId);
        serializer.SerializeValue(ref Reason);
        serializer.SerializeValue(ref EntryBalance);
        serializer.SerializeValue(ref Tier1Clears);
        serializer.SerializeValue(ref Tier2Clears);
        serializer.SerializeValue(ref Tier3Clears);
        serializer.SerializeValue(ref UnlockedTiers);
        serializer.SerializeValue(ref DepthUnlocked);
        serializer.SerializeValue(ref ProgressAvailable);
    }

    public bool Equals(DungeonMapAvailability other)
    {
        return ProfileId.Equals(other.ProfileId) &&
            Reason.Equals(other.Reason) && EntryBalance == other.EntryBalance &&
            Tier1Clears == other.Tier1Clears && Tier2Clears == other.Tier2Clears &&
            Tier3Clears == other.Tier3Clears && UnlockedTiers == other.UnlockedTiers &&
            DepthUnlocked == other.DepthUnlocked && ProgressAvailable == other.ProgressAvailable;
    }
}

public struct ExpeditionSelectionState : INetworkSerializable, IEquatable<ExpeditionSelectionState>
{
    public FixedString128Bytes ProfileId;
    public DungeonTier Tier;
    public ExpeditionMode Mode;
    public uint Revision;
    public ExpeditionTimeOfDay TimeOfDay;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref ProfileId);
        serializer.SerializeValue(ref Tier);
        serializer.SerializeValue(ref Mode);
        serializer.SerializeValue(ref Revision);
        serializer.SerializeValue(ref TimeOfDay);
    }

    public bool Equals(ExpeditionSelectionState other)
    {
        return ProfileId.Equals(other.ProfileId) && Tier == other.Tier &&
            Mode == other.Mode && TimeOfDay == other.TimeOfDay && Revision == other.Revision;
    }
}

public partial class DungeonPortal
{
    [Header("Map selection (optional)")]
    [Tooltip("Profiles selected at the linked Expedition Station. Empty preserves the single fixed-map portal.")]
    [SerializeField] private QuestDungeonProfile[] mapChoices = Array.Empty<QuestDungeonProfile>();

    private const int MaxMapChoices = 32;
    private NetworkList<DungeonMapAvailability> mapAvailability;
    private readonly NetworkVariable<ExpeditionSelectionState> selectedExpedition =
        new NetworkVariable<ExpeditionSelectionState>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public uint SelectionRevision => selectedExpedition.Value.Revision;
    public DungeonTier SelectedTier => selectedExpedition.Value.Tier;
    public ExpeditionMode SelectedMode => selectedExpedition.Value.Mode;
    public ExpeditionTimeOfDay SelectedTime => selectedExpedition.Value.TimeOfDay;
    private float nextMapRefresh;
    private QuestDungeonProfile entrySelectedProfile;
    private string entryResolvedScene;

    public bool UsesMapSelection => mapChoices != null && mapChoices.Length > 0;
    public int MapCount => UsesMapSelection ? Mathf.Min(mapChoices.Length, MaxMapChoices) : 0;
    public string SelectedMapId => selectedExpedition.Value.ProfileId.ToString();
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
            selectedExpedition.Value = new ExpeditionSelectionState
            {
                Tier = DungeonTier.T1,
                Mode = ExpeditionMode.Normal
            };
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
        bool selected = index >= 0 && index == FindMap(SelectedMapId);
        return GetExpeditionBlockReason(index,
            selected ? SelectedTier : DungeonTier.T1,
            selected ? SelectedMode : ExpeditionMode.Normal);
    }

    private string GetBaseMapBlockReason(int index)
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

    public long GetMapEntryBalance(int index)
    {
        QuestDungeonProfile map = GetMap(index);
        if (map == null || !map.IsValidId || FindMap(map.profileId) != index ||
            !IsSpawned || mapAvailability == null || index >= mapAvailability.Count ||
            mapAvailability.Count != MapCount)
            return -2;

        DungeonMapAvailability status = mapAvailability[index];
        return status.ProfileId.ToString() == map.profileId ? status.EntryBalance : -2;
    }

    private bool TryGetAvailability(int index, out DungeonMapAvailability state)
    {
        state = default;
        QuestDungeonProfile profile = GetMap(index);
        if (profile == null || !profile.IsValidId || FindMap(profile.profileId) != index ||
            !IsSpawned || mapAvailability == null || mapAvailability.Count != MapCount)
            return false;
        state = mapAvailability[index];
        return state.ProfileId.ToString() == profile.profileId;
    }

    public bool TryGetDisplayedProgress(int index, out MapCompletionCounts counts)
    {
        counts = default;
        if (!TryGetAvailability(index, out var state) || !state.ProgressAvailable)
            return false;
        counts = new MapCompletionCounts(state.Tier1Clears, state.Tier2Clears, state.Tier3Clears);
        return true;
    }

    private static byte TierBit(DungeonTier tier)
    {
        return (int)tier >= 1 && (int)tier <= 3
            ? (byte)(1 << ((int)tier - 1)) : (byte)0;
    }

    public bool IsTierUnlocked(int index, DungeonTier tier)
    {
        byte bit = TierBit(tier);
        return bit != 0 && TryGetAvailability(index, out var state) &&
            (state.UnlockedTiers & bit) != 0;
    }

    public bool IsDepthModeUnlocked(int index)
    {
        return TryGetAvailability(index, out var state) && state.DepthUnlocked;
    }

    public string GetExpeditionBlockReason(int index, DungeonTier tier, ExpeditionMode mode)
    {
        string baseReason = GetBaseMapBlockReason(index);
        if (!string.IsNullOrEmpty(baseReason)) return baseReason;

        QuestDungeonProfile profile = GetMap(index);
        if (profile == null || !profile.SupportsExpedition(tier, mode))
            return "This tier or mode is unavailable.";

        if (!IsTierUnlocked(index, tier))
            return "This map tier is locked.";

        if (mode == ExpeditionMode.Depth && !IsDepthModeUnlocked(index))
            return "Depth Mode is locked.";

        return "";
    }

    private static long ReadEntryBalance(QuestDungeonProfile profile, Dictionary<string, long> balances)
    {
        if (profile == null || !profile.IsValidId) return -2;
        if (!profile.UsesHubEntryTickets) return -1;
        if (balances == null) return -2;
        return balances.TryGetValue(profile.profileId, out long value) ? value : 0L;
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
        reason = "Set Dungeon Scene to DungeonMap and include the DungeonMap scene in Build Profiles.";
        // Allow case variations and a full asset path in the Inspector, but require
        // the actual loaded scene name used by the inventory and extraction systems.
        string requested = (dungeonScene ?? "").Trim().Replace('\\', '/');
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            if (name != "DungeonMap") continue;
            bool matches = string.Equals(requested, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(requested, path, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(requested, name + ".unity", StringComparison.OrdinalIgnoreCase);
            if (!matches) continue;
            if (sceneName != null)
            {
                sceneName = null;
                reason = "Keep exactly one DungeonMap scene in Build Profiles.";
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
            reason = "Keep exactly one DungeonMap scene in Build Profiles.";
            return false;
        }
        reason = null;
        return true;
    }

    private bool EvaluateBaseMap(QuestDungeonProfile profile, QuestExpeditionSnapshot snapshot,
        out string reason, long suppliedBalance = long.MinValue)
    {
        reason = null;
        if (profile == null)
        {
            // Fixed-map legacy portal: preserve original quest-gate behaviour.
            if (entryRequirements != null && entryRequirements.HasConditions)
            {
                if (snapshot == null)
                {
                    reason = "Party quest data is not synchronized.";
                    return false;
                }
                return snapshot.Allows(entryRequirements, out reason);
            }
            return true;
        }

        if (!profile.IsValidId || !Enum.IsDefined(typeof(DungeonEntryMode), profile.EffectiveEntryMode))
        {
            reason = "Invalid dungeon profile or entry mode.";
            return false;
        }
        if (!profile.TryValidateGenerationOverrides(out reason)) return false;

        if (profile.UsesHubEntryTickets)
        {
            long balance = suppliedBalance;
            if (balance == long.MinValue)
            {
                HUBSaveSystem.TryReadMapEntries(out Dictionary<string, long> balances);
                balance = ReadEntryBalance(profile, balances);
            }
            if (balance < 0)
            {
                reason = "HUB entry balance unavailable.";
                return false;
            }
            if (balance == 0)
            {
                reason = "No HUB entries remaining.";
                return false;
            }
            // Normal maps do not require individual story progression.
            return true;
        }

        if (!profile.RequiresStoryAccess) return true;
        if (snapshot == null)
        {
            reason = "Party quest data is not synchronized.";
            return false;
        }
        if ((profile.entryRequirements == null || !profile.entryRequirements.HasConditions) &&
            (entryRequirements == null || !entryRequirements.HasConditions))
        {
            reason = "Story map requires configured quest access rules.";
            return false;
        }

        return snapshot.AllowsStoryMap(entryRequirements, out reason) &&
            snapshot.AllowsStoryMap(profile.entryRequirements, out reason);
    }

    // Existing main portal invokes this before locking and again before scene loading.
    private bool EvaluateMap(QuestDungeonProfile profile, QuestExpeditionSnapshot snapshot,
        out string reason)
    {
        if (!EvaluateBaseMap(profile, snapshot, out reason)) return false;
        if (!UsesMapSelection) return true; // legacy fixed portal remains T1 Normal

        if (profile == null || profile.profileId != SelectedMapId)
        {
            reason = "The selected expedition changed.";
            return false;
        }
        return EvaluateTierOnHost(profile, SelectedTier, SelectedMode, out reason);
    }

    private bool EvaluateTierOnHost(QuestDungeonProfile profile, DungeonTier tier,
        ExpeditionMode mode, out string reason)
    {
        reason = "Invalid expedition tier or mode.";
        if (profile == null || !profile.SupportsExpedition(tier, mode)) return false;

        if (profile.RequiresStoryAccess)
        {
            reason = null;
            return true; // SupportsExpedition already restricts story to T1 Normal
        }

        if (!HUBSaveSystem.TryGetMapProgress(profile, out MapCompletionCounts counts))
        {
            reason = "HUB map progress unavailable.";
            return false;
        }
        if (!profile.IsTierUnlocked(tier, counts.Tier1, counts.Tier2))
        {
            reason = "This map tier is locked.";
            return false;
        }
        reason = null;
        return true;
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
        HUBSaveSystem.TryReadMapEntries(out Dictionary<string, long> balances);
        bool hasProgress = HUBSaveSystem.TryReadMapProgress(out var progress);
        if (mapAvailability.Count != MapCount)
        {
            mapAvailability.Clear();
            for (int i = 0; i < MapCount; i++) mapAvailability.Add(default);
        }

        for (int i = 0; i < MapCount; i++)
        {
            QuestDungeonProfile profile = GetMap(i);
            long balance = ReadEntryBalance(profile, balances);
            string reason;
            if (mapChoices.Length > MaxMapChoices)
                reason = "Too many map profiles.";
            else if (profile == null || !profile.IsValidId || FindMap(profile.profileId) != i)
                reason = "Missing or duplicate map profile ID.";
            else if (!captured)
                reason = captureError ?? "Party quest data unavailable.";
            else if (!EvaluateBaseMap(profile, snapshot, out reason, balance))
                reason = reason ?? "Map requirements are not met.";
            else reason = "";

            byte unlocked = 0;
            bool depthUnlocked = false;
            MapCompletionCounts counts = default;
            bool validProfile = profile != null && profile.IsValidId &&
                FindMap(profile.profileId) == i;
            bool progressAvailable = validProfile && !profile.RequiresStoryAccess && hasProgress;
            if (validProfile)
            {
                if (profile.RequiresStoryAccess)
                    unlocked = TierBit(DungeonTier.T1);
                else if (progressAvailable)
                {
                    progress.TryGetValue(profile.profileId, out counts);
                    for (int value = 1; value <= 3; value++)
                    {
                        DungeonTier tier = (DungeonTier)value;
                        if (profile.IsTierUnlocked(tier, counts.Tier1, counts.Tier2))
                            unlocked |= TierBit(tier);
                    }
                    depthUnlocked = (unlocked & TierBit(DungeonTier.T3)) != 0 &&
                        profile.SupportsExpedition(DungeonTier.T3, ExpeditionMode.Depth);
                }
                else if (string.IsNullOrEmpty(reason))
                    reason = "HUB map progress unavailable.";
            }

            DungeonMapAvailability next = new DungeonMapAvailability
            {
                ProfileId = profile != null && profile.IsValidId
                    ? new FixedString128Bytes(profile.profileId) : default,
                Reason = ToFixedReason(reason),
                EntryBalance = balance,
                Tier1Clears = counts.Tier1,
                Tier2Clears = counts.Tier2,
                Tier3Clears = counts.Tier3,
                UnlockedTiers = unlocked,
                DepthUnlocked = depthUnlocked,
                ProgressAvailable = progressAvailable
            };
            if (!mapAvailability[i].Equals(next))
                mapAvailability[i] = next;
        }

        int selected = FindMap(SelectedMapId);
        string selectedReason = selected >= 0
            ? GetExpeditionBlockReason(selected, SelectedTier, SelectedMode)
            : "Select a map first.";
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
        RequestMapSelection(index, DungeonTier.T1, ExpeditionMode.Normal);
    }

    public void RequestMapSelection(int index, DungeonTier tier, ExpeditionMode mode, ExpeditionTimeOfDay time = ExpeditionTimeOfDay.Day)
    {
        if (!IsSpawned || !IsHost || IsPreparing || readySystem == null ||
            !CanSelectMapLocally()) return;

        QuestDungeonProfile profile = GetMap(index);
        if (profile == null || !profile.IsValidId || FindMap(profile.profileId) != index) return;
        SelectMapRpc(new FixedString128Bytes(profile.profileId), tier, mode, time);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void SelectMapRpc(FixedString128Bytes id, DungeonTier tier, ExpeditionMode mode, ExpeditionTimeOfDay time, RpcParams rpc = default)
    {
        if (!CanEditSelection || !UsesMapSelection || mapChoices.Length > MaxMapChoices ||
            rpc.Receive.SenderClientId != Unity.Netcode.NetworkManager.ServerClientId ||
            !CanSelectMapOnServer(rpc.Receive.SenderClientId))
            return;

        int index = FindMap(id.ToString());
        if (index < 0 || !Enum.IsDefined(typeof(ExpeditionTimeOfDay), time)) return;
        if (GetMap(index).RequiresStoryAccess) time = ExpeditionTimeOfDay.Day;

        if (!TryGetMapSnapshot(true, out QuestExpeditionSnapshot snapshot, out string reason) ||
            !EvaluateBaseMap(GetMap(index), snapshot, out reason) ||
            !EvaluateTierOnHost(GetMap(index), tier, mode, out reason))
        {
            readySystem.SetQuestBlockReason(reason ?? "Map unavailable.");
            nextMapRefresh = 0f;
            return;
        }

        ExpeditionSelectionState previous = selectedExpedition.Value;
        if (!previous.ProfileId.Equals(id) || previous.Tier != tier || previous.Mode != mode || previous.TimeOfDay != time)
        {
            readySystem.ResetReadyState();
            selectedExpedition.Value = new ExpeditionSelectionState
            {
                ProfileId = id,
                Tier = tier,
                Mode = mode,
                TimeOfDay = time,
                Revision = unchecked(previous.Revision + 1u)
            };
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
