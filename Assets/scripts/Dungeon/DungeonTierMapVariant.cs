using System;
using UnityEngine;

// A geometry/content-only profile. The logical base profile still owns the
// HUB entry balance, clear counts, tier rules, encounter and next-map pools.
[Serializable]
public class DungeonTierMapVariant
{
    [Tooltip("The regular map profile registered in the station and RoomManager.")]
    public QuestDungeonProfile baseProfile;
    public DungeonTier tier = DungeonTier.T2;
    [Tooltip("Separate profile asset containing this tier's room/corridor prefabs and settings. Do not register it as a playable map.")]
    public QuestDungeonProfile mapVariant;
}
