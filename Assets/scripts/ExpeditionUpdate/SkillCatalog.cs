using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

[CreateAssetMenu(menuName = "Skills/Catalog", fileName = "SkillCatalog")]
public sealed class SkillCatalog : ScriptableObject
{
    public const int ActiveSlotCount = 6;
    [Range(1, 8)] public int passiveSlots = 3;
    [Range(0, 10)] public int startingPoints = 0;
    [Range(0, 10)] public int pointsPerLevel = 1;
    public bool allowResetInSafeScenes = true;
    public SkillTreeDefinition[] trees = Array.Empty<SkillTreeDefinition>();

    public int ActiveSlots => ActiveSlotCount;
    public int PassiveSlots => Mathf.Clamp(passiveSlots, 1, 8);
    public int Budget(int level) => (int)Math.Min(100000L, Math.Max(0, startingPoints) + (long)Math.Max(0, level - 1) * Math.Max(0, pointsPerLevel));

    public List<SkillTreeDefinition> ForCharacter(string runeA, string runeB)
    {
        var result = new List<SkillTreeDefinition>();
        if (trees != null) foreach (var t in trees)
            if (t != null && t.AppliesTo(runeA, runeB)) result.Add(t);
        return result;
    }

    public bool TryNode(string id, string runeA, string runeB, out SkillTreeDefinition tree, out SkillTreeNode node)
    {
        tree = null; node = null;
        if (string.IsNullOrEmpty(id)) return false;
        foreach (var t in ForCharacter(runeA, runeB))
            if (t.nodes != null) foreach (var n in t.nodes)
                if (n != null && n.skill != null && n.skill.skillId == id)
                {
                    if (node != null) { tree = null; node = null; return false; }
                    tree = t; node = n;
                }
        return node != null;
    }

    public int Spent(SkillProgressData p, string a, string b)
    {
        long cost = 0;
        if (p?.learned != null) foreach (var rr in p.learned)
            if (rr != null && TryNode(rr.skillId, a, b, out _, out var n))
                for (int rank = 1; rank <= Mathf.Min(rr.rank, n.skill.MaxRank); rank++)
                    cost += Math.Max(1, n.skill.BaseTier(rank)?.pointCost ?? 1);
        return (int)Math.Min(cost, int.MaxValue);
    }

    public bool ValidateProgress(SkillProgressData p, string a, string b, int level, out string error)
    {
        error = "";
        if (p == null) { error = "Missing skill progress."; return false; }
        if (p.learned == null) p.learned = new List<SkillRankRecord>();
        if (p.activeSlots == null) p.activeSlots = new List<string>();
        if (p.passiveSlots == null) p.passiveSlots = new List<string>();
        if (p.revision < 0 || p.revision >= long.MaxValue - 1 || p.learned.Count > 64 || p.activeSlots.Count > ActiveSlotCount || p.passiveSlots.Count > 8)
        { error = "Skill save exceeds supported size."; return false; }

        var ids = new HashSet<string>();
        foreach (var rr in p.learned)
        {
            if (rr == null || !ValidId(rr.skillId) || !ids.Add(rr.skillId) ||
                !TryNode(rr.skillId, a, b, out var t, out var n) ||
                rr.rank < 1 || rr.rank > n.skill.MaxRank || !t.Met(n, p))
            { error = "Invalid or unavailable skill rank. Saved data preserved."; return false; }
            for (int rank = 1; rank <= rr.rank; rank++)
            {
                var tier = n.skill.BaseTier(rank);
                if (tier == null || tier.pointCost < 1 || tier.requiredLevel < 1 || level < tier.requiredLevel)
                { error = "Skill rank does not meet progression requirements."; return false; }
            }
        }
        if (Spent(p, a, b) > Budget(level)) { error = "Skill points exceed character budget."; return false; }
        var equipped = new HashSet<string>();
        if (!ValidateSlots(p.activeSlots, ActiveSlots, true, p, a, b, equipped) ||
            !ValidateSlots(p.passiveSlots, PassiveSlots, false, p, a, b, equipped))
        { error = "Invalid equipped skill. Saved data preserved."; return false; }
        return true;
    }

