#if UNITY_EDITOR
using System;
using System.IO;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CombatPrototypeSetup
{
    private const string Folder = "Assets/CombatPrototype";
    private const string ArrowPath = Folder + "/CombatArrow.prefab";
    private const string DummyPath = Folder + "/TrainingDummy.prefab";
    private const string SlashPath = Folder + "/SwordSlash.prefab";
    private const string SwordPath = Folder + "/TestSword.asset";
    private const string BowPath = Folder + "/TestBow.asset";

    [MenuItem("Tools/Combat/1 Create Prototype Assets")]
    private static void CreateAssets()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "CombatPrototype");
        // Generic original placeholders, not final character/weapon artwork.
        Sprite arrowSprite = MakeSprite("ArrowDebug", 32, 9, 32, (x,y) =>
        {
            if (x >= 2 && x <= 27 && y == 4) return new Color32(212,177,106,255);
            if (x >= 25 && x <= 31 && Mathf.Abs(y-4) <= 31-x) return new Color32(220,230,236,255);
            if (x < 6 && Mathf.Abs(y-4) <= 2 && x >= Mathf.Abs(y-4)) return new Color32(148,185,197,255);
            return new Color32(0,0,0,0);
        });
        Sprite swordSprite = MakeSprite("SwordDebug", 32, 16, 32, (x,y) =>
        {
            if (x>=1 && x<8 && Mathf.Abs(y-8)<=1) return new Color32(128,88,58,255);
            if (x>=7 && x<=9 && Mathf.Abs(y-8)<=5) return new Color32(213,170,80,255);
            if (x>=10 && x<31 && Mathf.Abs(y-8)<=Mathf.Min(2,31-x)) return new Color32(221,233,238,255);
            return new Color32(0,0,0,0);
        });
        Sprite bowSprite = MakeSprite("BowDebug", 24, 32, 32, (x,y) =>
        {
            float dy=(y-15.5f)/15.5f;
            float bend=4f+15f*Mathf.Sqrt(Mathf.Max(0,1f-dy*dy));
            if (Mathf.Abs(x-bend)<1.5f) return new Color32(170,117,67,255);
            if (x==4 && y>0 && y<31) return new Color32(229,219,192,255);
            return new Color32(0,0,0,0);
        });
        Sprite dummySprite = MakeSprite("DummyDebug", 32, 48, 24, (x,y) =>
        {
            // Straw head, training crossbar, wooden stake and a simple target.
            if (x>=14 && x<=17 && y<=31) return new Color32(122,83,50,255);
            if (y>=22 && y<=25 && x>=2 && x<=29) return new Color32(170,124,73,255);
            if (x>=8 && x<=23 && y>=12 && y<=32)
            {
                float d=new Vector2(x-15.5f,y-22f).magnitude;
                if(d<3) return new Color32(159,52,43,255);
                if(d<5) return new Color32(235,215,164,255);
                if(d<7) return new Color32(159,52,43,255);
                return new Color32(184,142,75,255);
            }
            if (new Vector2(x-15.5f,y-39).sqrMagnitude <= 42f) return new Color32(217,180,102,255);
            if (x>=5 && x<=26 && y<=2) return new Color32(122,83,50,255);
            return new Color32(0,0,0,0);
        });
        Sprite slashSprite = MakeSprite("SwordSlashDebug",64,64,64,(x,y) =>
        {
            float nx=x/63f, ny=(y/63f-.5f)*2f;
            float front=.91f-.52f*ny*ny;
            float thickness=.15f*(1f-Mathf.Abs(ny)*.8f);
            float alpha=Mathf.Clamp01(1f-Mathf.Abs(nx-front)/Mathf.Max(.015f,thickness));
            if (alpha<=0 || Mathf.Abs(ny)>.94f) return new Color32(0,0,0,0);
            return new Color32(217,238,245,(byte)Mathf.RoundToInt(alpha*220));
        });

        if (AssetDatabase.LoadAssetAtPath<GameObject>(ArrowPath) == null)
        {
            var obj = new GameObject("CombatArrow");
            try
            {
                var sr=obj.AddComponent<SpriteRenderer>(); sr.sprite=arrowSprite; sr.sortingOrder=30;
                obj.AddComponent<NetworkObject>(); obj.AddComponent<NetworkTransform>(); obj.AddComponent<CombatArrow2D>();
                PrefabUtility.SaveAsPrefabAsset(obj,ArrowPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(obj); }
        }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(SlashPath) == null)
        {
            var obj=new GameObject("SwordSlash");
            try
            {
                var sr=obj.AddComponent<SpriteRenderer>(); sr.sprite=slashSprite; sr.sortingOrder=30;
                PrefabUtility.SaveAsPrefabAsset(obj,SlashPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(obj); }
        }
        if (AssetDatabase.LoadAssetAtPath<GameObject>(DummyPath) == null)
        {
            var obj=new GameObject("TrainingDummy");
            try
            {
                var sr=obj.AddComponent<SpriteRenderer>(); sr.sprite=dummySprite; sr.sortingOrder=5;
                obj.AddComponent<NetworkObject>();
                var box=obj.AddComponent<BoxCollider2D>();
                box.isTrigger=true; box.size=new Vector2(1.25f,1.9f);
                var dummy=obj.AddComponent<CombatTargetDummy>();
                var canvasObject=new GameObject("Damage Readout",typeof(RectTransform),typeof(Canvas));
                canvasObject.transform.SetParent(obj.transform,false);
                var rect=(RectTransform)canvasObject.transform;
                rect.localPosition=new Vector3(0,1.75f,0); rect.localScale=new Vector3(.012f,.012f,1f);
                rect.sizeDelta=new Vector2(400,135);
                var canvas=canvasObject.GetComponent<Canvas>(); canvas.renderMode=RenderMode.WorldSpace; canvas.sortingOrder=40;
                var textGo=new GameObject("Numbers",typeof(RectTransform),typeof(TextMeshProUGUI));
                textGo.transform.SetParent(rect,false);
                var tr=(RectTransform)textGo.transform; tr.anchorMin=Vector2.zero; tr.anchorMax=Vector2.one;
                tr.offsetMin=tr.offsetMax=Vector2.zero;
                var text=textGo.GetComponent<TextMeshProUGUI>(); text.fontSize=22; text.alignment=TextAlignmentOptions.Center;
                text.color=Color.white; text.raycastTarget=false; text.text="Training Dummy";
                var so=new SerializedObject(dummy); so.FindProperty("numbers").objectReferenceValue=text;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(obj,DummyPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(obj); }
        }
        CreateWeapon(SwordPath,"combat_test_sword","Test Sword",WeaponType.Sword,swordSprite,null);
        CreateWeapon(BowPath,"combat_test_bow","Test Bow",WeaponType.Bow,bowSprite,
            AssetDatabase.LoadAssetAtPath<GameObject>(ArrowPath));
        AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
        Selection.activeObject=AssetDatabase.LoadAssetAtPath<GameObject>(ArrowPath);
        Debug.Log("[Combat] Prototype assets ready in " + Folder +
            ". Register CombatArrow in GameNetworkPrefabs. Existing assets were not overwritten.");
    }

    private static Sprite MakeSprite(string name,int width,int height,int ppu,Func<int,int,Color32> pixel)
    {
        string path=Folder+"/"+name+".png";
        if (!File.Exists(path))
        {
            var texture=new Texture2D(width,height,TextureFormat.RGBA32,false);
            var pixels=new Color32[width*height];
            for(int y=0;y<height;y++) for(int x=0;x<width;x++) pixels[y*width+x]=pixel(x,y);
            texture.SetPixels32(pixels); texture.Apply();
            File.WriteAllBytes(path,texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;
            if(importer!=null)
            {
                importer.textureType=TextureImporterType.Sprite;
                importer.spriteImportMode=SpriteImportMode.Single;
                importer.spritePixelsPerUnit=ppu;
                importer.filterMode=FilterMode.Point;
                importer.textureCompression=TextureImporterCompression.Uncompressed;
                importer.alphaIsTransparency=true;
                importer.mipmapEnabled=false;
                importer.SaveAndReimport();
            }
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static void CreateWeapon(string path,string id,string title,WeaponType type,Sprite sprite,GameObject arrow)
    {
        if (AssetDatabase.LoadAssetAtPath<WeaponData>(path)!=null) return;
        var weapon=ScriptableObject.CreateInstance<WeaponData>();
        weapon.itemId=id; weapon.itemName=title; weapon.description="Development-only combat test item";
        weapon.itemType=ItemType.Weapon; weapon.rarity=ItemRarity.Common; weapon.tier=ItemTier.T1;
        weapon.icon=sprite; weapon.equippedSprite=sprite; weapon.stackable=false; weapon.requiredLevel=1;
        weapon.weaponType=type; weapon.damageType=DamageType.Physical;
        weapon.attackType=type==WeaponType.Sword?WeaponAttackType.Melee:WeaponAttackType.Ranged;
        weapon.attackSpeed=type==WeaponType.Sword?1.8f:1.4f;
        weapon.attackRange=type==WeaponType.Sword?2.5f:18f;
        weapon.staminaCost=type==WeaponType.Sword?6:5;
        weapon.criticalChance=10f; weapon.criticalMultiplier=1.5f;
        if(type==WeaponType.Sword) weapon.strengthScaling=1.5f;
        else { weapon.dexterityScaling=.7f; weapon.precisionScaling=.8f; }
        weapon.projectilePrefab=arrow;
        AssetDatabase.CreateAsset(weapon,path);
    }

    [MenuItem("Tools/Combat/2 Setup Selected Player Prefab")]
    private static void SetupPlayer()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode) return;
        var selected=Selection.activeObject as GameObject;
        string path=selected!=null?AssetDatabase.GetAssetPath(selected):"";
        if(string.IsNullOrEmpty(path)||!path.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase))
        { Debug.LogError("[Combat] Select the Player prefab asset in the Project window, not a scene object."); return; }
        var arrow=AssetDatabase.LoadAssetAtPath<GameObject>(ArrowPath);
        var slash=AssetDatabase.LoadAssetAtPath<GameObject>(SlashPath);
        if(arrow==null||slash==null) { Debug.LogError("[Combat] Run step 1 first."); return; }
        var prefab=PrefabUtility.LoadPrefabContents(path);
        try
        {
            if(prefab.GetComponent<PlayerStats>()==null||prefab.GetComponent<PlayerEquipment>()==null||
                prefab.GetComponent<NetworkObject>()==null||prefab.GetComponent<InventoryTransitionLock>()==null)
            { Debug.LogError("[Combat] This is not the existing networked Player prefab with Stats, Equipment and InventoryTransitionLock."); return; }
            if(!EditorUtility.DisplayDialog("Install Combat",
                "Add PlayerCombat2D to the selected player prefab (or fill missing prototype references). Movement, inventory and existing visuals will stay in place.",
                "Install","Cancel")) return;
            var combat=prefab.GetComponent<PlayerCombat2D>();
            if(combat==null) combat=prefab.AddComponent<PlayerCombat2D>();
            var so=new SerializedObject(combat);
            if(so.FindProperty("defaultArrowPrefab").objectReferenceValue==null)
                so.FindProperty("defaultArrowPrefab").objectReferenceValue=arrow;
            if(so.FindProperty("swordSlashPrefab").objectReferenceValue==null)
                so.FindProperty("swordSlashPrefab").objectReferenceValue=slash;
            var terrain=so.FindProperty("terrainLayers");
            if(terrain.intValue==0) terrain.intValue=LayerMask.GetMask("Ground","Terrain");
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(prefab,path);
            Debug.Log("[Combat] Player prefab updated. Inspect Terrain Layers, register arrow network prefab, and use same build on all peers.");
        }
        finally { PrefabUtility.UnloadPrefabContents(prefab); }
    }

    [MenuItem("Tools/Combat/3 Register Test Weapons in Selected ItemDatabase")]
    private static void RegisterItems()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode) return;
        var db=Selection.activeObject as ItemDatabase;
        if(db==null){ Debug.LogError("[Combat] Select your real ItemDatabase asset in Project."); return; }
        var sword=AssetDatabase.LoadAssetAtPath<WeaponData>(SwordPath);
        var bow=AssetDatabase.LoadAssetAtPath<WeaponData>(BowPath);
        if(sword==null||bow==null){Debug.LogError("[Combat] Run step 1 first.");return;}
        foreach(var weapon in new[]{sword,bow})
            foreach(var other in db.Items)
                if(other!=null&&other.itemId==weapon.itemId&&other!=weapon)
                {Debug.LogError("[Combat] Item ID conflict: "+weapon.itemId+". No changes.");return;}
        if(!EditorUtility.DisplayDialog("Add Test Weapons",
            "Append two development test items to the selected ItemDatabase. Existing definitions are preserved. Test items may be saved by your character.",
            "Add","Cancel"))return;
        Undo.RecordObject(db,"Register Combat test items");
        var so=new SerializedObject(db); var list=so.FindProperty("items");
        if(list==null){Debug.LogError("[Combat] ItemDatabase no longer has the expected items array.");return;}
        foreach(var weapon in new[]{sword,bow})
        {
            bool exists=false;
            for(int i=0;i<list.arraySize;i++)if(list.GetArrayElementAtIndex(i).objectReferenceValue==weapon)exists=true;
            if(exists)continue;
            int index=list.arraySize;list.InsertArrayElementAtIndex(index);
            list.GetArrayElementAtIndex(index).objectReferenceValue=weapon;
        }
        so.ApplyModifiedProperties();EditorUtility.SetDirty(db);AssetDatabase.SaveAssets();
        Debug.Log("[Combat] Test weapons registered. Existing items preserved.",db);
    }

    [MenuItem("Tools/Combat/4 Place Training Dummy in Open Scene")]
    private static void PlaceDummy()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(DummyPath);
        if(asset==null){Debug.LogError("[Combat] Run step 1 first.");return;}
        var scene=SceneManager.GetActiveScene();
        if(!scene.IsValid()||!scene.isLoaded||!ExpeditionScenes.IsGameplay(scene.name))
        {Debug.LogError("[Combat] Open a gameplay scene (e.g. MapaHUB).");return;}
        var dummy=PrefabUtility.InstantiatePrefab(asset,scene) as GameObject;
        if(dummy==null)return;
        Undo.RegisterCreatedObjectUndo(dummy,"Place training dummy");
        Vector3 p=SceneView.lastActiveSceneView!=null?SceneView.lastActiveSceneView.pivot:Vector3.zero;
        dummy.transform.position=new Vector3(p.x,p.y,0);
        Selection.activeGameObject=dummy;EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[Combat] Dummy placed at Scene View pivot. Move it near the floor and save scene.",dummy);
    }

    [MenuItem("Tools/Combat/6 Validate Prototype Assets")]
    private static void ValidateAssets()
    {
        int errors=0;
        void Require(bool good,string description)
        {
            if(good) return;
            errors++;Debug.LogError("[Combat validation] "+description);
        }
        var arrow=AssetDatabase.LoadAssetAtPath<GameObject>(ArrowPath);
        var dummy=AssetDatabase.LoadAssetAtPath<GameObject>(DummyPath);
        var slash=AssetDatabase.LoadAssetAtPath<GameObject>(SlashPath);
        var sword=AssetDatabase.LoadAssetAtPath<WeaponData>(SwordPath);
        var bow=AssetDatabase.LoadAssetAtPath<WeaponData>(BowPath);
        Require(arrow!=null&&arrow.GetComponent<NetworkObject>()!=null&&
            arrow.GetComponent<NetworkTransform>()!=null&&arrow.GetComponent<CombatArrow2D>()!=null,
            "Arrow prefab needs NetworkObject, NetworkTransform and CombatArrow2D.");
        Require(dummy!=null&&dummy.GetComponent<NetworkObject>()!=null&&
            dummy.GetComponent<CombatTargetDummy>()!=null&&dummy.GetComponent<Collider2D>()!=null,
            "TrainingDummy prefab needs network object, dummy and collider.");
        Require(slash!=null&&slash.GetComponentInChildren<NetworkObject>(true)==null,
            "Slash prefab must be local visual only.");
        Require(sword!=null&&sword.weaponType==WeaponType.Sword&&sword.attackType==WeaponAttackType.Melee&&sword.attackRange>0f,
            "Invalid test sword.");
        Require(bow!=null&&bow.weaponType==WeaponType.Bow&&bow.attackType==WeaponAttackType.Ranged&&bow.attackRange>0f&&bow.projectilePrefab==arrow,
            "Invalid test bow.");
        if(sword!=null&&bow!=null)
        {
            var stats=new CharacterStats(20,10,10,10,10,10);
            Require(sword.CalculateDamage(stats)>0f&&bow.CalculateDamage(stats)>0f,"Test weapons must have positive damage.");
        }
        var chosen=Selection.activeObject as GameObject;
        if(chosen!=null&&chosen.GetComponent<PlayerStats>()!=null)
        {
            var combat=chosen.GetComponent<PlayerCombat2D>();
            Require(combat!=null,"Selected Player has no PlayerCombat2D.");
            if(combat!=null)
            {
                var so=new SerializedObject(combat);
                Require(so.FindProperty("defaultArrowPrefab").objectReferenceValue!=null,"Player default arrow missing.");
                Require(so.FindProperty("terrainLayers").intValue!=0,"Player Terrain Layers is empty.");
            }
        }
        if(errors==0) Debug.Log("[Combat validation] Prototype assets OK. Check GameNetworkPrefabs registration and run host/client tests.");
    }

    [MenuItem("Tools/Combat/5 Give Test Weapons (Play Mode Host)")]
    private static void GiveWeapons()
    {
        if(!EditorApplication.isPlaying) {Debug.LogWarning("[Combat] Enter Play Mode as host.");return;}
        var nm=NetworkManager.Singleton;
        var player=nm!=null&&nm.IsHost&&nm.IsListening?nm.LocalClient?.PlayerObject:null;
        if(player==null||!player.IsSpawned||!ExpeditionScenes.IsSafe())
        {Debug.LogWarning("[Combat] Host player must be in HUB or City.");return;}
        var inventory=player.GetComponent<PlayerInventory>();var equipment=player.GetComponent<PlayerEquipment>();
        if(inventory==null||equipment==null||!inventory.CanModifyInventory||equipment.Database==null) return;
        if(!EditorUtility.DisplayDialog("Give test weapons",
            "Give the local host the registered test items? Normal character saving may persist them. Use a test character.",
            "Give","Cancel"))return;
        foreach(var id in new[]{"combat_test_sword","combat_test_bow"})
        {
            var weapon=equipment.Database.GetItem(id) as WeaponData;
            if(weapon==null){Debug.LogError("[Combat] Missing registered weapon: "+id);continue;}
            var item=ItemInstance.Create(weapon);
            if(item==null||!inventory.TryAddItem(new ItemStack(item,1)))
                Debug.LogWarning("[Combat] Could not give "+id+" (inventory full or blocked).");
            else Debug.Log("[Combat] Given: "+weapon.itemName);
        }
    }
}
#endif
