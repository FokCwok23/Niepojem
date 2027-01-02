#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using Unity.Netcode;

public static class SkillFoundationSetup
{
    const string Root = "Assets/Skills";
    const string CatalogPath = Root + "/SkillCatalog.asset";

    [MenuItem("Tools/Skills/1 Create Empty Catalog and Trees")]
    private static void CreateTrees()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var db = Selection.activeObject as CharacterDatabase;
        if (db == null)
        {
            Debug.LogError("[Skills] Select your existing CharacterDatabase asset in Project first.");
            return;
        }
        var runes = db.runes ?? Array.Empty<RuneData>();
        var combinations = db.runeCombinations ?? Array.Empty<RuneCombinationData>();
        var runeIds = new HashSet<string>();
        var classIds = new HashSet<string>();
        foreach (var rune in runes)
            if (rune == null || string.IsNullOrWhiteSpace(rune.runeId) || !runeIds.Add(rune.runeId))
            { Debug.LogError("[Skills] Null or duplicate rune ID in CharacterDatabase."); return; }
        foreach (var pair in combinations)
            if (pair == null || !pair.IsValid() || !runeIds.Contains(pair.firstRune.runeId) ||
                !runeIds.Contains(pair.secondRune.runeId) || !classIds.Add(PairKey(pair)))
            { Debug.LogError("[Skills] Invalid or duplicate rune combination in CharacterDatabase."); return; }
        EnsureFolder("Assets", "Skills");
        EnsureFolder(Root, "Trees");
        EnsureFolder(Root, "Definitions");
        EnsureFolder(Root, "Effects");
        EnsureFolder(Root, "Statuses");
        EnsureFolder(Root, "Summons");
        EnsureBalance();
        ProgressionCanvasGenerator.Ensure();

