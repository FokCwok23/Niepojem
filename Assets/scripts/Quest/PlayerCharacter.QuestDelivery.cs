using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public partial class PlayerCharacter
{
    // Uses the same owner save fence as quest rewards. No item or amount is supplied by the client.
    internal bool CommitQuestDelivery(QuestProgressData next, QuestRecord record,
        QuestObjectiveData objective, int amount, bool hub, Func<bool> persistHub, out string reason)
    {
        reason = null;
        if (!CanChangeQuestsServer || next == null || record == null || objective == null ||
            objective.objectiveType != QuestObjectiveType.DeliverItem ||
            !record.IsStructurallyValid() || !QuestProgressData.IsStructurallyValid(next) ||
            amount <= 0 || (hub != (persistHub != null)) ||
            inventorySynchronization == null || playerInventory == null ||
            !inventorySynchronization.ForceServerSynchronization() ||
            QuestRewardRevision.Value == ulong.MaxValue ||
            // Leave room for BOTH the inventory update and potential rollback.
            inventorySynchronization.InventoryRevision.Value >= ulong.MaxValue - 1)
        {
            reason = "Delivery state is unavailable.";
            return false;
        }

        if (!playerInventory.TryPlanQuestDelivery(objective.TargetId, objective.deliveryItem,
            amount, out InventoryData plan, out reason))
            return false;

        ulong revision = QuestRewardRevision.Value + 1;
        if (IsOwner)
            localRewardPending = true;
        else
            BeginQuestRewardRpc(revision);

        InventoryData previous = playerInventory.ApplyPlannedQuestRewards(plan);
        bool synchronized = inventorySynchronization.ForceServerSynchronization();
        bool persisted = synchronized && (!hub || persistHub());
        if (!persisted)
        {
            playerInventory.ApplyPlannedQuestRewards(previous);
            if (!inventorySynchronization.ForceServerSynchronization())
                Debug.LogError("[QuestDelivery] Inventory rollback could not be synchronized.", this);

            if (IsOwner)
                localRewardPending = false;
            else
                CancelQuestRewardRpc(revision);
            reason = synchronized ? "HUB quest save failed." : "Could not synchronize delivery inventory.";
            return false;
        }

        if (!hub)
            serverCharacter.questProgress = next.Copy();

        QuestRewardRevision.Value = revision;
        ulong inventoryRevision = inventorySynchronization.InventoryRevision.Value;
        if (hub)
        {
            if (IsOwner)
                ApplyHubQuestDeliveryCompletion(record, revision, inventoryRevision);
            else
                EndHubQuestDeliveryRpc(new FixedString4096Bytes(JsonUtility.ToJson(record)),
                    revision, inventoryRevision);
        }
        else
        {
            if (IsOwner)
                ApplyQuestRewardCompletion(record, revision, inventoryRevision);
            else
                EndQuestRewardRpc(new FixedString4096Bytes(JsonUtility.ToJson(record)),
                    revision, inventoryRevision);
        }

        string itemName = objective.deliveryItem != null ? objective.deliveryItem.itemName : objective.TargetId;
        reason = "Delivered: " + amount + " × " + itemName;
        Debug.Log("[QuestDelivery] " + record.questId + " — " + reason, this);
        return true;
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void EndHubQuestDeliveryRpc(FixedString4096Bytes payload, ulong revision, ulong inventoryRevision)
    {
        QuestRecord record = DecodeQuestRecord(payload);
        if (record != null)
            ApplyHubQuestDeliveryCompletion(record, revision, inventoryRevision);
    }

    private void ApplyHubQuestDeliveryCompletion(QuestRecord record, ulong revision, ulong inventoryRevision)
    {
        if (!IsOwner || !IsSpawned || revision <= localRewardRevision)
            return;

        ApplyHubQuestRecord(record);
        // Shared progress is persisted by the host; the contributing character
        // still needs to save its reduced inventory after synchronization.
        questProgressDirty = true;
        nextSaveAttempt = 0f;
        nextDungeonSave = 0f;
        localRewardRevision = revision;
        localRewardInventoryRevision = inventoryRevision;
        localRewardPending = false;
    }
}
