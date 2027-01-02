using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public sealed class SkillTreeCanvas : MonoBehaviour
{
    [Header("Persistent Canvas references — all supplied by the editor generator")]
    public GameObject skillPanel,advancedPanel,hotbarPanel,buffPanel;
    public TMP_Text points,details,feedback,buffText;
    public TMP_Text[] advancedValues;
    public Button closeSkills,closeStats,learnButton,resetButton,openSkills,openStats;
    public TMP_Text learnLabel,resetLabel;
    public Button[] treeTabs;
    public TMP_Text[] treeLabels;
    public RectTransform graph;
    public ProgressionNodeView[] nodes;
    public Image lineTemplate;
    public ProgressionSlotView[] activeSlots,passiveSlots,hotbarSlots;
    [Header("UI settings")]
    public Key advancedKey=Key.L;
    public Color lockedColor=new(.16f,.19f,.24f,1);
    public Color learnedColor=new(.18f,.36f,.25f,1);
    public Color selectedColor=new(.22f,.39f,.58f,1);
    public bool showHotbar=true;
    private PlayerSkillBook book;
    private int treeIndex;
    private string selected="";
    private bool resetConfirm;
    private float refreshAt;
    private readonly Dictionary<string,float> cooldowns=new();
    private readonly List<Image> lines=new();
    private string signature="";
    public bool IsOpen => skillPanel!=null&&skillPanel.activeSelf;
    public bool AnyPanelOpen => IsOpen||(advancedPanel!=null&&advancedPanel.activeSelf);

    public void Bind(PlayerSkillBook owner)
    {
        book=owner;book.CastFeedback+=Cast;
        if(closeSkills!=null)closeSkills.onClick.AddListener(Close);
        if(closeStats!=null)closeStats.onClick.AddListener(CloseAll);
        if(openSkills!=null)openSkills.onClick.AddListener(Toggle);
        if(openStats!=null)openStats.onClick.AddListener(ToggleStats);
        if(learnButton!=null)learnButton.onClick.AddListener(()=>book.Unlock(selected));
        if(resetButton!=null)resetButton.onClick.AddListener(()=>{if(resetConfirm){book.ResetTree();resetConfirm=false;}else resetConfirm=true;signature="";Refresh();});
        for(int i=0;i<treeTabs.Length;i++){int index=i;treeTabs[i].onClick.AddListener(()=>{treeIndex=index;selected="";resetConfirm=false;signature="";Refresh();});}
        for(int i=0;i<nodes.Length;i++){int index=i;nodes[i].button.onClick.AddListener(()=>{selected=nodes[index].SkillId;resetConfirm=false;signature="";Refresh();});}
        Wire(activeSlots,true);Wire(passiveSlots,false);
        // Existing edited Canvas prefabs may still contain eight slots. No regeneration needed.
        HideUnusedActiveSlots(activeSlots);HideUnusedActiveSlots(hotbarSlots);
        CloseAll();Refresh();
    }
    private static void HideUnusedActiveSlots(ProgressionSlotView[] slots)
    {
        for(int i=SkillCatalog.ActiveSlotCount;i<slots.Length;i++)
            if(slots[i]!=null)slots[i].gameObject.SetActive(false);
    }
    private void Wire(ProgressionSlotView[] slots,bool active)
    {
        for(int i=0;i<slots.Length;i++)
        {
            int index=i;
            slots[i].button.onClick.AddListener(()=>book.Equip(selected,active,index));
            if(slots[i].clearButton!=null)slots[i].clearButton.onClick.AddListener(()=>book.Equip("",active,index));
            if(slots[i].auraButton!=null)slots[i].auraButton.onClick.AddListener(()=>book.ToggleAura(index));
        }
    }
    public void Unbind(){if(book!=null)book.CastFeedback-=Cast;book=null;}
    private void OnDestroy()=>Unbind();
    private void Cast(int slot,float time)
    {
        var p=book?.Progress;
        if(p?.activeSlots!=null&&slot>=0&&slot<p.activeSlots.Count)
            cooldowns[p.activeSlots[slot]??""]=Time.time+time;
    }
    public void Open(){if(book==null||(!AnyPanelOpen&&book.GetComponent<PlayerCombat2D>()?.IsModalUIOpen()==true))return;advancedPanel.SetActive(false);skillPanel.SetActive(true);resetConfirm=false;signature="";Refresh();}
    public void Close(){if(skillPanel!=null)skillPanel.SetActive(false);resetConfirm=false;}
    public void CloseAll(){Close();if(advancedPanel!=null)advancedPanel.SetActive(false);}
    public void Toggle(){if(IsOpen)Close();else Open();}
    public void ToggleStats()
    {
        if(book==null||(!AnyPanelOpen&&book.GetComponent<PlayerCombat2D>()?.IsModalUIOpen()==true))return;
        bool next=!advancedPanel.activeSelf;Close();advancedPanel.SetActive(next);
    }
    void Update()
    {
        if(book==null||!book.IsOwner||!book.IsSpawned)return;
        if(PauseMenu.IsPaused||!book.Stats.IsAlive)CloseAll();
        if(Keyboard.current!=null&&Keyboard.current[advancedKey].wasPressedThisFrame&&!PauseMenu.IsPaused&&book.Stats.IsAlive)
        {
            var combat=book.GetComponent<PlayerCombat2D>();
            if(AnyPanelOpen||combat==null||!combat.IsModalUIOpen())ToggleStats();
        }
        // Visibility is updated every frame, not only on the data refresh timer.
        if(SyncHotbarVisibility()) {Refresh();refreshAt=Time.unscaledTime+.15f;return;}
        if(Time.unscaledTime<refreshAt)return;
        refreshAt=Time.unscaledTime+.15f;
        Refresh();
    }
    bool SyncHotbarVisibility()
    {
        if(hotbarPanel==null)return false;
        bool show=showHotbar&&book!=null&&book.CombatHotbarVisible&&!AnyPanelOpen;
        bool changed=hotbarPanel.activeSelf!=show;
        if(changed)hotbarPanel.SetActive(show);
        return changed;
    }
    void Refresh()
    {
        if(book==null)return;
        SyncHotbarVisibility();
        if(buffPanel!=null)buffPanel.SetActive(book.Ready&&book.Stats.IsAlive);
        if(!book.Ready||book.Catalog==null)
        {
            if(points!=null)points.text="Waiting for skill state";
            if(feedback!=null)feedback.text=book.LastMessage;
            return;
        }
        var p=book.Progress;var c=book.Catalog;
        if(advancedPanel.activeSelf)DrawStats();
        if(buffPanel.activeSelf)DrawBuffs(p);
        if(hotbarPanel.activeSelf)DrawSlots(hotbarSlots,p,true,true);
        if(!IsOpen)return;
        points.text="Skill points: "+book.FreePoints;
        feedback.text=book.LastMessage+(book.SavePending?" • Saving":"");
        int mask=0;for(int i=0;i<8;i++)if(book.IsAuraActive(i))mask|=1<<i;
        string nextSig=book.Revision+"/"+book.Level+"/"+treeIndex+"/"+selected+"/"+mask+"/"+book.LocalCanManage()+"/"+resetConfirm+"/"+book.RuneA+"/"+book.RuneB;
        if(signature==nextSig)return;signature=nextSig;
        var trees=c.ForCharacter(book.RuneA,book.RuneB);
        trees.Sort((a,b)=>Order(a).CompareTo(Order(b)));
        treeIndex=Mathf.Clamp(treeIndex,0,Mathf.Max(0,trees.Count-1));
        for(int i=0;i<treeTabs.Length;i++)
        {
            treeTabs[i].gameObject.SetActive(i<trees.Count);
            if(i<trees.Count){treeLabels[i].text=trees[i].Label;treeTabs[i].targetGraphic.color=i==treeIndex?selectedColor:lockedColor;}
        }
        var source=trees.Count>0?trees[treeIndex].nodes:Array.Empty<SkillTreeNode>();
        source??=Array.Empty<SkillTreeNode>();
        var positions=new Dictionary<string,Vector2>();
        for(int i=0;i<nodes.Length;i++)
        {
            var v=nodes[i];bool has=i<source.Length&&source[i]?.skill!=null;v.gameObject.SetActive(has);
            if(!has)continue;
            var node=source[i];var skill=node.skill;int rank=p.Rank(skill.skillId);
            v.SkillId=skill.skillId;
            int col=node.customPosition?node.column:i%4,row=node.customPosition?node.row:i/4;
            var rect=(RectTransform)v.transform;
            // Relative position follows the serialized 4x4 graph; sizes and appearance are prefab-editable.
            Vector2 center=new(.14f+col*.24f,.86f-row*.235f);
            rect.anchorMin=rect.anchorMax=center;
            v.label.text=skill.NameFor(book.Race)+"\nT"+rank+"/"+skill.MaxRank+" • "+skill.kind;
            v.button.targetGraphic.color=selected==skill.skillId?selectedColor:rank>0?learnedColor:lockedColor;
            v.icon.sprite=skill.IconFor(book.Race);v.icon.enabled=v.icon.sprite!=null;
            positions[skill.skillId]=center;
        }
        foreach(var line in lines)if(line!=null)Destroy(line.gameObject);lines.Clear();
        Canvas.ForceUpdateCanvases();
        foreach(var node in source)
        {
            if(node?.skill==null||node.prerequisites==null||!positions.TryGetValue(node.skill.skillId,out var end))continue;
            foreach(var req in node.prerequisites)
                if(req?.skill!=null&&positions.TryGetValue(req.skill.skillId,out var begin))DrawLine(begin,end);
        }
        DrawDetails(p);DrawSlots(activeSlots,p,true,false);DrawSlots(passiveSlots,p,false,false);
    }
    int Order(SkillTreeDefinition tree)=>tree.IsClass?1:tree.rune!=null&&tree.rune.runeId==book.RuneA?0:2;
    void DrawLine(Vector2 a,Vector2 b)
    {
        if(lineTemplate==null||graph==null)return;
        var line=Instantiate(lineTemplate,graph);line.gameObject.SetActive(true);line.transform.SetAsFirstSibling();
        var r=line.rectTransform;var size=graph.rect.size;
        Vector2 x=Vector2.Scale(a,size),y=Vector2.Scale(b,size),d=y-x;
        r.anchorMin=r.anchorMax=Vector2.zero;r.pivot=new Vector2(.5f,.5f);
        r.anchoredPosition=(x+y)*.5f;r.sizeDelta=new Vector2(d.magnitude,Mathf.Max(1,lineTemplate.rectTransform.sizeDelta.y));
        r.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg);lines.Add(line);
    }
    void DrawDetails(SkillProgressData p)
    {
        var c=book.Catalog;
        if(c.TryNode(selected,book.RuneA,book.RuneB,out var tree,out var node))
        {
            var s=node.skill;int rank=p.Rank(selected);var tier=s.Tier(book.Race,Mathf.Max(1,rank));var next=s.BaseTier(rank+1);
            var text=new StringBuilder();text.AppendLine(s.NameFor(book.Race)+" • "+s.kind+" • T"+rank+"/"+s.MaxRank);
            text.AppendLine(s.DescriptionFor(book.Race));
            text.AppendLine(next==null?"Maximum tier":"Next: level "+next.requiredLevel+" • "+next.pointCost+" point(s)");
            if(node.prerequisites!=null)foreach(var req in node.prerequisites)if(req?.skill!=null)text.AppendLine("Requires "+req.skill.NameFor(book.Race)+" T"+req.minimumRank);
            if(tier!=null)
            {
                if(s.kind==SkillKind.Active)
                {
                    text.AppendLine($"Mana {tier.manaCost} • Cooldown {tier.cooldown:0.#}s • Range {tier.range:0.#}");
                    if(tier.effects!=null)foreach(var e in tier.effects)if(e?.effect!=null)text.AppendLine(e.effect.Describe(e.value));
                }
                if(s.kind==SkillKind.Aura)text.AppendLine($"Reserved mana {tier.reserveManaPercent:0.#}%");
                if(tier.modifiers!=null)foreach(var mod in tier.modifiers)if(mod!=null)text.AppendLine($"{mod.stat}: {mod.amount:+0.##;-0.##;0}");
            }
            details.text=text.ToString();
            learnButton.interactable=book.LocalCanManage()&&next!=null&&next.requiredLevel<=book.Level&&next.pointCost<=book.FreePoints&&tree.Met(node,p);
            learnLabel.text=next==null?"Max tier":"Learn / Upgrade";
        }
        else {details.text="Empty tree or no selection. Add your own skills in Inspector.";learnButton.interactable=false;learnLabel.text="Learn / Upgrade";}
        resetButton.interactable=book.LocalCanManage()&&c.allowResetInSafeScenes;resetLabel.text=resetConfirm?"Confirm reset":"Reset all ranks";
    }
    void DrawSlots(ProgressionSlotView[] views,SkillProgressData p,bool active,bool hotbar)
    {
        var slots=active?p.activeSlots:p.passiveSlots;int count=active?book.Catalog.ActiveSlots:book.Catalog.PassiveSlots;
        for(int i=0;i<views.Length;i++)
        {
            var v=views[i];v.gameObject.SetActive(i<count);if(i>=count)continue;
            string id=slots!=null&&i<slots.Count?slots[i]:"";
            var found=book.Catalog.TryNode(id,book.RuneA,book.RuneB,out _,out var n);
            var s=found?n.skill:null;bool aura=s!=null&&s.kind==SkillKind.Aura;
            float cd=active&&cooldowns.TryGetValue(id??"",out var until)?Mathf.Max(0,until-Time.time):0;
            v.label.text=(active?book.KeyLabel(i):"P"+(i+1))+"\n"+(s!=null?s.NameFor(book.Race):"Empty")+(aura?(book.IsAuraActive(i)?" ON":" OFF"):"")+(hotbar&&cd>0?"\n"+cd.ToString("0.0")+"s":"");
            if(v.icon!=null){v.icon.sprite=s!=null?s.IconFor(book.Race):null;v.icon.enabled=v.icon.sprite!=null;}
            if(hotbar)continue;
            v.button.interactable=book.LocalCanManage()&&p.Rank(selected)>0&&book.Catalog.TryNode(selected,book.RuneA,book.RuneB,out _,out var chosen)&&((chosen.skill.kind==SkillKind.Active)==active);
            if(v.clearButton!=null)v.clearButton.gameObject.SetActive(book.LocalCanManage()&&!string.IsNullOrEmpty(id));
            if(v.auraButton!=null){v.auraButton.gameObject.SetActive(aura);v.auraLabel.text=book.IsAuraActive(i)?"OFF":"ON";}
        }
    }
    void DrawStats()
    {
        var s=book.Stats;
        string[] values={
            s.Strength.Value.ToString(), "+"+s.PhysicalPower.Value.ToString("0.#")+"%", s.ArmorPenetration.Value.ToString("0.#")+"%",
            s.Vitality.Value.ToString(),s.CurrentHealth.Value+"/"+s.MaxHealth.Value,s.KnockbackResistance.Value.ToString("0.#")+"%",
            s.Dexterity.Value.ToString(),s.CurrentStamina.Value+"/"+s.MaxStamina.Value,"+"+s.AttackSpeed.Value.ToString("0.#")+"%",
            s.Precision.Value.ToString(),"+"+s.CriticalChance.Value.ToString("0.#")+"%","+"+s.CriticalDamage.Value.ToString("0.#")+"%",
            s.Intelligence.Value.ToString(),s.CurrentMana.Value+"/"+s.UsableManaMax+" ("+s.MaxMana.Value+")","+"+s.MagicPower.Value.ToString("0.#")+"%",
            s.Faith.Value.ToString(),"+"+s.HealingPower.Value.ToString("0.#")+"%","+"+s.SummonPower.Value.ToString("0.#")+"%",
            s.Armor.Value.ToString(),s.FireResistance.Value.ToString(),s.FrostResistance.Value.ToString(),s.LightningResistance.Value.ToString(),
            s.PoisonResistance.Value.ToString(),s.HolyResistance.Value.ToString(),s.ShadowResistance.Value.ToString()
        };
        for(int i=0;i<Mathf.Min(values.Length,advancedValues.Length);i++)
            if(advancedValues[i]!=null)advancedValues[i].text=values[i];
    }
    void DrawBuffs(SkillProgressData p)
    {
        var text=new StringBuilder();
        if(book.ReservedMana>0)text.Append("Mana reserved: "+book.ReservedMana+"  ");
        if(p.passiveSlots!=null)for(int i=0;i<p.passiveSlots.Count;i++)
            if(book.IsAuraActive(i)&&book.Catalog.TryNode(p.passiveSlots[i],book.RuneA,book.RuneB,out _,out var n))text.Append(n.skill.NameFor(book.Race)+" • ");
        string json=book.Stats.VisibleStatuses.Value.ToString();
        if(!string.IsNullOrEmpty(json))
        {
            var status=JsonUtility.FromJson<VisibleCombatStatuses>(json);
            if(status?.entries!=null)foreach(var item in status.entries)text.Append($"{item.name} x{item.stacks} ({item.seconds:0}s) • ");
        }
        buffText.text=text.ToString().TrimEnd(' ','•');
    }
}
