using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using System;

// Requests carry only a scene NPC ID and an action. All quest state is server-owned.
public partial class PlayerCharacter
{
    public event Action<bool, string> QuestInteractionResult;
    public event Action<int, bool, string> QuestConversationResult;
    private double nextQuestInteractionTime;

    public QuestViewer GetLocalQuestViewer()
    {
        if (!IsOwner || !IsSpawned || playerStats == null ||
            !playerStats.IsInitialized.Value || !playerStats.IsAlive)
            return null;

        QuestProgressData personal = GetLocalPersonalQuestProgress();
        QuestProgressData hub = GetLocalHubQuestProgress();
        if (personal == null || hub == null)
            return null;

        return new QuestViewer(CharacterId.Value.ToString(), Level.Value,
            DestinyId.Value.ToString(), personal, hub);
    }

    public void RequestQuestNpc(QuestNpc npc, QuestNpcAction action, string questId = "",
        int objectiveIndex = -1, int requestId = 0)
    {
        if (!IsOwner || !IsSpawned || npc == null || !npc.IsConfigured ||
            System.Text.Encoding.UTF8.GetByteCount(questId ?? "") > 125)
            return;

        RequestQuestNpcRpc(new FixedString128Bytes(npc.npcId), action,
            new FixedString128Bytes(questId ?? ""), objectiveIndex, requestId);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestQuestNpcRpc(FixedString128Bytes npcId, QuestNpcAction action,
        FixedString128Bytes questId, int objectiveIndex, int requestId, RpcParams rpc = default)
    {
        if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId)
            return;

        if (!CanChangeQuestsServer)
        {
            SendQuestInteractionResult(requestId, false, "Player is unavailable.");
            return;
        }

        double now = Time.realtimeSinceStartupAsDouble;
        if (now < nextQuestInteractionTime)
        {
            SendQuestInteractionResult(requestId, false, "Please wait a moment.");
            return;
        }
        nextQuestInteractionTime = now + 0.2;

        QuestNpc resolved = null;
        foreach (QuestNpc npc in FindObjectsByType<QuestNpc>(FindObjectsSortMode.None))
        {
            if (npc.gameObject.scene != SafeLocationTravel.SceneForPlayer(this) ||
                npc.npcId != npcId.ToString())
                continue;

            if (resolved != null)
            {
                SendQuestInteractionResult(requestId, false, "Duplicate NPC ID in this scene.");
                return;
            }
            resolved = npc;
        }

        QuestManager manager = QuestManager.Instance;
        if (resolved == null || manager == null || !resolved.IsInRange(transform) ||
            !manager.TryGetServerViewer(this, out QuestViewer viewer) || !resolved.CanSee(viewer))
        {
            SendQuestInteractionResult(requestId, false, "NPC is unavailable or too far away.");
            return;
        }

        bool success = false;
        string reason = "Invalid NPC action.";

        if (action == QuestNpcAction.Talk)
        {
            // Ordinary conversation never advances quests.
            success = resolved.IsNormalNpc;
            reason = success ? "" : "This object has no conversation topics.";
        }
        else if (action == QuestNpcAction.ClaimSmallTalk)
        {
            // Here the ID is a small-talk topic ID, not a quest ID.
            if (resolved.IsNormalNpc)
                success = TryClaimSmallTalk(resolved, questId.ToString(), out reason);
            SendQuestInteractionResult(requestId, success, reason);
            return;
        }
        else
        {
            QuestData quest = manager.Database.GetQuest(questId.ToString());
            if (quest == null)
            {
                SendQuestInteractionResult(requestId, false, "Unknown quest.");
                return;
            }

            if (action == QuestNpcAction.Accept && resolved.CanOffer(quest))
                success = manager.TryAcceptQuest(this, quest.questId, out reason);
            else if (action == QuestNpcAction.Complete && resolved.CanTurnIn(quest))
                success = manager.TryCompleteQuest(this, quest.questId, out reason);
            else if (action == QuestNpcAction.FinishObjective &&
                resolved.SupportsObjective(QuestObjectiveType.TalkToNPC))
                success = manager.TryFinishDialogueObjective(this, quest.questId,
                    objectiveIndex, resolved.npcId, out reason);
            else if (action == QuestNpcAction.DeliverItem && resolved.SupportsQuest(quest))
                success = manager.TryDeliverObjective(this, quest.questId,
                    objectiveIndex, resolved.npcId, out reason);
            else if (action == QuestNpcAction.InteractObjective || action == QuestNpcAction.RescueObjective)
                success = manager.TryFinishWorldObjective(this, quest.questId, objectiveIndex, resolved,
                    action == QuestNpcAction.InteractObjective ? QuestObjectiveType.Interact : QuestObjectiveType.RescueNPC,
                    out reason);
        }

        SendQuestInteractionResult(requestId, success,
            success && string.IsNullOrEmpty(reason) ? "Done." : reason);
    }

    private void SendQuestInteractionResult(int requestId, bool success, string reason)
    {
        if (IsOwner)
            RaiseQuestInteractionResult(requestId, success, reason);
        else
            QuestInteractionResultRpc(requestId, success, SafeQuestMessage(reason));
    }

    private static FixedString4096Bytes SafeQuestMessage(string reason)
    {
        string message = reason ?? "";
        if (System.Text.Encoding.UTF8.GetByteCount(message) > 4093)
            message = "Quest interaction failed.";
        return new FixedString4096Bytes(message);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void QuestInteractionResultRpc(int requestId, bool success, FixedString4096Bytes reason)
    {
        RaiseQuestInteractionResult(requestId, success, reason.ToString());
    }

    private void RaiseQuestInteractionResult(int requestId, bool success, string reason)
    {
        QuestInteractionResult?.Invoke(success, reason);
        QuestConversationResult?.Invoke(requestId, success, reason);
    }
}
