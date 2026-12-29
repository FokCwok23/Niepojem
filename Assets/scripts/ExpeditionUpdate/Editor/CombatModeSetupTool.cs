#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class CombatModeSetupTool
{
    [MenuItem("Tools/Combat/7 Configure Combat Mode and Camera")]
    private static void Configure()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var selected = Selection.activeObject as GameObject;
        string path = selected != null ? AssetDatabase.GetAssetPath(selected) : "";
        if (string.IsNullOrEmpty(path) || !path.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase))
        {
            Debug.LogError("[Combat Mode] Select the Player prefab in the Project window.");
            return;
        }
        var content = PrefabUtility.LoadPrefabContents(path);
        try
        {
            if (content.GetComponent<PlayerCombat2D>() == null)
            {
                Debug.LogError("[Combat Mode] The selected prefab has no PlayerCombat2D. Run original Combat setup step 2 first.");
                return;
            }
            if (!EditorUtility.DisplayDialog("Configure Combat Mode",
                "Add the editable local CombatModeOverlay2D and CombatCameraLook2D components to this prefab. Existing settings, player follow and equipment remain unchanged. The mode also works without this optional setup.",
                "Configure", "Cancel")) return;
            if (content.GetComponent<CombatModeOverlay2D>() == null)
                content.AddComponent<CombatModeOverlay2D>();
            if (content.GetComponent<CombatCameraLook2D>() == null)
                content.AddComponent<CombatCameraLook2D>();
            PrefabUtility.SaveAsPrefabAsset(content,path);
            Debug.Log("[Combat Mode] Done. Inspect the new components on the player prefab. RMB toggles; LMB attacks.");
        }
        finally { PrefabUtility.UnloadPrefabContents(content); }
    }

    [MenuItem("Tools/Combat/8 Clear Basic Sword and Bow Stamina Costs")]
    private static void ClearWeaponCosts()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var weapons = new List<WeaponData>();
        foreach (string guid in AssetDatabase.FindAssets("t:WeaponData",new[]{"Assets"}))
        {
            var w = AssetDatabase.LoadAssetAtPath<WeaponData>(AssetDatabase.GUIDToAssetPath(guid));
            if (w == null || w.staminaCost == 0) continue;
            if ((w.weaponType == WeaponType.Sword && w.attackType == WeaponAttackType.Melee) ||
                (w.weaponType == WeaponType.Bow && w.attackType == WeaponAttackType.Ranged)) weapons.Add(w);
        }
        if (weapons.Count == 0) { Debug.Log("[Combat Mode] All basic Sword/Bow stamina costs are already zero."); return; }
        if (!EditorUtility.DisplayDialog("Clear stamina costs",
            "Set the Stamina Cost field to 0 on " + weapons.Count +
            " existing Sword/Bow WeaponData assets so their tooltips also show the correct cost. Other settings, dash and jump costs will not change. Basic combat already ignores this field.",
            "Set to 0","Cancel")) return;
        Undo.RecordObjects(weapons.ToArray(),"Zero basic weapon stamina costs");
        foreach (var weapon in weapons)
        { weapon.staminaCost = 0; EditorUtility.SetDirty(weapon); }
        AssetDatabase.SaveAssets();
        Debug.Log("[Combat Mode] Updated stamina metadata on "+weapons.Count+" weapons. No other fields modified.");
    }
}
#endif
