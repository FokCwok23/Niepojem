using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class SkillRankRecord
{
    public string skillId;
    public int rank;
    public SkillRankRecord() {}
    public SkillRankRecord(string id, int value) { skillId = id; rank = value; }
}

[Serializable]
public sealed class SkillProgressData
{
    public long revision;
    public List<SkillRankRecord> learned = new List<SkillRankRecord>();
    public List<string> activeSlots = new List<string>();
    public List<string> passiveSlots = new List<string>();

    public SkillProgressData Copy() => JsonUtility.FromJson<SkillProgressData>(JsonUtility.ToJson(this)) ?? new SkillProgressData();

    public int Rank(string id)
    {
        if (string.IsNullOrEmpty(id) || learned == null) return 0;
        foreach (var record in learned)
            if (record != null && record.skillId == id) return record.rank;
        return 0;
    }

    public void SetRank(string id, int rank)
    {
        if (learned == null) learned = new List<SkillRankRecord>();
        foreach (var record in learned)
            if (record != null && record.skillId == id) { record.rank = rank; return; }
        learned.Add(new SkillRankRecord(id, rank));
    }

    // Older versions supported up to eight equipped skills. Preserve every learned rank
    // and only unequip slots 7–8; malformed oversized saves still fail validation.
    public SkillProgressData CopyForSixActiveSlots()
    {
        var copy = Copy();
        if (copy.activeSlots != null && copy.activeSlots.Count > SkillCatalog.ActiveSlotCount &&
            copy.activeSlots.Count <= 8)
            copy.activeSlots = Slots(copy.activeSlots, SkillCatalog.ActiveSlotCount);
        return copy;
    }

    public static List<string> Slots(List<string> source, int count)
    {
        var result = new List<string>(count);
        for (int i = 0; i < count; i++) result.Add(source != null && i < source.Count ? source[i] ?? "" : "");
        return result;
    }
}
