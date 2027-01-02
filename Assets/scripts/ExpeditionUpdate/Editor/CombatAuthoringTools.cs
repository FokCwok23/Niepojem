#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Components;

public static class CombatAuthoringTools
{
    [MenuItem("Tools/Skills/5 Validate Weapon Assets")]
    static void ValidateWeapons()
    {
        int count=0,warnings=0;
        foreach(var guid in AssetDatabase.FindAssets("t:WeaponData"))
        {
            var w=AssetDatabase.LoadAssetAtPath<WeaponData>(AssetDatabase.GUIDToAssetPath(guid));
            if(w==null)continue;count++;
            if(w.IsMelee && w.damageChannels!=null && w.damageChannels.Length>0)
            {
                bool physical=false,elemental=false;
                foreach(var channel in w.damageChannels)if(channel!=null)
                {physical|=channel.type==DamageType.Physical;elemental|=(int)channel.type>=(int)DamageType.Fire&&(int)channel.type<=(int)DamageType.Shadow;}
                if(!physical||!elemental){warnings++;Debug.LogWarning("[Combat] "+w.name+" melee variant should have physical + smaller elemental channel.",w);}
            }
            if(!w.IsMelee&&w.projectilePrefab!=null&&(w.projectilePrefab.GetComponent<NetworkObject>()==null||
                w.projectilePrefab.GetComponent<NetworkTransform>()==null||w.projectilePrefab.GetComponent<CombatArrow2D>()==null))
            {warnings++;Debug.LogWarning("[Combat] Projectile missing required components: "+w.name,w);}
            if(w.attackRange<=0||w.attackSpeed<=0){warnings++;Debug.LogWarning("[Combat] Invalid attack range/speed "+w.name,w);}
            if(w.IsMelee!=(w.attackType==WeaponAttackType.Melee))
            {warnings++;Debug.LogWarning("[Combat] Old attackType differs from type; new combat uses weaponType. Update it for clarity.",w);}
        }
        Debug.Log($"[Combat] {count} weapon assets checked, {warnings} warnings. No weapon assets modified.");
    }

    [MenuItem("Tools/Skills/6 Setup Selected Summon Prefab")]
    static void SetupSummon()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        var go=Selection.activeObject as GameObject;
        var path=go!=null?AssetDatabase.GetAssetPath(go):"";
        if(!path.EndsWith(".prefab",System.StringComparison.OrdinalIgnoreCase))
        {Debug.LogError("[Summon] Select a new standalone summon prefab in Project.");return;}
        if(!EditorUtility.DisplayDialog("Summon prefab","Add networked flying summon components to the selected prefab? Do not use Player or Mob prefabs.","Configure","Cancel"))return;
        var root=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(root.GetComponentInChildren<PlayerStats>(true)!=null||root.GetComponentInChildren<Mob2D>(true)!=null)
            {Debug.LogError("[Summon] Use a standalone prefab, not a player or enemy.");return;}
            if(root.GetComponent<NetworkObject>()==null)root.AddComponent<NetworkObject>();
            if(root.GetComponent<NetworkTransform>()==null)root.AddComponent<NetworkTransform>();
            if(root.GetComponent<SummonedAlly2D>()==null)root.AddComponent<SummonedAlly2D>();
            var rb=root.GetComponent<Rigidbody2D>();
            if(rb!=null){rb.gravityScale=0;rb.bodyType=RigidbodyType2D.Kinematic;}
            PrefabUtility.SaveAsPrefabAsset(root,path);
            Debug.Log("[Summon] Add this prefab to GameNetworkPrefabs and assign it to your Summon Definition.",go);
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
    }
}
#endif
