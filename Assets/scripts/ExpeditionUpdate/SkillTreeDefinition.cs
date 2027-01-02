using System;
using UnityEngine;

[Serializable]
public sealed class SkillPrerequisite
{
    public SkillDefinition skill;
    [Min(1)] public int minimumRank = 1;
}

[Serializable]
public sealed class SkillTreeNode
{
    public SkillDefinition skill;
    public SkillPrerequisite[] prerequisites = Array.Empty<SkillPrerequisite>();
    [Tooltip("If disabled, the UI automatically lays out nodes in rows.")]
    public bool customPosition;
    [Range(0, 3)] public int column;
    [Range(0, 3)] public int row;
}

[CreateAssetMenu(menuName = "Skills/Tree Definition", fileName = "SkillTree")]
public sealed class SkillTreeDefinition : ScriptableObject
{
    public string treeId;
    public string displayName;
    [Tooltip("Set ONE rune OR ONE rune combination. Never both.")]
    public RuneData rune;
    public RuneCombinationData runeCombination;
    public SkillTreeNode[] nodes = Array.Empty<SkillTreeNode>();

    public bool IsClass => runeCombination != null;
    public string Label => !string.IsNullOrWhiteSpace(displayName) ? displayName :
        IsClass ? runeCombination.className : rune != null ? rune.runeName : treeId;

    public bool AppliesTo(string runeA, string runeB)
    {
        if (rune != null && runeCombination == null) return rune.runeId == runeA || rune.runeId == runeB;
        if (rune == null && runeCombination != null) return runeCombination.Matches(runeA, runeB);
        return false;
    }
    public bool Met(SkillTreeNode node, SkillProgressData progress)
    {
        if (node == null) return false;
        if (node.prerequisites != null)
            foreach (var req in node.prerequisites)
                if (req == null || req.skill == null || progress.Rank(req.skill.skillId) < req.minimumRank)
                    return false;
        return true;
    }
}
