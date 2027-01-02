using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(NetworkObject), typeof(PlayerCharacter), typeof(PlayerStats))]
[RequireComponent(typeof(InventoryTransitionLock))]
[DisallowMultipleComponent]
public sealed class PlayerSkillBook : NetworkBehaviour
{
    [SerializeField] private SkillCatalog catalog;
    [SerializeField] private LayerMask targetLayers = ~0;
    [SerializeField] private LayerMask terrainLayers;
    [SerializeField] private bool createLocalCanvas = true;
    [SerializeField] private SkillTreeCanvas canvasPrefab;
    public bool IsAnyPanelOpen => view != null && view.AnyPanelOpen;
    public GameObject CanvasObject => view != null ? view.gameObject : null;
    [SerializeField] private Key treeKey = Key.K;
    private static readonly Key[] ActiveKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6 };

    // Save state is owner-readable. The server validates every change and casts.
    private readonly NetworkVariable<FixedString4096Bytes> snapshot = new(default,
        NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<bool> initialized = new(false,
        NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<int> auraMask = new(0,
        NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<int> reservedMana = new(0,
        NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

    private PlayerCharacter character;
    private PlayerStats stats;
    private PlayerEquipment equipment;
    private PlayerCombat2D combat;
    private InventoryTransitionLock transition;
    private SkillProgressData serverProgress;
    private SkillProgressData localProgress;
    private SkillTreeCanvas view;
    private readonly Dictionary<string, double> nextCast = new();
    private double nextRequest;
    private float nextSave;
    private bool savePending;
    private bool serverLoadAttempted;
    private int sceneHandle;
    private string localAppliedJson = "";
    private string localAppliedCharacter = "";

    public SkillCatalog Catalog => catalog;
    public PlayerStats Stats => stats;
    public bool CombatHotbarVisible => Ready && stats != null && stats.IsAlive &&
        combat != null && combat.LocalPresentationAllowed && combat.IsCombatModeActive;
    public string RuneA => character != null ? character.FirstRuneId.Value.ToString() : "";
    public string RuneB => character != null ? character.SecondRuneId.Value.ToString() : "";
    public string Race => character != null ? character.RaceId.Value.ToString() : "";
    public int Level => character != null ? character.Level.Value : 1;
    public bool Ready => IsSpawned && initialized.Value && catalog != null;
    public int ReservedMana => reservedMana.Value;
    public int UsableManaMax => stats == null ? 0 : Mathf.Max(0, stats.MaxMana.Value - reservedMana.Value);
    public SkillProgressData Progress => (IsServer ? serverProgress : localProgress)?.Copy() ?? new SkillProgressData();
    public int FreePoints => catalog == null ? 0 : Mathf.Max(0, catalog.Budget(Level) - catalog.Spent(Progress, RuneA, RuneB));
    public string LastMessage { get; private set; } = "";
    public bool SavePending => savePending;
    public long Revision => (IsServer ? serverProgress : localProgress)?.revision ?? -1;
    public LayerMask TargetLayers => targetLayers;
    public LayerMask TerrainLayers => terrainLayers;

    void Awake()
    {
        character = GetComponent<PlayerCharacter>();
        stats = GetComponent<PlayerStats>();
        equipment = GetComponent<PlayerEquipment>();
        combat = GetComponent<PlayerCombat2D>();
        transition = GetComponent<InventoryTransitionLock>();
    }

    public override void OnNetworkSpawn()
    {
        sceneHandle = SceneManager.GetActiveScene().handle;
        serverLoadAttempted = false;
        localAppliedJson = ""; localAppliedCharacter = "";
        nextCast.Clear(); nextRequest = 0; savePending = false;
        localProgress = null; serverProgress = null;
        if (IsServer)
        {
            initialized.Value = false;
            snapshot.Value = default;
            auraMask.Value = 0; reservedMana.Value = 0;
        }
        if (IsClient && IsOwner)
        {
            snapshot.OnValueChanged += OnSnapshotChanged;
            if (createLocalCanvas)
            {
                if(canvasPrefab!=null)
                {view=Instantiate(canvasPrefab,transform);view.gameObject.SetActive(true);view.Bind(this);}
                else Debug.LogWarning("[Skills] Missing editable Progression Canvas prefab. Run setup again.",this);
            }
        }
    }

    public override void OnNetworkDespawn()
    {
        if (IsOwner) snapshot.OnValueChanged -= OnSnapshotChanged;
        if (view != null) {view.Unbind();Destroy(view.gameObject);view=null;}
        if (IsServer) { auraMask.Value = 0; reservedMana.Value = 0; initialized.Value = false; }
        serverProgress = null; localProgress = null;
        nextCast.Clear();
    }

    void Update()
    {
        if (!IsSpawned) return;
        int currentScene = SceneManager.GetActiveScene().handle;
        if (IsServer)
        {
            EnsureServerProgress();
            if (sceneHandle != currentScene || !ServerCanUse())
                ClearAuras();
            if (Ready)
            {
                RefreshReservation();
                ClampMana();
            }
        }
        if (sceneHandle != currentScene)
        {
            sceneHandle = currentScene;
            if (view != null) view.CloseAll();
        }
        if (!IsOwner || !IsClient) return;
        if (Ready) ApplySnapshot(snapshot.Value.ToString());
        if (savePending && Time.unscaledTime >= nextSave && ExpeditionScenes.IsSafe() && LocalCanManage())
        {
            nextSave = Time.unscaledTime + 1f;
            if (character.SaveHubResources()) savePending = false;
        }
        if (Keyboard.current == null || !Application.isFocused) return;
        if (view != null && Keyboard.current[treeKey].wasPressedThisFrame &&
            stats != null && stats.IsAlive && !PauseMenu.IsPaused && (view.AnyPanelOpen || combat == null || !combat.IsModalUIOpen()))
            view.Toggle();
        // Mode is shared with the item hotbar. Never fall back to item use when a skill
        // is missing, on cooldown or blocked; both key handlers use the same mode state.
        if (!Ready || combat == null || !combat.IsCombatModeActive || combat.IsHotbarModeTransitioning ||
            !combat.LocalPresentationAllowed || stats.CombatStunned.Value ||
            combat.IsLocalInputBlocked() ||
            (InventoryDragManager.Instance != null && InventoryDragManager.Instance.IsDragging) ||
            (SplitStackUI.Instance != null && SplitStackUI.Instance.IsOpen)) return;
        var mouse = Mouse.current;
        var camera = Camera.main;
        if (mouse == null || camera == null) return;
        for (int i = 0; i < SkillCatalog.ActiveSlotCount; i++)
        {
            if (!Keyboard.current[ActiveKeys[i]].wasPressedThisFrame) continue;
            var ray = camera.ScreenPointToRay(mouse.position.ReadValue());
            var plane = new Plane(Vector3.forward, transform.position);
            if (plane.Raycast(ray, out float distance)) CastSlotRpc(i, (Vector2)ray.GetPoint(distance));
        }
    }

    // Initialization only: no RPC/NetworkVariable writes until this book has spawned.
    // Saved resource caps must include equipped passives before PlayerStats clamps health/mana.
    public void CollectInitialPassives(CombatModifierSet set, CharacterData data)
    {
        if(set==null||data==null||catalog==null)return;
        var p=(data.skillProgress??new SkillProgressData()).CopyForSixActiveSlots();
        if(catalog.ValidateCatalog().Count!=0 || !catalog.ValidateProgress(p,data.firstRuneId,data.secondRuneId,data.level,out _))return;
        if(p.passiveSlots==null)return;
        foreach(var id in p.passiveSlots)
        {
            if(catalog.TryNode(id,data.firstRuneId,data.secondRuneId,out _,out var n)&&n.skill.kind==SkillKind.Passive)
                set.Add(n.skill.Tier(data.raceId,p.Rank(id))?.modifiers);
        }
    }

    public void EnsureServerProgress()
    {
        if(IsServer&&IsSpawned&&!serverLoadAttempted&&stats!=null&&stats.IsInitialized.Value&&character!=null&&character.GetServerCharacter()!=null)
            LoadServer();
    }
    private void LoadServer()
    {
        serverLoadAttempted = true;
        if (catalog == null) { Debug.LogWarning("[Skills] Missing catalog.", this); return; }
        var errors = catalog.ValidateCatalog();
        if (errors.Count != 0)
        {
            Debug.LogError("[Skills] Catalog invalid; skill data was not modified.\n" + string.Join("\n", errors), this);
            MessageRpc(new FixedString128Bytes("Skill catalog invalid; check host Console.")); return;
        }
        var saved = character.GetServerCharacter().skillProgress ?? new SkillProgressData();
        var copy = saved.CopyForSixActiveSlots();
        if (!catalog.ValidateProgress(copy, RuneA, RuneB, Level, out string error))
        {
            Debug.LogError("[Skills] " + error, this);
            MessageRpc(new FixedString128Bytes("Invalid skill save; data preserved. Check host Console."));
            return;
        }
        copy.activeSlots = SkillProgressData.Slots(copy.activeSlots, catalog.ActiveSlots);
        copy.passiveSlots = SkillProgressData.Slots(copy.passiveSlots, catalog.PassiveSlots);
        if (!Commit(copy)) return;
        if (saved.activeSlots != null && saved.activeSlots.Count > SkillCatalog.ActiveSlotCount)
            Debug.Log("[Skills] Migrated to six active slots; ranks preserved.", this);
        initialized.Value = true;
    }

    private bool Commit(SkillProgressData next)
    {
        if (!IsServer || next == null || character.GetServerCharacter() == null) return false;
        if (!catalog.ValidateProgress(next, RuneA, RuneB, Level, out string error))
        { Report(error); return false; }
        next.revision = serverProgress == null ? Math.Max(0, next.revision) : serverProgress.revision + 1;
        string json = JsonUtility.ToJson(next);
        if (Encoding.UTF8.GetByteCount(json) > 4000) { Report("Skill save is too large."); return false; }
        serverProgress = next.Copy();
        character.GetServerCharacter().skillProgress = next.Copy();
        var fixedJson = new FixedString4096Bytes(json);
        snapshot.Value = fixedJson;
        // Deliver immediately, rather than relying solely on the next network variable tick.
        ProgressRpc(fixedJson);
        return true;
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void ProgressRpc(FixedString4096Bytes json) => ApplySnapshot(json.ToString());

    private void OnSnapshotChanged(FixedString4096Bytes previous, FixedString4096Bytes next) => ApplySnapshot(next.ToString());

    private void ApplySnapshot(string json)
    {
        if (!IsOwner || !IsClient || string.IsNullOrEmpty(json)) return;
        var selected = GameSession.SelectedCharacter;
        if (selected == null || character == null || selected.characterId != character.CharacterId.Value.ToString()) return;
        if (localAppliedJson == json && localAppliedCharacter == selected.characterId) return;
        try
        {
            var next = JsonUtility.FromJson<SkillProgressData>(json);
            if (next == null || (localProgress != null && localAppliedCharacter == selected.characterId && next.revision < localProgress.revision)) return;
            localProgress = next;
            string previous = JsonUtility.ToJson(selected.skillProgress ?? new SkillProgressData());
            selected.skillProgress = next.Copy();
            localAppliedJson = json; localAppliedCharacter = selected.characterId;
            if (previous != json) { savePending = true; nextSave = 0; }
        }
        catch (Exception ex) { Debug.LogWarning("[Skills] Snapshot rejected: " + ex.Message, this); }
    }

    public bool LocalCanManage() => Ready && IsOwner && stats != null && stats.IsAlive &&
        transition != null && transition.CanModifyInventory && ExpeditionScenes.IsSafe() && !PauseMenu.IsPaused;
    public bool IsAuraActive(int slot) => slot >= 0 && slot < 8 && (auraMask.Value & (1 << slot)) != 0;
    public string KeyLabel(int slot) => slot >= 0 && slot < SkillCatalog.ActiveSlotCount ? (slot + 1).ToString() : "—";

    private bool ServerCanUse()
    {
        return IsServer && IsSpawned && stats != null && stats.IsInitialized.Value && stats.IsAlive &&
            transition != null && transition.CanModifyInventory &&
            combat != null && combat.ServerCanContinue(SceneManager.GetActiveScene().handle);
    }
    private bool ServerCanManage() => Ready && ServerCanUse() && ExpeditionScenes.IsSafe();
    private bool RequestAllowed(RpcParams rpc)
    {
        if (!IsServer || !IsSpawned || rpc.Receive.SenderClientId != OwnerClientId || Time.unscaledTimeAsDouble < nextRequest) return false;
        nextRequest = Time.unscaledTimeAsDouble + .12;
        return true;
    }

    private bool TryGetSkill(string id, out SkillTreeDefinition t, out SkillTreeNode n) =>
        catalog.TryNode(id, RuneA, RuneB, out t, out n);

    public void Unlock(string id)
    {
        if (Ready && IsOwner && SkillCatalog.ValidId(id)) UnlockRpc(new FixedString64Bytes(id));
    }
    public void Equip(string id, bool active, int slot)
    {
        if (Ready && IsOwner && (string.IsNullOrEmpty(id) || SkillCatalog.ValidId(id)))
            EquipRpc(new FixedString64Bytes(id ?? ""), active, slot);
    }
    public void OpenSkills() { if(view!=null)view.Open(); }
    public void ResetTree() { if (Ready && IsOwner) ResetRpc(); }
    public void ToggleAura(int slot) { if (Ready && IsOwner) ToggleAuraRpc(slot); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void UnlockRpc(FixedString64Bytes id, RpcParams rpc = default)
    {
        if (!RequestAllowed(rpc)) return;
        if (!ServerCanManage()) { Report("Unlock skills in HUB or City."); return; }
        if (!TryGetSkill(id.ToString(), out var t, out var n)) { Report("Skill not in your trees."); return; }
        int rank = serverProgress.Rank(n.skill.skillId) + 1;
        var tier = n.skill.BaseTier(rank);
        if (tier == null) { Report("Maximum rank."); return; }
        if (!t.Met(n, serverProgress) || Level < tier.requiredLevel ||
            catalog.Budget(Level) - catalog.Spent(serverProgress, RuneA, RuneB) < tier.pointCost)
        { Report("Missing level, prerequisite or points."); return; }
        var next = serverProgress.Copy();
        next.SetRank(n.skill.skillId, rank);
        if (Commit(next)) { stats.RefreshEquipmentStats(); RefreshReservation(); Report("Rank learned."); }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void EquipRpc(FixedString64Bytes idValue, bool active, int slot, RpcParams rpc = default)
    {
        if (!RequestAllowed(rpc)) return;
        if (!ServerCanManage()) { Report("Change loadout in HUB or City."); return; }
        var next = serverProgress.Copy();
        var slots = active ? next.activeSlots : next.passiveSlots;
        if (slot < 0 || slot >= slots.Count) return;
        string id = idValue.ToString();
        if (!string.IsNullOrEmpty(id))
        {
            if (next.Rank(id) == 0 || !TryGetSkill(id, out _, out var n) ||
                ((n.skill.kind == SkillKind.Active) != active))
            { Report("Learn the correct type of skill first."); return; }
            for (int i = 0; i < slots.Count; i++) if (slots[i] == id) slots[i] = "";
        }
        slots[slot] = id;
        if (Commit(next))
        {
            // Moving/removing aura equipment disables active auras; no mana refund.
            if (!active) ClearAuras();
            stats.RefreshEquipmentStats();
            Report("Loadout updated.");
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ResetRpc(RpcParams rpc = default)
    {
        if (!RequestAllowed(rpc)) return;
        if (!ServerCanManage() || !catalog.allowResetInSafeScenes) { Report("Reset unavailable."); return; }
        var next = new SkillProgressData
        {
            activeSlots = SkillProgressData.Slots(null, catalog.ActiveSlots),
            passiveSlots = SkillProgressData.Slots(null, catalog.PassiveSlots)
        };
        if (Commit(next)) { ClearAuras(); stats.RefreshEquipmentStats(); Report("Skill points refunded."); }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ToggleAuraRpc(int slot, RpcParams rpc = default)
    {
        if (!RequestAllowed(rpc) || !Ready || !ServerCanUse()) return;
        if (slot < 0 || slot >= serverProgress.passiveSlots.Count) return;
        string id = serverProgress.passiveSlots[slot];
        if (!TryGetSkill(id, out _, out var n) || n.skill.kind != SkillKind.Aura) return;
        int bit = 1 << slot;
        if (IsAuraActive(slot)) { auraMask.Value &= ~bit; stats.RefreshEquipmentStats(); RefreshReservation(); Report("Aura disabled."); return; }
        var tier = n.skill.Tier(Race, serverProgress.Rank(id));
        if (tier == null || (!n.skill.allowInSafeScenes && ExpeditionScenes.IsSafe())) { Report("Aura unavailable here."); return; }
        int mask = auraMask.Value | bit;
        if (ReserveFor(mask) > Mathf.Max(0, stats.MaxMana.Value - 1)) { Report("Not enough unreserved mana."); return; }
        auraMask.Value = mask;
        stats.RefreshEquipmentStats();
        RefreshReservation(); ClampMana(); Report("Aura enabled.");
    }

    private int ReserveFor(int mask)
    {
        if (serverProgress == null || stats == null) return 0;
        int sum = 0;
        for (int i = 0; i < serverProgress.passiveSlots.Count; i++)
        {
            if ((mask & (1 << i)) == 0) continue;
            string id = serverProgress.passiveSlots[i];
            if (TryGetSkill(id, out _, out var n) && n.skill.kind == SkillKind.Aura)
            {
                var t = n.skill.Tier(Race, serverProgress.Rank(id));
                if (t != null) sum += Mathf.CeilToInt(stats.MaxMana.Value * Mathf.Clamp(t.reserveManaPercent, 0, 95) / 100f);
            }
        }
        return sum;
    }
    private void RefreshReservation()
    {
        if (!IsServer) return;
        int needed = ReserveFor(auraMask.Value);
        if (needed > Mathf.Max(0, stats.MaxMana.Value - 1)) { ClearAuras(); return; }
        reservedMana.Value = needed;
    }
    private void ClampMana()
    {
        if (IsServer && stats != null && stats.IsInitialized.Value && stats.CurrentMana.Value > UsableManaMax)
            stats.CurrentMana.Value = UsableManaMax;
    }
    private void ClearAuras()
    {
        if (!IsServer) return;
        if (auraMask.Value != 0) auraMask.Value = 0;
        if (reservedMana.Value != 0) reservedMana.Value = 0;
    }

    public float GetModifier(SkillModifierKind kind)
    {
        var set=new CombatModifierSet();
        CollectModifiers(set);
        return set.Get(kind);
    }
    public void CollectModifiers(CombatModifierSet set)
    {
        if(!IsServer||!Ready||set==null)return;
        AddOwn(set,false,transform.position);
        var nm=NetworkManager.Singleton;
        if(nm==null)return;
        foreach(var client in nm.ConnectedClientsList)
        {
            var other=client.PlayerObject!=null?client.PlayerObject.GetComponent<PlayerSkillBook>():null;
            if(other!=null&&other!=this&&other.Ready&&other.ServerCanUse())
                other.AddOwn(set,true,transform.position);
        }
    }
    private void AddOwn(CombatModifierSet set,bool external,Vector3 receiver)
    {
        if(serverProgress==null)return;
        for(int i=0;i<serverProgress.passiveSlots.Count;i++)
        {
            string id=serverProgress.passiveSlots[i];
            if(!TryGetSkill(id,out _,out var n)||n.skill.kind==SkillKind.Active)continue;
            var tier=n.skill.Tier(Race,serverProgress.Rank(id));
            if(tier==null)continue;
            if(n.skill.kind==SkillKind.Aura&&(!IsAuraActive(i)||!ServerCanUse()))continue;
            if(external&&(n.skill.kind!=SkillKind.Aura||!tier.affectsParty||Vector2.Distance(transform.position,receiver)>tier.auraRadius))continue;
            set.Add(tier.modifiers);
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void CastSlotRpc(int slot, Vector2 target, RpcParams rpc = default)
    {
        if (!RequestAllowed(rpc) || !Ready || !ServerCanUse() || !combat.IsCombatModeActive || stats.CombatStunned.Value) return;
        stats.RefreshEquipmentStats();
        if (slot < 0 || slot >= SkillCatalog.ActiveSlotCount || slot >= serverProgress.activeSlots.Count || !SkillCatalog.Finite(target.x) || !SkillCatalog.Finite(target.y)) return;
        string id = serverProgress.activeSlots[slot];
        if (!TryGetSkill(id, out _, out var node) || node.skill.kind != SkillKind.Active) return;
        var skill = node.skill;
        var tier = skill.Tier(Race, serverProgress.Rank(id));
        if (tier == null || (ExpeditionScenes.IsSafe() && !skill.allowInSafeScenes) ||
            !skill.AllowsWeapon(equipment != null ? equipment.GetEquippedWeaponData() : null))
        { Report("Skill unavailable in this state."); return; }
        double now = Time.timeAsDouble;
        if (nextCast.TryGetValue(id, out double readyTime) && now < readyTime) { Report("Skill on cooldown."); return; }
        var offset = target - (Vector2)transform.position;
        if (!SkillCatalog.Finite(offset.sqrMagnitude)) return;
        var direction = offset.sqrMagnitude > .0001f ? offset.normalized : Vector2.right;
        var point = (Vector2)transform.position + Vector2.ClampMagnitude(offset, Mathf.Clamp(tier.range, .1f, 100f));
        var context = new SkillCastContext(this, skill, tier, direction, point);
        if (tier.effects == null || tier.effects.Length == 0) { Report("No effect configured."); return; }
        try
        {
            foreach (var e in tier.effects)
                if (e == null || e.effect == null || !e.effect.CanExecute(context, e.value))
                { Report("Effect cannot execute."); return; }
        }
        catch (Exception ex) { Debug.LogException(ex, this); Report("Invalid effect configuration."); return; }
        ClampMana();
        float reduction = Mathf.Clamp(stats.CombatModifier(SkillModifierKind.SkillManaCostReductionPercent), 0, 90);
        int cost = Mathf.CeilToInt(Mathf.Clamp(tier.manaCost, 0, 100000) * (1f - reduction / 100f));
        if (cost > 0 && (stats.CurrentMana.Value < cost || !stats.UseMana(cost))) { Report("Not enough mana."); return; }
        double cooldown = Mathf.Clamp(tier.cooldown, .05f, 3600f) *
            (1f - Mathf.Clamp(stats.CombatModifier(SkillModifierKind.SkillCooldownReductionPercent), 0, 50) / 100f);
        nextCast[id] = now + cooldown;
        try
        {
            foreach (var e in tier.effects)
            {
                if (!ServerCanUse()) break;
                e.effect.Execute(context, e.value);
            }
            ClampMana();
            Report("Skill cast.");
            CastFeedbackRpc(slot, (float)cooldown);
        }
        catch (Exception ex) { Debug.LogException(ex, this); Report("Skill effect failed; check Console."); }
    }

    public event Action<int,float> CastFeedback;
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void CastFeedbackRpc(int slot, float cooldown) => CastFeedback?.Invoke(slot, cooldown);

    private void Report(string message)
    {
        if (!IsServer) return;
        // Messages are fixed, short ASCII strings; avoid overflowing the network string.
        if (Encoding.UTF8.GetByteCount(message) > 120) message = "Skill operation rejected; check Console.";
        MessageRpc(new FixedString128Bytes(message));
    }
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void MessageRpc(FixedString128Bytes message) { LastMessage = message.ToString(); }
}