    private bool ValidateSlots(List<string> slots, int count, bool active, SkillProgressData p, string a, string b, HashSet<string> equipped)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            var id = slots[i];
            if (string.IsNullOrEmpty(id)) continue;
            if (i >= count || p.Rank(id) < 1 || !equipped.Add(id) ||
                !TryNode(id, a, b, out _, out var n) || (n.skill.kind == SkillKind.Active) != active) return false;
        }
        return true;
    }

    public static bool ValidId(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 40) return false;
        foreach (char c in id)
            if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') &&
                !(c >= '0' && c <= '9') && c != '_' && c != '-') return false;
        return true;
    }

    public List<string> ValidateCatalog()
    {
        var errors = new List<string>();
        var treeIds = new HashSet<string>();
        var owners = new HashSet<string>();
        var skills = new Dictionary<string, SkillTreeNode>();
        if (trees == null) return errors;
        foreach (var t in trees)
        {
            if (t == null) { errors.Add("Null tree."); continue; }
            if (!ValidId(t.treeId) || !treeIds.Add(t.treeId)) errors.Add(t.name + ": invalid/duplicate tree ID.");
            string owner = "";
            if (t.rune != null && t.runeCombination == null && !string.IsNullOrWhiteSpace(t.rune.runeId))
                owner = "R:" + t.rune.runeId;
            else if (t.rune == null && t.runeCombination != null && t.runeCombination.IsValid())
            {
                var a = t.runeCombination.firstRune.runeId; var b = t.runeCombination.secondRune.runeId;
                owner = string.CompareOrdinal(a, b) < 0 ? "C:" + a + "/" + b : "C:" + b + "/" + a;
            }
            if (owner == "" || !owners.Add(owner)) errors.Add(t.name + ": invalid or duplicate rune/class binding.");
            if (t.nodes == null) continue;
            if (t.nodes.Length > 16) errors.Add(t.name + ": max 16 nodes in this UI.");
            var positions = new HashSet<int>();
            for (int i = 0; i < t.nodes.Length; i++)
            {
                var n = t.nodes[i]; var s = n?.skill;
                if (s == null) { errors.Add(t.name + ": empty node " + i); continue; }
                int position = n.customPosition ? Mathf.Clamp(n.row,0,3)*4 + Mathf.Clamp(n.column,0,3) : i;
                if (!positions.Add(position)) errors.Add(t.name + ": overlapping node positions.");
                if (!ValidId(s.skillId) || skills.ContainsKey(s.skillId)) { errors.Add(s.name + ": invalid or duplicate skill ID."); continue; }
                skills.Add(s.skillId, n);
                if (!(s.MaxRank == 3 || s.MaxRank == 5 || (s.kind != SkillKind.Active && s.MaxRank == 1)))
                    errors.Add(s.name + ": active needs 3/5 tiers; passive/aura 1/3/5.");
                for (int rank = 1; rank <= s.MaxRank; rank++)
                {
                    var bt = s.BaseTier(rank);
                    if (bt == null || bt.requiredLevel < 1 || bt.pointCost < 1) errors.Add(s.name + ": invalid base rank " + rank);
                    ValidateTier(s, bt, errors);
                }
                var races = new HashSet<string>();
                if (s.raceVariants != null) foreach (var v in s.raceVariants)
                {
                    if (v == null || v.race == null || string.IsNullOrWhiteSpace(v.race.raceId) || !races.Add(v.race.raceId))
                    { errors.Add(s.name + ": invalid/duplicate race."); continue; }
                    if (v.tiers != null && v.tiers.Length != 0 && v.tiers.Length != s.MaxRank)
                        errors.Add(s.name + ": race override must have one tier per base rank.");
                    if (v.tiers != null) foreach (var tier in v.tiers) if (tier != null) ValidateTier(s, tier, errors);
                }
            }
        }
        foreach (var pair in skills)
        {
            var n = pair.Value;
            if (n.prerequisites == null) continue;
            foreach (var req in n.prerequisites)
                if (req == null || req.skill == null || !skills.ContainsKey(req.skill.skillId) ||
                    req.skill.skillId == pair.Key || req.minimumRank < 1 || req.minimumRank > req.skill.MaxRank)
                    errors.Add(pair.Key + ": invalid prerequisite.");
        }
        var done = new HashSet<string>();
        foreach (var id in skills.Keys)
            if (Cycle(id, skills, new HashSet<string>(), done)) { errors.Add("Prerequisite cycle at " + id); break; }
        return errors;
    }

    private static void ValidateTier(SkillDefinition skill, SkillTierDefinition t, List<string> errors)
    {
        if (t == null) return;
        if (!Finite(t.cooldown) || t.cooldown < 0 || !Finite(t.range) || t.range <= 0 ||
            !Finite(t.radius) || t.radius <= 0 || t.maxTargets < 1 || t.maxTargets > 32 ||
            t.manaCost < 0 || !Finite(t.reserveManaPercent) || t.reserveManaPercent < 0 ||
            t.reserveManaPercent > 95 || !Finite(t.auraRadius) || t.auraRadius < 0)
            errors.Add(skill.name + ": invalid runtime tier values.");
        if (skill.kind == SkillKind.Active)
        {
            if (t.effects == null || t.effects.Length == 0)
                errors.Add(skill.name + ": active tier has no effect.");
            else foreach (var e in t.effects)
                if (e == null || e.effect == null || !Finite(e.value) || e.value < 0) errors.Add(skill.name + ": invalid effect entry.");
        }
        if (t.modifiers != null) foreach (var m in t.modifiers)
            if (m == null || !Finite(m.amount)) errors.Add(skill.name + ": invalid modifier.");
    }

    private static bool Cycle(string id, Dictionary<string,SkillTreeNode> nodes, HashSet<string> path, HashSet<string> done)
    {
        if (done.Contains(id)) return false;
        if (!path.Add(id)) return true;
        if (nodes.TryGetValue(id, out var n) && n.prerequisites != null)
            foreach (var r in n.prerequisites)
                if (r?.skill != null && nodes.ContainsKey(r.skill.skillId) && Cycle(r.skill.skillId, nodes, path, done)) return true;
        path.Remove(id); done.Add(id); return false;
    }

    public static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
}
