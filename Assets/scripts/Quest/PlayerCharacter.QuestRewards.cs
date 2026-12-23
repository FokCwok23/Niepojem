using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Keeps reward completion and its inventory/progression update behind a save fence.
public partial class PlayerCharacter
{
    private NetworkVariable<ulong> QuestRewardRevision = new(
        0, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

    // Independent from UnityEngine.Random/dungeon generation. Used on the host only.
    private static readonly System.Random questRewardRandom = new System.Random();

    private sealed class PendingRandomReward
    {
        public QuestRewardData resolved;
        public bool dungeonLimited;
        public SmallTalkDungeonScope dungeon;
    }

    private readonly Dictionary<string, PendingRandomReward> pendingRandomRewards =
        new Dictionary<string, PendingRandomReward>();

    private bool localRewardPending;
    private ulong localRewardRevision;
    private ulong localRewardInventoryRevision;

    private void ResetQuestRewards()
    {
        pendingRandomRewards.Clear();
        localRewardPending = false;
        localRewardRevision = 0;
        localRewardInventoryRevision = 0;
    }

    private bool CanCaptureQuestRewards()
    {
        if (!IsOwner || localRewardPending ||
            localRewardRevision != QuestRewardRevision.Value)
            return false;

        if (localRewardInventoryRevision == 0)
            return true;

        return inventorySynchronization != null &&
            inventorySynchronization.InventoryRevision.Value >= localRewardInventoryRevision;
    }

    internal bool CommitQuestReward(QuestProgressData next, QuestRecord record,
        QuestRewardData rewards, out string reason)
    {
        if (record == null || record.status != QuestStatus.Completed)
        {
            reason = "Reward state is unavailable.";
            return false;
        }
        return CommitReward(next, record, rewards, null, SmallTalkRewardLimit.None, null, out reason);
    }

    // Only the validated NPC RPC may enter this path.
    private bool TryClaimSmallTalk(QuestNpc npc, string topicId, out string reason)
    {
        SmallTalkTopic topic = npc.GetSmallTalkTopic(topicId);
        if (!CanChangeQuestsServer || topic == null || !topic.HasReward)
        {
            reason = "Conversation reward is unavailable.";
            return false;
        }

        string key = SmallTalkTopic.ClaimKey(npc.npcId, topic.topicId);
        QuestProgressData next = GetServerPersonalQuestProgress();
        if (next == null)
        {
            reason = "Character progress is unavailable.";
            return false;
        }

        SmallTalkDungeonScope dungeon = null;
        switch (topic.rewardLimit)
        {
            case SmallTalkRewardLimit.OncePerCharacter:
                if (next.HasSmallTalkClaim(key))
                {
                    reason = "Reward already received by this character.";
                    return true;
                }
                if (!next.TryAddSmallTalkClaim(key))
                {
                    reason = "Could not register the reward in the character save.";
                    return false;
                }
                break;

            case SmallTalkRewardLimit.OncePerDungeon:
                dungeon = SmallTalkDungeonScope.FindForScene(npc.gameObject.scene);
                if (dungeon == null)
                {
                    reason = "This reward requires an active dungeon scope.";
                    return false;
                }
                if (dungeon.HasServerClaim(serverCharacter.characterId, key))
                {
                    // Let a reconnecting owner refresh its local display, without granting again.
                    if (IsOwner)
                        MarkLocalSmallTalkDungeonClaim(key);
                    else
                        SmallTalkDungeonClaimNoticeRpc(new FixedString512Bytes(key));
                    reason = "Reward already received in this dungeon.";
                    return true;
                }
                break;

            default:
                reason = "A limited reward mode is required.";
                return false;
        }

        if (!QuestProgressData.ValidateDefinitions(next, QuestManager.Instance.Database,
            false, serverCharacter.destinyId, out reason))
            return false;

        if (!CommitReward(next, null, topic.rewards, key, topic.rewardLimit, dungeon, out reason))
            return false;

        return true;
    }

    private string RewardRollKey(QuestRecord record, string smallTalkKey,
        SmallTalkDungeonScope dungeon)
    {
        if (record != null)
            return "quest:" + record.questId;
        if (dungeon == null)
            return "talk:" + smallTalkKey;
        return "dungeon:" + dungeon.GetInstanceID() + ":" + smallTalkKey;
    }

    private bool TryGetRewardRoll(QuestRewardData config, string key,
        SmallTalkDungeonScope dungeon, out QuestRewardData resolved, out string reason)
    {
        resolved = null;
        reason = null;

        if (pendingRandomRewards.TryGetValue(key, out PendingRandomReward cached))
        {
            if (!cached.dungeonLimited || (cached.dungeon != null && cached.dungeon == dungeon))
            {
                resolved = cached.resolved;
                return true;
            }
            pendingRandomRewards.Remove(key);
        }

        if (!config.HasRandomRewards)
        {
            resolved = config;
            return true;
        }

        // Releasing destroyed dungeon scopes keeps the retry cache bounded.
        List<string> stale = new List<string>();
        foreach (KeyValuePair<string, PendingRandomReward> pair in pendingRandomRewards)
            if (pair.Value.dungeonLimited && pair.Value.dungeon == null)
                stale.Add(pair.Key);
        foreach (string oldKey in stale)
            pendingRandomRewards.Remove(oldKey);

        if (pendingRandomRewards.Count >= 512)
        {
            reason = "Too many pending reward rolls.";
            return false;
        }
        ItemDatabase itemDb = database != null ? database.ItemDatabase : null;
        foreach (RandomQuestRewardEntry entry in config.randomPool)
        {
            if (entry.kind == RandomQuestRewardKind.Item &&
                (itemDb == null || itemDb.GetItem(entry.item.itemId) != entry.item))
            {
                reason = "Random reward item is not registered: " + entry.item.itemId;
                return false;
            }
        }

        if (!config.TryResolve(questRewardRandom, out resolved))
        {
            reason = "Invalid random reward configuration.";
            return false;
        }

        // A full inventory or failed save transaction must not reroll this reward
        // while the player remains in the same server character session.
        pendingRandomRewards[key] = new PendingRandomReward
        {
            resolved = resolved,
            dungeonLimited = dungeon != null,
            dungeon = dungeon
        };
        return true;
    }

    private static string RewardReceipt(QuestRewardData rewards, bool xpAtMaxLevel)
    {
        StringBuilder text = new StringBuilder("Reward received");
        bool wrote = false;

        if (rewards.experience > 0 && !xpAtMaxLevel)
        {
            text.Append(": ").Append(rewards.experience).Append(" XP");
            wrote = true;
        }
        if (rewards.items != null)
            foreach (QuestItemReward item in rewards.items)
            {
                text.Append(wrote ? ", " : ": ")
                    .Append(item.amount).Append("× ").Append(item.item.itemName);
                wrote = true;
            }
        if (rewards.experience > 0 && xpAtMaxLevel)
            text.Append(" (XP skipped at max level)");
        string receipt = text.Append('.').ToString();
        return receipt.Length <= 900 ? receipt : receipt.Substring(0, 900) + "…";
    }

    private bool CommitReward(QuestProgressData next, QuestRecord record,
        QuestRewardData rewards, string smallTalkKey, SmallTalkRewardLimit smallTalkLimit,
        SmallTalkDungeonScope dungeon, out string reason)
    {
        reason = null;

        if (!CanChangeQuestsServer || rewards == null || !rewards.IsValid() ||
            next == null || !QuestProgressData.IsStructurallyValid(next) ||
            inventorySynchronization == null || playerInventory == null ||
            (record == null && (!SmallTalkTopic.IsValidClaimKey(smallTalkKey) ||
                (smallTalkLimit != SmallTalkRewardLimit.OncePerCharacter &&
                 smallTalkLimit != SmallTalkRewardLimit.OncePerDungeon) ||
                (smallTalkLimit == SmallTalkRewardLimit.OncePerDungeon && dungeon == null))) ||
            !inventorySynchronization.ForceServerSynchronization() ||
            QuestRewardRevision.Value == ulong.MaxValue ||
            inventorySynchronization.InventoryRevision.Value == ulong.MaxValue)
        {
            reason = "Reward state is unavailable.";
            return false;
        }

        string rollKey = RewardRollKey(record, smallTalkKey, dungeon);
        if (!TryGetRewardRoll(rewards, rollKey, dungeon, out QuestRewardData resolved, out reason))
            return false;

        // From here onward, the existing inventory/progression transaction only
        // sees a concrete, server-selected reward. No draw occurs on clients.
        rewards = resolved;

        CharacterData draft = CloneCharacter(serverCharacter);
        if (draft == null)
        {
            reason = "Could not copy character.";
            return false;
        }
        int oldLevel = draft.level;
        bool xpAtMaxLevel = oldLevel >= database.maxLevel;
        draft.questProgress = next.Copy();

        if (rewards.experience > 0 && draft.level < database.maxLevel &&
            !ExperienceSystem.Add(draft, database, rewards.experience))
        {
            reason = "Experience reward rejected.";
            return false;
        }

        CharacterStats stats = database.CalculateStats(draft);
        if (stats == null)
        {
            reason = "Invalid reward progression.";
            return false;
        }

        InventoryData plan = null;
        bool hasItems = rewards.items != null && rewards.items.Length > 0;
        if (hasItems && !playerInventory.TryPlanQuestRewards(rewards, out plan, out reason))
            return false;

        ulong revision = QuestRewardRevision.Value + 1;

        // Reliable owner RPCs precede/follow the server mutation. Normal saves
        // wait until the owner has both the completion and inventory revision.
        if (IsOwner)
            localRewardPending = true;
        else
            BeginQuestRewardRpc(revision);

        if (hasItems)
        {
            InventoryData previous = playerInventory.ApplyPlannedQuestRewards(plan);
            if (!inventorySynchronization.ForceServerSynchronization())
            {
                playerInventory.ApplyPlannedQuestRewards(previous);
                inventorySynchronization.ForceServerSynchronization();
                if (IsOwner)
                    localRewardPending = false;
                else
                    CancelQuestRewardRpc(revision);
                reason = "Could not synchronize reward inventory.";
                return false;
            }
        }

        serverCharacter.questProgress = draft.questProgress;
        serverCharacter.level = draft.level;
        serverCharacter.experience = draft.experience;
        serverCharacter.availableStatPoints = draft.availableStatPoints;

        if (oldLevel != draft.level)
            playerStats.RefreshProgressionStats(stats);

        Level.Value = draft.level;
        Experience.Value = draft.experience;
        AvailableStatPoints.Value = draft.availableStatPoints;
        RequiredExperience.Value = ExperienceSystem.Required(draft.level, database.maxLevel);

        QuestRewardRevision.Value = revision;
        ulong inventoryRevision = inventorySynchronization.InventoryRevision.Value;

        if (record != null)
        {
            if (IsOwner)
                ApplyQuestRewardCompletion(record, revision, inventoryRevision);
            else
                EndQuestRewardRpc(new FixedString4096Bytes(JsonUtility.ToJson(record)),
                    revision, inventoryRevision);

            Debug.Log("[QuestReward] " + record.questId + " completed for " + OwnerClientId);
        }
        else
        {
            // Mark only AFTER the inventory plan and character mutation succeeded.
            if (dungeon != null)
                dungeon.RecordServerClaim(serverCharacter.characterId, smallTalkKey);

            if (IsOwner)
                ApplySmallTalkRewardCompletion(smallTalkKey, smallTalkLimit, revision, inventoryRevision);
            else
                EndSmallTalkRewardRpc(new FixedString512Bytes(smallTalkKey),
                    smallTalkLimit, revision, inventoryRevision);

            Debug.Log("[SmallTalkReward] " + smallTalkKey + " granted for " + OwnerClientId);
        }

        pendingRandomRewards.Remove(rollKey);
        reason = RewardReceipt(rewards, xpAtMaxLevel);
        return true;
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void BeginQuestRewardRpc(ulong revision)
    {
        if (IsOwner && revision > localRewardRevision)
            localRewardPending = true;
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void CancelQuestRewardRpc(ulong revision)
    {
        if (IsOwner && revision > localRewardRevision)
            localRewardPending = false;
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void EndQuestRewardRpc(FixedString4096Bytes payload, ulong revision, ulong inventoryRevision)
    {
        QuestRecord record = DecodeQuestRecord(payload);
        if (record != null)
            ApplyQuestRewardCompletion(record, revision, inventoryRevision);
    }

    private void ApplyQuestRewardCompletion(QuestRecord record, ulong revision, ulong inventoryRevision)
    {
        if (!IsOwner || revision <= localRewardRevision)
            return;

        ApplyLocalPersonalQuestRecord(record);
        localRewardRevision = revision;
        localRewardInventoryRevision = inventoryRevision;
        localRewardPending = false;
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void EndSmallTalkRewardRpc(FixedString512Bytes key,
        SmallTalkRewardLimit limit, ulong revision, ulong inventoryRevision)
    {
        ApplySmallTalkRewardCompletion(key.ToString(), limit, revision, inventoryRevision);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void SmallTalkDungeonClaimNoticeRpc(FixedString512Bytes key)
    {
        MarkLocalSmallTalkDungeonClaim(key.ToString());
    }

    private void MarkLocalSmallTalkDungeonClaim(string key)
    {
        if (!IsOwner || !SmallTalkTopic.IsValidClaimKey(key))
            return;

        SmallTalkDungeonScope scope = SmallTalkDungeonScope.FindForScene(SceneManager.GetActiveScene());
        if (scope != null && !string.IsNullOrEmpty(localCharacterId))
            scope.RecordLocalClaim(localCharacterId, key);
    }

    private void ApplySmallTalkRewardCompletion(string key, SmallTalkRewardLimit limit,
        ulong revision, ulong inventoryRevision)
    {
        if (!IsOwner || !IsSpawned || revision <= localRewardRevision ||
            !SmallTalkTopic.IsValidClaimKey(key))
            return;

        CharacterData character = GameSession.SelectedCharacter;
        if (character == null || character.characterId != localCharacterId ||
            character.isPermanentlyDead)
            return;

        if (limit == SmallTalkRewardLimit.OncePerCharacter)
        {
            QuestProgressData next = character.questProgress?.Copy() ?? new QuestProgressData();
            if (!next.HasSmallTalkClaim(key) && !next.TryAddSmallTalkClaim(key))
            {
                // Fail closed: never save items without their permanent reward receipt.
                Debug.LogError("[SmallTalkReward] Could not apply permanent receipt.");
                return;
            }
            character.questProgress = next;
        }
        else if (limit == SmallTalkRewardLimit.OncePerDungeon)
        {
            MarkLocalSmallTalkDungeonClaim(key);
        }
        else
            return;

        questProgressDirty = true;
        nextSaveAttempt = 0f;
        nextDungeonSave = 0f;
        localRewardRevision = revision;
        localRewardInventoryRevision = inventoryRevision;
        localRewardPending = false;
    }

}
