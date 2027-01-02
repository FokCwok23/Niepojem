using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

[Serializable]
public class VisibleCombatStatus { public string id,name; public int stacks; public float seconds; }
[Serializable]
public class VisibleCombatStatuses { public List<VisibleCombatStatus> entries = new(); }

// Server-only runtime placed on an existing network entity as needed. No new NetworkBehaviour.
[DisallowMultipleComponent]
public sealed class CombatStatusRuntime : MonoBehaviour
{
    sealed class State
    {
        public CombatStatusDefinition def; public GameObject source;
        public float expires,nextTick,magnitude; public int stacks;
        public int scene;
    }
    readonly List<State> states=new();
    private NetworkObject net;
    private PlayerStats stats;
    private IDamageable receiver;
    private int scene;
    private bool Bound => net!=null&&net.IsSpawned&&NetworkManager.Singleton!=null&&NetworkManager.Singleton.IsServer;
    public bool Stunned { get { foreach(var s in states) if(s.def.stun&&s.expires>Time.time)return true; return false; } }
    public float SpeedMultiplier
    { get { float slow=0;foreach(var s in states)if(s.expires>Time.time)slow+=s.def.slowPercent*s.magnitude*s.stacks;return 1-Mathf.Clamp(slow,0,95)/100f; } }
    void Awake()
    {
        net=GetComponent<NetworkObject>(); stats=GetComponent<PlayerStats>(); receiver=GetComponent<IDamageable>();
        scene=SceneManager.GetActiveScene().handle;
    }
    public static bool Apply(Component target, CombatStatusDefinition def, GameObject caster,float magnitude)
    {
        if(target==null||def==null||!def.Valid||!SkillCatalog.Finite(magnitude)||magnitude<0||
           NetworkManager.Singleton==null||!NetworkManager.Singleton.IsServer) return false;
        var net=target.GetComponent<NetworkObject>();
        if(net==null||!net.IsSpawned) return false;
        var state=target.GetComponent<CombatStatusRuntime>();
        if(state==null) state=target.gameObject.AddComponent<CombatStatusRuntime>();
        return state.Add(def,caster,Mathf.Clamp(magnitude,0,10));
    }
    bool Add(CombatStatusDefinition def,GameObject caster,float magnitude)
    {
        if(!Bound||(stats!=null&&!stats.IsAlive)||(receiver!=null&&receiver.IsDead))return false;
        var existing=states.Find(s=>s.def.statusId==def.statusId&&s.source==caster);
        if(existing==null)
        {
            if(states.Count>=24)return false;
            states.Add(new State{def=def,source=caster,magnitude=magnitude,stacks=1,scene=SceneManager.GetActiveScene().handle,
                expires=Time.time+Mathf.Clamp(def.duration,.05f,3600f),nextTick=Time.time+Mathf.Clamp(def.tickInterval,.1f,3600f)});
        }
        else
        {
            existing.stacks=Mathf.Min(existing.stacks+1,Mathf.Clamp(def.maxStacks,1,10));
            existing.magnitude=magnitude;
            if(def.refreshDuration)existing.expires=Time.time+Mathf.Clamp(def.duration,.05f,3600f);
        }
        if(stats!=null)stats.RefreshEquipmentStats();
        return true;
    }
    public void Collect(CombatModifierSet set)
    {
        foreach(var s in states)if(s.expires>Time.time)set.Add(s.def.modifiers,s.stacks*s.magnitude);
    }
    public string VisibleJson()
    {
        var visible=new VisibleCombatStatuses();
        foreach(var s in states)
        {
            if(s.expires<=Time.time)continue;
            string label=s.def.Label;
            if(label.Length>40)label=label.Substring(0,40);
            visible.entries.Add(new VisibleCombatStatus{id=s.def.statusId,name=label,stacks=s.stacks,seconds=Mathf.Ceil(s.expires-Time.time)});
        }
        string json=JsonUtility.ToJson(visible);
        while(Encoding.UTF8.GetByteCount(json)>3900&&visible.entries.Count>0)
        {visible.entries.RemoveAt(visible.entries.Count-1);json=JsonUtility.ToJson(visible);}
        return json;
    }
    void Update()
    {
        if(!Bound||scene!=SceneManager.GetActiveScene().handle||(stats!=null&&!stats.IsAlive)||(receiver!=null&&receiver.IsDead))
        {
            if(states.Count>0){states.Clear();if(stats!=null&&stats.IsServer)stats.RefreshEquipmentStats();}
            scene=SceneManager.GetActiveScene().handle;
            return;
        }
        bool changed=false;
        for(int i=states.Count-1;i>=0;i--)
        {
            if(i>=states.Count)continue;
            var s=states[i];
            if(s.expires<=Time.time||s.source==null){states.RemoveAt(i);changed=true;continue;}
            if(Time.time<s.nextTick)continue;
            s.nextTick=Time.time+Mathf.Clamp(s.def.tickInterval,.1f,3600f);
            float strength=s.magnitude*s.stacks;
            if(s.def.periodicDamage>0&&receiver!=null&&!receiver.IsDead)
                receiver.TakeDamage(new DamageInfo(s.def.periodicDamage*strength,s.def.periodicDamageType,s.source));
            if(stats!=null&&stats.IsAlive&&s.def.periodicHealing>0)
                stats.Heal(Mathf.RoundToInt(Mathf.Clamp(s.def.periodicHealing*strength,0,100000)));
            if(!Bound||(receiver!=null&&receiver.IsDead))break;
        }
        if(changed&&stats!=null)stats.RefreshEquipmentStats();
    }
}
