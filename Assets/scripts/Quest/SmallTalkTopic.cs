using System;
using System.Text;
using UnityEngine;

public enum SmallTalkRewardLimit
{
    None = 0,
    OncePerCharacter = 1,
    OncePerDungeon = 2
}

[Serializable]
public class SmallTalkTopic
{
    [Tooltip("Stable, unique ID within this NPC. Do not change after release.")]
    public string topicId;
    [Tooltip("Text of the button shown after pressing Talk.")]
    public string buttonText;
    public QuestOfferDialogueLine[] dialogue = new QuestOfferDialogueLine[0];

    [Header("Optional Reward")]
    public SmallTalkRewardLimit rewardLimit = SmallTalkRewardLimit.None;
    public QuestRewardData rewards = new QuestRewardData();

    public bool HasReward => rewards != null && rewards.HasRewards;

    public bool IsValid()
    {
        if (!IsValidId(topicId) || string.IsNullOrWhiteSpace(buttonText) ||
            !Enum.IsDefined(typeof(SmallTalkRewardLimit), rewardLimit))
            return false;

        // A reward must have an explicit finite limit.
        return !HasReward
            ? (rewards == null || rewards.IsValid())
            : rewardLimit != SmallTalkRewardLimit.None && rewards.IsValid();
    }

    public static bool IsValidId(string id)
    {
        return !string.IsNullOrWhiteSpace(id) && id == id.Trim() &&
            Encoding.UTF8.GetByteCount(id) <= 125;
    }

    // Length prefix makes the composite identity unambiguous, even if IDs contain ':'.
    public static string ClaimKey(string npcId, string topicId)
    {
        return npcId.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + ":" + npcId + topicId;
    }

    public static bool IsValidClaimKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) > 254)
            return false;

        int separator = key.IndexOf(':');
        if (separator <= 0 ||
            !int.TryParse(key.Substring(0, separator), out int length) ||
            length <= 0 || length >= key.Length - separator - 1)
            return false;

        string npc = key.Substring(separator + 1, length);
        string topic = key.Substring(separator + 1 + length);
        return IsValidId(npc) && IsValidId(topic) && ClaimKey(npc, topic) == key;
    }
}