        var catalog = AssetDatabase.LoadAssetAtPath<SkillCatalog>(CatalogPath);
        if (catalog == null)
        {
            if (AssetDatabase.LoadMainAssetAtPath(CatalogPath) != null)
            { Debug.LogError("[Skills] Catalog path occupied."); return; }
            catalog = ScriptableObject.CreateInstance<SkillCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }
        var trees = new List<SkillTreeDefinition>(catalog.trees ?? Array.Empty<SkillTreeDefinition>());
        try
        {
            Undo.RecordObject(catalog, "Update skill catalog");
            foreach (var rune in runes)
                AddTree(trees, rune, null);
            foreach (var pair in combinations)
                AddTree(trees, null, pair);
            catalog.trees = trees.ToArray();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Selection.activeObject = catalog;
            EditorGUIUtility.PingObject(catalog);
            Debug.Log("[Skills] " + trees.Count + " trees in catalog. Existing nodes preserved; no skills or effects generated.", catalog);
            Validate(catalog);
        }
        catch (Exception ex) { Debug.LogException(ex); }
    }

    private static string PairKey(RuneCombinationData c)
    {
        var ids = new[] { c.firstRune.runeId, c.secondRune.runeId };
        Array.Sort(ids, StringComparer.Ordinal);
        return ids[0].Length + ":" + ids[0] + ids[1];
    }

    private static string StableId(string prefix, string raw)
    {
        var safe = new string(raw.Select(c =>
            c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-' ? c : '_').ToArray());
        if (safe.Length > 20) safe = safe.Substring(0,20);
        using (var sha = SHA256.Create())
        {
            var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(raw))).Replace("-", "").Substring(0,12).ToLowerInvariant();
            return prefix + "_" + safe + "_" + hash;
        }
    }

    private static void AddTree(List<SkillTreeDefinition> trees, RuneData rune, RuneCombinationData pair)
    {
        bool Match(SkillTreeDefinition t) => t != null && (rune != null ?
            t.rune != null && t.rune.runeId == rune.runeId && t.runeCombination == null :
            t.rune == null && t.runeCombination != null && t.runeCombination.IsValid() &&
            PairKey(t.runeCombination) == PairKey(pair));
        if (trees.Any(Match)) return;
        string id = rune != null ? StableId("rune", rune.runeId) : StableId("class", PairKey(pair));
        string path = Root + "/Trees/" + id + ".asset";
        var tree = AssetDatabase.LoadAssetAtPath<SkillTreeDefinition>(path);
        if (tree != null && !Match(tree)) throw new InvalidOperationException("Tree path used by another owner: " + path);
        if (tree == null)
        {
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) throw new InvalidOperationException("Occupied: " + path);
            tree = ScriptableObject.CreateInstance<SkillTreeDefinition>();
            tree.treeId = id;
            tree.rune = rune;
            tree.runeCombination = pair;
            tree.displayName = rune != null ? rune.runeName : pair.className;
            AssetDatabase.CreateAsset(tree, path);
        }
        trees.Add(tree);
    }

    const string BalancePath=Root+"/CombatBalanceProfile.asset";
    static CombatBalanceProfile EnsureBalance()
    {
        var balance=AssetDatabase.LoadAssetAtPath<CombatBalanceProfile>(BalancePath);
        if(balance==null)
        {
            if(AssetDatabase.LoadMainAssetAtPath(BalancePath)!=null)throw new InvalidOperationException("Balance path occupied.");
            balance=ScriptableObject.CreateInstance<CombatBalanceProfile>();
            AssetDatabase.CreateAsset(balance,BalancePath);
            AssetDatabase.SaveAssets();
        }
        return balance;
    }
    private static void EnsureFolder(string parent, string folder)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + folder)) AssetDatabase.CreateFolder(parent, folder);
    }

    [MenuItem("Tools/Skills/2 Setup Selected Player Prefab")]
    private static void SetupPlayer()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var selected = Selection.activeObject as GameObject;
        var path = selected == null ? "" : AssetDatabase.GetAssetPath(selected);
        var catalog = AssetDatabase.LoadAssetAtPath<SkillCatalog>(CatalogPath);
        if (catalog == null || !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
        { Debug.LogError("[Skills] Create catalog first and select the Player prefab asset in Project."); return; }
        GameObject root = null;
        try
        {
            root = PrefabUtility.LoadPrefabContents(path);
            var combat = root.GetComponent<PlayerCombat2D>();
            if (root.GetComponent<NetworkObject>() == null || root.GetComponent<PlayerCharacter>() == null ||
                root.GetComponent<PlayerStats>() == null || root.GetComponent<InventoryTransitionLock>() == null ||
                root.GetComponent<PlayerEquipment>() == null || combat == null)
            { Debug.LogError("[Skills] Wrong prefab or missing player/combat components."); return; }
            var book = root.GetComponent<PlayerSkillBook>();
            bool added = book == null;
            if (added) book = root.AddComponent<PlayerSkillBook>();
            var so = new SerializedObject(book);
            var cat = so.FindProperty("catalog");
            if (cat.objectReferenceValue == null) cat.objectReferenceValue = catalog;
            if (added)
            {
                var old = new SerializedObject(combat);
                so.FindProperty("targetLayers").intValue = old.FindProperty("targetLayers").intValue;
                int terrain = old.FindProperty("terrainLayers").intValue;
                if (terrain == 0)
                {
                    int ground = LayerMask.NameToLayer("Ground");
                    if (ground >= 0) terrain = 1 << ground;
                }
                so.FindProperty("terrainLayers").intValue = terrain;
            }
            var canvas=so.FindProperty("canvasPrefab");
            if(canvas.objectReferenceValue==null)canvas.objectReferenceValue=ProgressionCanvasGenerator.Ensure();
            so.ApplyModifiedPropertiesWithoutUndo();
            var statSO=new SerializedObject(root.GetComponent<PlayerStats>());
            var balance=statSO.FindProperty("balance");
            if(balance.objectReferenceValue==null)balance.objectReferenceValue=EnsureBalance();
            statSO.ApplyModifiedPropertiesWithoutUndo();
            // The new ~10 stamina starting pool would make the old movement defaults unusable.
            // Only migrate exact old defaults, leave custom Inspector values untouched.
            MigrateCost(root.GetComponent<PlayerMovement>(),"jumpStaminaCost",10,0);
            MigrateCost(root.GetComponent<PlayerMovement>(),"extraJumpStaminaCost",15,3);
            MigrateCost(root.GetComponent<PlayerDash>(),"staminaCost",20,5);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log("[Skills] Player prefab configured. Check PlayerSkillBook catalog and layer masks.", selected);
        }
        finally { if (root != null) PrefabUtility.UnloadPrefabContents(root); }
    }

    static void MigrateCost(Component target,string field,int oldValue,int newValue)
    {
        if(target==null)return;
        var so=new SerializedObject(target);var prop=so.FindProperty(field);
        if(prop!=null&&prop.intValue==oldValue)
        {
            prop.intValue=newValue;so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log("[Progression] New stamina scale: "+field+" "+oldValue+" -> "+newValue);
        }
    }

    [MenuItem("Tools/Skills/3 Validate Catalog")]
    private static void ValidateSelected() => Validate(Selection.activeObject as SkillCatalog ??
        AssetDatabase.LoadAssetAtPath<SkillCatalog>(CatalogPath));

    private static void Validate(SkillCatalog catalog)
    {
        if (catalog == null) { Debug.LogError("[Skills] No catalog found."); return; }
        var errors = catalog.ValidateCatalog();
        if (errors.Count != 0)
        {
            foreach (var error in errors) Debug.LogError("[Skills] " + error, catalog);
            return;
        }
        Debug.Log("[Skills] Catalog valid. Empty trees are allowed.", catalog);
        foreach(var owner in catalog.trees??Array.Empty<SkillTreeDefinition>())
        {
            if(owner==null||owner.runeCombination==null||!owner.runeCombination.IsValid())continue;
            string a=owner.runeCombination.firstRune.runeId,b=owner.runeCombination.secondRune.runeId;
            foreach(var tree in catalog.ForCharacter(a,b))
                foreach(var node in tree.nodes??Array.Empty<SkillTreeNode>())
                    foreach(var req in node?.prerequisites??Array.Empty<SkillPrerequisite>())
                        if(req?.skill!=null&&!catalog.TryNode(req.skill.skillId,a,b,out _,out _))
                            Debug.LogWarning("[Skills] "+node.skill.name+" requires unavailable "+req.skill.name+" for class "+owner.Label,tree);
        }
        foreach (var t in catalog.trees ?? Array.Empty<SkillTreeDefinition>())
        {
            if (t == null || t.nodes == null || t.nodes.Length == 0) continue;
            int active = t.nodes.Count(n => n?.skill != null && n.skill.kind == SkillKind.Active);
            int passive = t.nodes.Length - active;
            if (active != 5 || passive != 3)
                Debug.Log("[Skills] " + t.Label + ": " + active + "/5 active, " + passive + "/3 passive/aura (design targets, not errors).", t);
            foreach (var n in t.nodes)
                if (n?.skill != null && (n.skill.raceVariants?.Length ?? 0) != 3)
                    Debug.Log("[Skills] " + n.skill.name + ": not yet three race variants (optional).", n.skill);
        }
    }

    [MenuItem("Tools/Skills/4 Run Data Checks")]
    private static void TestData()
    {
        var temp = new List<ScriptableObject>();
        T Make<T>() where T : ScriptableObject { var obj = ScriptableObject.CreateInstance<T>(); temp.Add(obj); return obj; }
        void Check(bool success, string label) { if (!success) throw new InvalidOperationException("Check failed: " + label); }
        try
        {
            var a = Make<RuneData>(); a.runeId = "test_a";
            var b = Make<RuneData>(); b.runeId = "test_b";
            var race = Make<RaceData>(); race.raceId = "test_race";
            var combination = Make<RuneCombinationData>(); combination.firstRune = a; combination.secondRune = b;
            var tree = Make<SkillTreeDefinition>(); tree.treeId = "test_tree"; tree.rune = a;
            var other = Make<SkillTreeDefinition>(); other.treeId = "test_class"; other.runeCombination = combination;
            var skill = Make<SkillDefinition>(); skill.skillId = "test_node"; skill.kind = SkillKind.Passive;
            skill.tiers = new[]{new SkillTierDefinition(),new SkillTierDefinition(),new SkillTierDefinition()};
            var overrideTier = new SkillTierDefinition { manaCost = 9 };
            skill.raceVariants = new[]{new SkillRaceVariant{race=race, tiers=new[]{overrideTier, new SkillTierDefinition(), new SkillTierDefinition()}}};
            var node = new SkillTreeNode { skill = skill }; tree.nodes = new[]{node};
            var catalog = Make<SkillCatalog>(); catalog.trees = new[]{tree, other};
            Check(catalog.ValidateCatalog().Count == 0, "valid catalog");
            Check(catalog.ActiveSlots == 6, "six active slots");
            var oldSlots = new SkillProgressData();
            oldSlots.activeSlots.AddRange(new[]{"a","b","c","d","e","f","g","h"});
            oldSlots.SetRank("h", 2);
            var migrated = oldSlots.CopyForSixActiveSlots();
            Check(migrated.activeSlots.Count == 6 && migrated.activeSlots[5] == "f" &&
                migrated.Rank("h") == 2 && oldSlots.activeSlots.Count == 8, "six-slot migration preserves learned ranks");
            oldSlots.activeSlots.Add("i");
            Check(oldSlots.CopyForSixActiveSlots().activeSlots.Count == 9, "oversized save not silently truncated");
            Check(catalog.ForCharacter("test_b","test_a").Count == 2, "unordered class/rune");
            Check(skill.Tier(race.raceId,1) == overrideTier && skill.Tier("other_race",1) == skill.tiers[0], "race variant");
            var p = new SkillProgressData();
            p.SetRank(skill.skillId,2);
            Check(!catalog.ValidateProgress(p,"test_a","test_b",2,out _), "budget reject");
            Check(catalog.ValidateProgress(p,"test_a","test_b",3,out _), "budget accept");
            p.activeSlots.Add(skill.skillId);
            Check(!catalog.ValidateProgress(p,"test_a","test_b",3,out _), "invalid loadout");
            p.activeSlots.Clear();
            p.passiveSlots.Add(skill.skillId);
            Check(catalog.ValidateProgress(p.Copy(),"test_a","test_b",3,out _), "serialize valid loadout");
            node.prerequisites = new[]{new SkillPrerequisite { skill = skill }};
            Check(catalog.ValidateCatalog().Count > 0, "cycle reject");
            var balance=Make<CombatBalanceProfile>();
            var high=new CharacterStats(200,200,200,200,200,200);
            Check(CombatBalanceProfile.Resource(balance.health,high,0,20)==100,"natural cap");
            Check(CombatBalanceProfile.Resource(balance.health,high,20,20)==120,"flat bonus cap");
            var low=new CharacterStats(5,5,5,5,5,5);
            Check(Mathf.Abs(balance.summonPower.Evaluate(low)-4)<.001f,"summon formula");
            var packet=new DamageInfo(new[]{new DamagePart(DamageType.Physical,10),new DamagePart(DamageType.Fire,10)},null,false);
            var res=new CombatResistances{physical=100,fire=0};
            Check(Mathf.Abs(DamageCalculator.CalculateRaw(packet,res)-15)<.001f,"mixed channels");
            res.fire=100;Check(Mathf.Abs(DamageCalculator.CalculateRaw(packet,res)-10)<.001f,"per element resistance");
            var weapon=Make<WeaponData>();weapon.weaponType=WeaponType.Lance;weapon.strengthScaling=1;
            var parts=weapon.BuildDamageParts(low);
            Check(parts.Length==2&&parts[0].type==DamageType.Physical&&parts[1].type==DamageType.Fire,"mixed legacy melee");
            Check((int)WeaponType.Pistols==3&&(int)WeaponType.Tome==4,"preserve stored enum values");
            Debug.Log("[Skills] Data checks passed. Temporary objects only; project assets unchanged.");
        }
        catch (Exception ex) { Debug.LogException(ex); }
        finally { foreach (var obj in temp) UnityEngine.Object.DestroyImmediate(obj); }
    }
}
#endif
