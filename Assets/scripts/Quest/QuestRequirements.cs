using System;
using System.Collections.Generic;

// Runtime view. QuestManager will create these views from server-owned state.
// Do not construct them from unchecked client RPC arguments.
public sealed class QuestParticipant
{
    public string CharacterId { get; }
    public int Level { get; }
    public string DestinyId { get; }

    private readonly Func<QuestData, QuestStatus> personalStatus;

    public bool IsValid =>
        !string.IsNullOrWhiteSpace(CharacterId) &&
        Level >= 1 && personalStatus != null;

    public QuestParticipant(
        string characterId, int level, string destinyId,
        Func<QuestData, QuestStatus> personalStatus)
    {
        CharacterId = characterId;
        Level = level;
        DestinyId = destinyId ?? string.Empty;
        this.personalStatus = personalStatus;
    }

    public QuestStatus GetPersonalStatus(QuestData quest)
    {
        return personalStatus(quest);
    }
}

// Pure eligibility checks. No spawning, rewards, RPCs or saving here.
// HUB status is always read via the host's shared progress provider.
public static class QuestRequirements
{
    public static bool CanAccept(
        QuestData quest,
        QuestParticipant player,
        Func<QuestData, QuestStatus> hubStatus,
        out string reason)
    {
        if (!ValidateInput(quest, out reason))
            return false;

        if (player == null || !player.IsValid)
        {
            reason = "Player progress is unavailable.";
            return false;
        }

        if (!PreconditionsMet(quest, player, hubStatus, out reason))
            return false;

        if (!TryReadStatus(quest, player, hubStatus, out QuestStatus status))
        {
            reason = "Quest progress is unavailable.";
            return false;
        }

        if (status == QuestStatus.NotStarted ||
            (quest.IsRepeatable && status == QuestStatus.Completed))
        {
            reason = null;
            return true;
        }

        reason = "Quest is already accepted or completed.";
        return false;
    }

    // MainStory: entire expedition.
    // Destiny: only participants with the quest's Destiny.
    // Hub: shared host progress.
    // Board: at least one eligible participant, others do not block.
    // Supply the complete, server-validated party; never a subset of your choice.
    public static bool CanGenerateContent(
        QuestData quest,
        IReadOnlyList<QuestParticipant> party,
        Func<QuestData, QuestStatus> hubStatus,
        QuestContentGate gate,
        out string reason)
    {
        if (!ValidateInput(quest, out reason))
            return false;

        if (!Enum.IsDefined(typeof(QuestContentGate), gate))
        {
            reason = "Invalid content gate.";
            return false;
        }

        if (party == null || party.Count == 0)
        {
            reason = "Expedition has no participants.";
            return false;
        }

        // Unknown participants must not silently bypass a party restriction.
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (QuestParticipant player in party)
        {
            if (player == null || !player.IsValid ||
                !ids.Add(player.CharacterId))
            {
                reason = "Expedition progress is incomplete or duplicated.";
                return false;
            }
        }

        if (quest.IsSharedHubQuest)
        {
            if (!PreconditionsMet(quest, party[0], hubStatus, out reason))
                return false;

            if (!TryReadStatus(quest, party[0], hubStatus, out QuestStatus status))
            {
                reason = "HUB progress is unavailable.";
                return false;
            }

            if (NeedsContent(quest, status, gate))
            {
                reason = null;
                return true;
            }

            reason = "Shared HUB quest is not at the required stage.";
            return false;
        }

        bool anyNeedsContent = false;

        foreach (QuestParticipant player in party)
        {
            if (quest.questType == QuestType.Destiny &&
                player.DestinyId != quest.requiredDestiny.destinyId)
                continue;

            bool personalBoardQuest = quest.questType == QuestType.Board;

            if (!PreconditionsMet(quest, player, hubStatus, out string playerReason))
            {
                if (personalBoardQuest)
                    continue;

                reason = player.CharacterId + ": " + playerReason;
                return false;
            }

            if (!TryReadStatus(quest, player, hubStatus, out QuestStatus status))
            {
                reason = "Quest progress is unavailable: " + player.CharacterId;
                return false;
            }

            if (gate == QuestContentGate.Active &&
                status == QuestStatus.NotStarted)
            {
                if (personalBoardQuest)
                    continue;

                reason = player.CharacterId + ": quest has not been accepted.";
                return false;
            }

            if (NeedsContent(quest, status, gate))
                anyNeedsContent = true;
        }

        if (!anyNeedsContent)
        {
            reason = "No eligible participant needs this quest content.";
            return false;
        }

        reason = null;
        return true;
    }

    // Dedicated story-map access: every individual must be eligible.
    // Already-completed players may accompany teammates who still need the quest.
    public static bool CanAccessStoryMap(QuestData quest, QuestParticipant player,
        Func<QuestData, QuestStatus> hubStatus, QuestContentGate gate, out string reason)
    {
        if (!ValidateInput(quest, out reason)) return false;
        if (player == null || !player.IsValid ||
            !Enum.IsDefined(typeof(QuestContentGate), gate))
        {
            reason = "Invalid player or map gate.";
            return false;
        }

        if (!PreconditionsMet(quest, player, hubStatus, out reason)) return false;
        if (!TryReadStatus(quest, player, hubStatus, out QuestStatus status))
        {
            reason = "Quest progress unavailable.";
            return false;
        }
        if (gate == QuestContentGate.Active && status == QuestStatus.NotStarted)
        {
            reason = "Required quest has not been accepted.";
            return false;
        }

        reason = null;
        return true;
    }

    private static bool ValidateInput(QuestData quest, out string reason)
    {
        if (quest == null)
        {
            reason = "Missing quest definition.";
            return false;
        }

        return quest.IsValid(out reason);
    }

    private static bool PreconditionsMet(
        QuestData quest,
        QuestParticipant player,
        Func<QuestData, QuestStatus> hubStatus,
        out string reason)
    {
        if (player.Level < quest.minimumLevel)
        {
            reason = "Requires level " + quest.minimumLevel + ".";
            return false;
        }

        if (quest.questType == QuestType.Destiny &&
            player.DestinyId != quest.requiredDestiny.destinyId)
        {
            reason = "Requires a different Destiny.";
            return false;
        }

        if (quest.prerequisiteQuests != null)
        {
            foreach (QuestData prerequisite in quest.prerequisiteQuests)
            {
                if (!TryReadStatus(prerequisite, player, hubStatus, out QuestStatus status) ||
                    status != QuestStatus.Completed)
                {
                    reason = "Requires completed quest: " + prerequisite.questId;
                    return false;
                }
            }
        }

        reason = null;
        return true;
    }

    private static bool TryReadStatus(
        QuestData quest, QuestParticipant player,
        Func<QuestData, QuestStatus> hubStatus,
        out QuestStatus status)
    {
        status = QuestStatus.NotStarted;

        if (quest.IsSharedHubQuest)
        {
            if (hubStatus == null)
                return false;

            status = hubStatus(quest);
        }
        else
        {
            if (player == null || !player.IsValid)
                return false;

            status = player.GetPersonalStatus(quest);
        }

        return Enum.IsDefined(typeof(QuestStatus), status);
    }

    private static bool NeedsContent(
        QuestData quest, QuestStatus status, QuestContentGate gate)
    {
        if (gate == QuestContentGate.Active)
            return status == QuestStatus.Active;

        return status == QuestStatus.NotStarted ||
            status == QuestStatus.Active ||
            status == QuestStatus.ReadyToTurnIn ||
            (quest.IsRepeatable && status == QuestStatus.Completed);
    }
}
