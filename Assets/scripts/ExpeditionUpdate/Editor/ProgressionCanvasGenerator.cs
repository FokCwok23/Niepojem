#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// The prefab is authored in Edit Mode and can be opened in Prefab Mode.
// Runtime only binds text, visibility, graph edges and button actions.
public static class ProgressionCanvasGenerator
{
    public const string Path="Assets/Skills/UI/ProgressionCanvas.prefab";
    static readonly Color Bg=new(.065f,.08f,.1f,1);
    static readonly Color Card=new(.105f,.13f,.17f,1);
    static readonly Color ButtonColor=new(.17f,.22f,.28f,1);
    public static SkillTreeCanvas Ensure()
    {
        if(!AssetDatabase.IsValidFolder("Assets/Skills"))AssetDatabase.CreateFolder("Assets","Skills");
        if(!AssetDatabase.IsValidFolder("Assets/Skills/UI"))AssetDatabase.CreateFolder("Assets/Skills","UI");
        var old=AssetDatabase.LoadAssetAtPath<GameObject>(Path);
        if(old!=null)
        {
            var existing=old.GetComponent<SkillTreeCanvas>();
            if(existing==null)throw new InvalidOperationException("Existing Canvas prefab does not contain SkillTreeCanvas. Move it before generating.");
            return existing;
        }
        if(AssetDatabase.LoadMainAssetAtPath(Path)!=null)throw new InvalidOperationException("ProgressionCanvas path occupied.");
        var root=new GameObject("ProgressionCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster),typeof(SkillTreeCanvas));
        try
        {
            var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=120;
            var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
            var v=root.GetComponent<SkillTreeCanvas>();
            var rr=root.GetComponent<RectTransform>();
            // Permanent HUD objects
            var buffs=Area(rr,"BuffCanvas",new(.025f,.84f),new(.56f,.90f),new Color(0,0,0,0),false);
            v.buffPanel=buffs.gameObject;v.buffText=Text(buffs,"ActiveEffects","",20,TextAlignmentOptions.MidlineLeft);
            var menu=Area(rr,"ProgressionMenu",new(.76f,.075f),new(.975f,.13f),new Color(0,0,0,0),false);
            v.openSkills=Btn(menu,"Skills [K]",new(0,0),new(.48f,1),out _);
            v.openStats=Btn(menu,"Stats [L]",new(.52f,0),Vector2.one,out _);
            var hot=Area(rr,"SkillHotbarCanvas",new(.25f,.095f),new(.70f,.18f),new Color(.055f,.07f,.09f,.90f),false);
            v.hotbarPanel=hot.gameObject;v.hotbarSlots=Slots(hot,SkillCatalog.ActiveSlotCount,true,false);

            // Skill tree, entirely serialized.
            var panel=Area(rr,"SkillTreeCanvas",Vector2.zero,Vector2.one,Bg,true);v.skillPanel=panel.gameObject;
            Text(Area(panel,"Title",new(.04f,.91f),new(.36f,.98f),Color.clear,false),"Label","Skill Tree",36,TextAlignmentOptions.MidlineLeft);
            v.points=Text(Area(panel,"Points",new(.39f,.91f),new(.82f,.98f),Color.clear,false),"Value","",25,TextAlignmentOptions.MidlineRight);
            v.closeSkills=Btn(panel,"Close",new(.86f,.915f),new(.96f,.975f),out _);
            var tabs=Area(panel,"Trees",new(.04f,.82f),new(.96f,.90f),Card,true);
            v.treeTabs=new Button[3];v.treeLabels=new TMP_Text[3];
            for(int i=0;i<3;i++)v.treeTabs[i]=Btn(tabs,"Tree "+(i+1),new(i/3f+.006f,.08f),new((i+1)/3f-.006f,.92f),out v.treeLabels[i]);
            v.graph=Area(panel,"Graph",new(.04f,.12f),new(.63f,.80f),Card,true);
            var line=Area(v.graph,"LineTemplate",Vector2.zero,Vector2.zero,new Color(.40f,.51f,.64f,.9f),false);
            line.sizeDelta=new Vector2(100,3);v.lineTemplate=line.GetComponent<Image>();line.gameObject.SetActive(false);
            v.nodes=new ProgressionNodeView[16];
            for(int i=0;i<16;i++)
            {
                var center=new Vector2(.14f+i%4*.24f,.86f-i/4*.235f);
                var rect=Area(v.graph,"Node "+(i+1),center,center,ButtonColor,true);rect.sizeDelta=new Vector2(190,105);
                var node=rect.gameObject.AddComponent<ProgressionNodeView>();node.button=rect.gameObject.AddComponent<Button>();
                node.button.targetGraphic=rect.GetComponent<Image>();
                node.label=Text(Area(rect,"LabelBounds",new(.03f,.05f),new(.97f,.72f),Color.clear,false),"Name","",20,TextAlignmentOptions.Center);
                node.icon=Area(rect,"Icon",new(.36f,.72f),new(.64f,.98f),Color.white,false).GetComponent<Image>();
                node.icon.preserveAspect=true;v.nodes[i]=node;rect.gameObject.SetActive(false);
            }
            var detail=Area(panel,"SkillTooltip",new(.65f,.12f),new(.96f,.80f),Card,true);
            v.details=ScrollableText(Area(detail,"DescriptionRegion",new(.035f,.46f),new(.965f,.98f),Color.clear,true));
            v.learnButton=Btn(detail,"Learn / Upgrade",new(.035f,.39f),new(.965f,.455f),out v.learnLabel);
            Text(Area(detail,"Active header",new(.035f,.34f),new(.965f,.39f),Color.clear,false),"Title","Active slots",20,TextAlignmentOptions.MidlineLeft);
            v.activeSlots=Slots(Area(detail,"ActiveSlots",new(.035f,.23f),new(.965f,.34f),Color.clear,false),SkillCatalog.ActiveSlotCount,false,false);
            Text(Area(detail,"Passive header",new(.035f,.18f),new(.965f,.23f),Color.clear,false),"Title","Passive / aura slots",20,TextAlignmentOptions.MidlineLeft);
            v.passiveSlots=Slots(Area(detail,"PassiveSlots",new(.035f,.075f),new(.965f,.18f),Color.clear,false),8,false,true);
            v.resetButton=Btn(detail,"Reset all ranks",new(.035f,.008f),new(.965f,.069f),out v.resetLabel);
            v.feedback=Text(Area(panel,"Footer",new(.04f,.045f),new(.96f,.11f),Color.clear,false),"Status","",22,TextAlignmentOptions.Center);

            // Advanced statistics panel; original allocation Canvas is not removed.
            var advanced=Area(rr,"CharacterStatsCanvas",Vector2.zero,Vector2.one,Bg,true);v.advancedPanel=advanced.gameObject;
            Text(Area(advanced,"Title",new(.10f,.89f),new(.75f,.98f),Color.clear,false),"Title","Character • Advanced statistics",36,TextAlignmentOptions.MidlineLeft);
            v.closeStats=Btn(advanced,"Close",new(.82f,.91f),new(.94f,.97f),out _);
            var statArea=Area(advanced,"Primary and Derived",new(.07f,.22f),new(.93f,.86f),Card,true);
            string[] labels={"STR","Physical Power","Armor Penetration","VIT","Maximum Health","Knockback Resistance",
                "DEX","Maximum Stamina","Attack Speed","PRC","Critical Chance","Critical Damage","INT","Maximum Mana","Magic Power",
                "FTH","Healing Power","Summon Power","Physical","Fire","Frost","Lightning","Poison","Holy","Shadow"};
            v.advancedValues=new TMP_Text[labels.Length];
            for(int i=0;i<18;i++)
            {
                int col=i/9,row=i%9;float x=.025f+col*.49f,y=.96f-row*.105f;
                v.advancedValues[i]=StatRow(statArea,labels[i],new(x,y-.092f),new(x+.46f,y));
            }
            var resist=Area(advanced,"ResistanceRows",new(.07f,.10f),new(.93f,.205f),Card,true);
            for(int i=18;i<labels.Length;i++)
                v.advancedValues[i]=StatRow(resist,labels[i],new((i-18)/7f+.003f,.05f),new((i-17)/7f-.003f,.95f));
            Text(Area(advanced,"Footer",new(.10f,.035f),new(.90f,.085f),Color.clear,false),"Label","L — close  •  C — allocate primary stats after closing",22,TextAlignmentOptions.Center);
            panel.gameObject.SetActive(false);advanced.gameObject.SetActive(false);
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,Path);
            AssetDatabase.SaveAssets();
            return prefab.GetComponent<SkillTreeCanvas>();
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    [MenuItem("Tools/Skills/0 Open or Create Editable Canvas")]
    public static void Open()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)return;
        var view=Ensure();Selection.activeObject=view.gameObject;EditorGUIUtility.PingObject(view.gameObject);
        AssetDatabase.OpenAsset(view.gameObject);
    }
    static TMP_Text ScrollableText(RectTransform region)
    {
        var scroll=region.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal=false;scroll.vertical=true;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=30;
        var viewport=Area(region,"Viewport",Vector2.zero,Vector2.one,Color.clear,true);
        viewport.gameObject.AddComponent<RectMask2D>();
        var label=Text(viewport,"Description","Select skill",21,TextAlignmentOptions.TopLeft);
        var r=label.rectTransform;r.anchorMin=new Vector2(0,1);r.anchorMax=new Vector2(1,1);r.pivot=new Vector2(.5f,1);
        r.anchoredPosition=Vector2.zero;r.sizeDelta=new Vector2(0,150);
        label.enableAutoSizing=false;label.overflowMode=TextOverflowModes.Overflow;
        var fitter=label.gameObject.AddComponent<ContentSizeFitter>();fitter.verticalFit=ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport=viewport;scroll.content=r;
        return label;
    }
    static TMP_Text StatRow(RectTransform parent,string label,Vector2 min,Vector2 max)
    {
        var row=Area(parent,label,min,max,new Color(.13f,.16f,.21f,1),false);
        Text(Area(row,"LabelBounds",new(.02f,.03f),new(.68f,.97f),Color.clear,false),"Label",label,23,TextAlignmentOptions.MidlineLeft);
        return Text(Area(row,"ValueBounds",new(.69f,.03f),new(.98f,.97f),Color.clear,false),"Value","—",23,TextAlignmentOptions.MidlineRight);
    }
    static RectTransform Area(RectTransform parent,string name,Vector2 min,Vector2 max,Color color,bool raycast)
    {
        var g=new GameObject(name,typeof(RectTransform),typeof(Image));
        var r=g.GetComponent<RectTransform>();r.SetParent(parent,false);r.anchorMin=min;r.anchorMax=max;
        r.offsetMin=r.offsetMax=Vector2.zero;
        var image=g.GetComponent<Image>();image.color=color;image.raycastTarget=raycast;return r;
    }
    static TMP_Text Text(RectTransform parent,string name,string value,float size,TextAlignmentOptions align)
    {
        var g=new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI));var r=g.GetComponent<RectTransform>();
        r.SetParent(parent,false);r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=new Vector2(6,3);r.offsetMax=new Vector2(-6,-3);
        var text=g.GetComponent<TextMeshProUGUI>();text.text=value;text.fontSize=size;text.color=Color.white;text.alignment=align;text.raycastTarget=false;
        text.enableAutoSizing=true;text.fontSizeMin=10;text.fontSizeMax=size;text.overflowMode=TextOverflowModes.Ellipsis;
        if(TMP_Settings.defaultFontAsset!=null)text.font=TMP_Settings.defaultFontAsset;
        return text;
    }
    static Button Btn(RectTransform parent,string label,Vector2 min,Vector2 max,out TMP_Text text)
    {
        var r=Area(parent,label,min,max,ButtonColor,true);
        var b=r.gameObject.AddComponent<Button>();b.targetGraphic=r.GetComponent<Image>();
        text=Text(r,"Label",label,23,TextAlignmentOptions.Center);return b;
    }
    static ProgressionSlotView[] Slots(RectTransform parent,int count,bool hotbar,bool aura)
    {
        var group=parent.gameObject.AddComponent<HorizontalLayoutGroup>();group.spacing=4;group.padding=new RectOffset(2,2,2,2);
        group.childControlWidth=group.childControlHeight=group.childForceExpandWidth=group.childForceExpandHeight=true;
        var result=new ProgressionSlotView[count];
        for(int i=0;i<count;i++)
        {
            var r=Area(parent,"Slot "+(i+1),Vector2.zero,Vector2.one,ButtonColor,!hotbar);
            var v=r.gameObject.AddComponent<ProgressionSlotView>();v.button=r.gameObject.AddComponent<Button>();v.button.targetGraphic=r.GetComponent<Image>();
            v.label=Text(Area(r,"LabelBounds",new(.01f,.03f),new(.99f,.79f),Color.clear,false),"Label","Empty",18,TextAlignmentOptions.Center);
            v.icon=Area(r,"Icon",new(.34f,.78f),new(.66f,.98f),Color.white,false).GetComponent<Image>();v.icon.preserveAspect=true;v.icon.enabled=false;
            if(hotbar){v.button.interactable=false;r.GetComponent<Image>().raycastTarget=false;}
            else
            {
                v.clearButton=Btn(r,"×",new(.71f,.73f),new(.99f,.99f),out _);
                v.clearButton.gameObject.SetActive(false);
                if(aura){v.auraButton=Btn(r,"ON",new(.01f,.73f),new(.70f,.99f),out v.auraLabel);v.auraButton.gameObject.SetActive(false);}
            }
            result[i]=v;
        }
        return result;
    }
}
#endif
