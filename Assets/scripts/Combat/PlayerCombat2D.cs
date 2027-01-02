using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(NetworkObject), typeof(PlayerStats), typeof(PlayerEquipment))]
[RequireComponent(typeof(InventoryTransitionLock))]
[DisallowMultipleComponent]
public sealed class PlayerCombat2D : NetworkBehaviour
{
    [Header("Input")]
    [SerializeField] private bool holdToAttack = true;
    [SerializeField] private bool blockWhileDashing = false;
    [Header("Attack geometry")]
    [SerializeField] private Vector2 originOffset = new Vector2(0f, .25f);
    [SerializeField] private LayerMask targetLayers = ~0;
    [SerializeField] private LayerMask terrainLayers;
    [SerializeField, Min(.1f)] private float swordWidth = 2f;
    [SerializeField, Min(0f)] private float swordWindup = .12f;
    [SerializeField, Min(0f)] private float bowWindup = .1f;
    [SerializeField, Min(1f)] private float arrowSpeed = 24f;
    [SerializeField] private GameObject defaultArrowPrefab;
    [Header("Local presentation (optional)")]
    [SerializeField] private GameObject swordSlashPrefab;
    [SerializeField] private GameObject lanceThrustPrefab;
    [SerializeField] private Animator bowAnimator;
    [SerializeField] private string bowTrigger = "Attack";
    [SerializeField] private bool debugLog;
    // Server-owned, synchronized to all clients for weapon presentation.
    public readonly NetworkVariable<bool> CombatMode = new(false,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public bool IsCombatModeActive => IsSpawned && CombatMode.Value;
    // Both numeric-key handlers are suppressed on the RMB frame and while awaiting
    // the server's mode change. This prevents a frame-order/latency double action.
    public bool IsHotbarModeTransitioning => IsSpawned && IsOwner &&
        ((Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame) ||
            Time.unscaledTime < hotbarTogglePendingUntil);
    public event System.Action<bool> CombatModeChanged;
    private int combatModeScene = -1;
    private float nextToggleRequest;
    private float localNextToggle;
    private float hotbarTogglePendingUntil;
    private CombatModeOverlay2D modeOverlay;
    private CombatCameraLook2D cameraLook;

    private PlayerSkillBook skills;
    private CharacterStatsPanel statsPanel;
    private PlayerEquipment equipment;
    private PlayerStats stats;
    private InventoryTransitionLock transitionLock;
    private PlayerMovement movement;
    private FloatingSword2D floatingSword;
    private Camera aimCamera;
    private InventoryUI inventoryUI;
    private QuestCanvasView questCanvas;
    private int uiScene = -1;
    private float nextUiLookup;
    private float localNextAttack;
    private float serverNextAttack;
    private float nextServerRequest;
    private Coroutine pendingAttack;
    private readonly List<Collider2D> meleeResults = new List<Collider2D>(32);
    private readonly List<RaycastHit2D> wallResults = new List<RaycastHit2D>(8);
    private readonly HashSet<IDamageable> struck = new HashSet<IDamageable>();

    public event System.Action<WeaponType, Vector2> OnAttackPresented;

    private void Awake()
    {
        equipment = GetComponent<PlayerEquipment>();
        skills = GetComponent<PlayerSkillBook>();
        stats = GetComponent<PlayerStats>();
        transitionLock = GetComponent<InventoryTransitionLock>();
        movement = GetComponent<PlayerMovement>();
        floatingSword = GetComponentInChildren<FloatingSword2D>(true);
    }

    public override void OnNetworkSpawn()
    {
        localNextAttack = 0f;
        serverNextAttack = 0f;
        nextServerRequest = 0f;
        nextToggleRequest = 0f;
        localNextToggle = 0f;
        hotbarTogglePendingUntil = 0f;
        uiScene = -1;
        nextUiLookup = 0f;
        CombatMode.OnValueChanged += OnCombatModeValueChanged;
        if (IsServer)
        {
            CombatMode.Value = false;
            combatModeScene = -1;
            if (terrainLayers.value == 0)
                Debug.LogWarning("[Combat] Terrain Layers is empty. Set it to the same Ground layers as your player.", this);
        }
        // These are plain MonoBehaviours: no additional NGO network components.
        // On an existing prefab the update works immediately, even before optional setup tool.
        if (IsClient && IsOwner)
        {
            modeOverlay = GetComponent<CombatModeOverlay2D>();
            if (modeOverlay == null) modeOverlay = gameObject.AddComponent<CombatModeOverlay2D>();
            cameraLook = GetComponent<CombatCameraLook2D>();
            if (cameraLook == null) cameraLook = gameObject.AddComponent<CombatCameraLook2D>();
        }
        CombatModeChanged?.Invoke(CombatMode.Value);
    }

    private Vector2 Origin => (Vector2)transform.position + originOffset;

    public bool IsModalUIOpen()
    {
        if (PauseMenu.IsPaused || DungeonMapSelectionUI.IsOpen ||
            (skills!=null&&skills.IsAnyPanelOpen) || (statsPanel!=null&&statsPanel.IsOpen)) return true;
        if (inventoryUI != null && inventoryUI.IsOpen) return true;
        if (questCanvas != null && ((questCanvas.journalPanel != null && questCanvas.journalPanel.activeInHierarchy) ||
            (questCanvas.dialoguePanel != null && questCanvas.dialoguePanel.activeInHierarchy))) return true;
        return false;
    }

    public bool IsLocalInputBlocked() =>
        IsModalUIOpen() || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject());

    public bool LocalPresentationAllowed => IsSpawned && IsOwner && IsClient &&
        stats != null && stats.IsInitialized.Value && stats.IsAlive &&
        transitionLock != null && transitionLock.CanModifyInventory && !IsModalUIOpen();

    private void OnCombatModeValueChanged(bool previous, bool current)
    {
        if (IsOwner) hotbarTogglePendingUntil = 0f;
        CombatModeChanged?.Invoke(current);
        if (!current && IsServer && pendingAttack != null)
        {
            StopCoroutine(pendingAttack);
            pendingAttack = null;
        }
    }

    private void Update()
    {
        // Server automatically leaves combat on death, disconnection/transition or a new scene.
        // This runs for remote-owned players too.
        if (IsServer && IsSpawned && CombatMode.Value && !ServerCanContinue(combatModeScene))
        {
            CombatMode.Value = false;
            combatModeScene = -1;
        }
        if (!IsSpawned || !IsOwner || !IsClient || stats == null || !stats.IsInitialized.Value ||
            !stats.IsAlive || transitionLock == null || !transitionLock.CanModifyInventory ||
            equipment == null || !equipment.IsEquipmentInitialized.Value) return;

        int sceneHandle = SceneManager.GetActiveScene().handle;
        if (uiScene != sceneHandle || Time.unscaledTime >= nextUiLookup)
        {
            bool changedScene = uiScene != sceneHandle;
            uiScene = sceneHandle;
            nextUiLookup = Time.unscaledTime + 1f;
            aimCamera = Camera.main;
            if (changedScene || inventoryUI == null)
                inventoryUI = FindFirstObjectByType<InventoryUI>(FindObjectsInactive.Include);
            if (changedScene || questCanvas == null)
                questCanvas = FindFirstObjectByType<QuestCanvasView>(FindObjectsInactive.Include);
            if(changedScene||statsPanel==null)statsPanel=FindFirstObjectByType<CharacterStatsPanel>(FindObjectsInactive.Include);
        }
        if (Mouse.current == null || !Application.isFocused || IsLocalInputBlocked()) return;
        var mouse = Mouse.current;

        // RMB toggles; LMB never implicitly enables mode.
        if (mouse.rightButton.wasPressedThisFrame)
        {
            if (Time.unscaledTime >= localNextToggle && Time.unscaledTime >= hotbarTogglePendingUntil)
            {
                localNextToggle = Time.unscaledTime + .2f;
                hotbarTogglePendingUntil = Time.unscaledTime + 2f;
                RequestCombatModeRpc(!CombatMode.Value);
            }
            return;
        }
        if (!CombatMode.Value || aimCamera == null ||
            (blockWhileDashing && movement != null && movement.IsDashLocked)) return;
        if (!(holdToAttack ? mouse.leftButton.isPressed : mouse.leftButton.wasPressedThisFrame) ||
            Time.time < localNextAttack) return;

        WeaponData weapon = equipment.GetEquippedWeaponData();
        if (!Supported(weapon)) return;
        Ray ray = aimCamera.ScreenPointToRay(mouse.position.ReadValue());
        Plane plane = new Plane(Vector3.forward, transform.position);
        if (!plane.Raycast(ray, out float distance)) return;
        Vector2 direction = (Vector2)ray.GetPoint(distance) - Origin;
        if (direction.sqrMagnitude < .0001f) return;
        localNextAttack = Time.time + .12f;
        RequestAttackRpc(direction.normalized);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestCombatModeRpc(bool desired, RpcParams rpc = default)
    {
        if (!IsServer || !IsSpawned || rpc.Receive.SenderClientId != OwnerClientId ||
            Time.unscaledTime < nextToggleRequest) return;
        nextToggleRequest = Time.unscaledTime + .15f;
        if (!desired)
        {
            CombatMode.Value = false;
            combatModeScene = -1;
            return;
        }
        int sceneHandle = SceneManager.GetActiveScene().handle;
        if (!ServerCanContinue(sceneHandle) || equipment == null || !equipment.IsEquipmentInitialized.Value) return;
        combatModeScene = sceneHandle;
        CombatMode.Value = true;
    }

    private static bool Supported(WeaponData weapon) => weapon != null &&
        (int)weapon.weaponType>=0&&(int)weapon.weaponType<=5;
    private float Cooldown(WeaponData weapon) => CombatHitRules2D.Finite(weapon.attackSpeed)
        ? Mathf.Clamp(weapon.GetAttackCooldown()/(1+Mathf.Max(0,stats.AttackSpeed.Value)/100f), .08f, 60f) : 1f;

    // All damage, resource costs, cooldown, projectile origins and target selection are authoritative.
    internal bool ServerCanContinue(int sceneHandle)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || nm.ShutdownInProgress || !IsServer || !IsSpawned || !isActiveAndEnabled || stats == null || !stats.IsInitialized.Value || !stats.IsAlive ||
            transitionLock == null || !transitionLock.CanModifyInventory ||
            DungeonPortal.EntryInProgress || HubReturnPortal.ReturnInProgress ||
            SafeLocationTravel.IsPlayerTraveling(OwnerClientId) || (SessionManager.Instance != null && SessionManager.Instance.IsLeaving))
            return false;
        Scene scene = SceneManager.GetActiveScene();
        if (scene.handle != sceneHandle || !ExpeditionScenes.IsGameplay(scene.name)) return false;
        if (scene.name == ExpeditionScenes.Dungeon)
            return RoomManager.Instance != null && RoomManager.Instance.GenerationComplete;
        if (scene.name == ExpeditionScenes.Encounter)
            return EncounterMapGenerator.Instance != null && EncounterMapGenerator.Instance.ArrivalConfirmed;
        return true;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestAttackRpc(Vector2 aim, RpcParams rpc = default)
    {
        if (rpc.Receive.SenderClientId != OwnerClientId || !IsServer || !IsSpawned ||
            Time.unscaledTime < nextServerRequest) return;
        nextServerRequest = Time.unscaledTime + .035f;
        if (!CombatMode.Value || stats.CombatStunned.Value || Time.time < serverNextAttack || pendingAttack != null ||
            !CombatHitRules2D.Finite(aim.x) || !CombatHitRules2D.Finite(aim.y) ||
            aim.sqrMagnitude < .01f || aim.sqrMagnitude > 4f) return;
        int sceneHandle = SceneManager.GetActiveScene().handle;
        if (!ServerCanContinue(sceneHandle) || equipment == null || !equipment.IsEquipmentInitialized.Value) return;

        var weapon = equipment.GetEquippedWeaponData();
        var item = equipment.GetEquippedWeapon();
        if (!Supported(weapon) || item == null || string.IsNullOrEmpty(item.instanceId) ||
            !CombatHitRules2D.Finite(weapon.attackRange) || weapon.attackRange <= 0f) return;
        float range = Mathf.Clamp(weapon.attackRange, .1f, 100f);
        stats.RefreshEquipmentStats();
        if(stats.CombatStunned.Value)return;
        GameObject arrow = null;
        if (!weapon.IsMelee)
        {
            arrow = weapon.projectilePrefab != null ? weapon.projectilePrefab : defaultArrowPrefab;
            if (arrow == null || arrow.GetComponent<NetworkObject>() == null ||
                arrow.GetComponent<NetworkTransform>() == null || arrow.GetComponent<CombatArrow2D>() == null)
            {
                if (debugLog) Debug.LogWarning("[Combat] Ranged weapon requires a projectile prefab with NetworkObject, NetworkTransform and CombatArrow2D.");
                serverNextAttack = Time.time + .5f;
                return;
            }
        }

        // Basic attacks never spend stamina. WeaponData.staminaCost remains for future skills.
        int mana = Mathf.Max(0, weapon.manaCost);
        if (stats.CurrentMana.Value < mana) return;
        float criticalChance = Mathf.Clamp((CombatHitRules2D.Finite(weapon.criticalChance)?weapon.criticalChance:0)+stats.CriticalChance.Value,0,100);
        float criticalMultiplier = Mathf.Clamp((CombatHitRules2D.Finite(weapon.criticalMultiplier)?weapon.criticalMultiplier:1)+stats.CriticalDamage.Value/100f,1,100);
        bool critical = criticalChance >= 100f || (criticalChance > 0f && UnityEngine.Random.value * 100f < criticalChance);
        int shots=weapon.IsMelee?1:Mathf.Clamp(weapon.projectilesPerAttack,1,8);
        float itemMultiplier=item.GetTotalMultiplier();
        if(!CombatHitRules2D.Finite(itemMultiplier)||itemMultiplier<=0)return;
        var parts=weapon.BuildDamageParts(stats.GetTotalStats(),stats,Mathf.Clamp(itemMultiplier,0,100)*(critical?criticalMultiplier:1)/(weapon.splitVolleyDamage?shots:1));
        var hit = new DamageInfo(parts,gameObject,critical);
        if(hit.amount<=0||!CombatHitRules2D.Finite(hit.amount))return;
        Vector2 direction=aim.normalized;
        hit.knockback=direction*Mathf.Clamp(CombatHitRules2D.Finite(weapon.knockback)?weapon.knockback:0,0,30);

        if (mana > 0 && !stats.UseMana(mana)) return;
        float cooldown = Cooldown(weapon);
        float configuredWindup = weapon.IsMelee ? swordWindup : bowWindup;
        float windup = Mathf.Clamp(CombatHitRules2D.Finite(configuredWindup) ? configuredWindup : .1f,
            0f, cooldown * .8f);
        // Keep a minimum wait so the coroutine cannot finish before assignment.
        windup = Mathf.Max(.001f, windup);
        serverNextAttack = Time.time + cooldown;
        if (debugLog) Debug.Log($"[Combat] {weapon.weaponType}: {hit.amount:0.##}, cooldown {cooldown:0.##}, crit {critical}", this);
        PresentAttackRpc(weapon.weaponType, direction, cooldown);
        float width=weapon.meleeWidth>0?weapon.meleeWidth:weapon.weaponType==WeaponType.Lance?swordWidth*.32f:swordWidth;
        float speed=CombatHitRules2D.Finite(weapon.projectileSpeed)&&weapon.projectileSpeed>0?weapon.projectileSpeed:arrowSpeed;
        pendingAttack = StartCoroutine(ResolveAttack(weapon.weaponType, item.instanceId, arrow,
            direction, range, hit, windup, sceneHandle, width,speed,shots,CombatHitRules2D.Finite(weapon.projectileSpreadDegrees)?Mathf.Clamp(weapon.projectileSpreadDegrees,0,50):0));
    }

    private IEnumerator ResolveAttack(WeaponType type, string weaponInstanceId, GameObject arrow,
        Vector2 direction, float range, DamageInfo hit, float windup, int sceneHandle,float width,float speed,int shots,float spread)
    {
        yield return new WaitForSeconds(windup);
        pendingAttack = null;
        if (!CombatMode.Value || !ServerCanContinue(sceneHandle) || stats.CombatStunned.Value) yield break;
        // A weapon swap during windup cancels the queued attack, rather than producing a free hit.
        var now = equipment.GetEquippedWeapon();
        if (now == null || now.instanceId != weaponInstanceId) yield break;
        if (type == WeaponType.Sword || type==WeaponType.Lance) ResolveSword(direction, range, hit,width,type);
        else for(int i=0;i<shots;i++)
        {
            float angle=shots==1?0:Mathf.Lerp(-spread/2,spread/2,(float)i/(shots-1));
            Vector2 aim=Quaternion.Euler(0,0,angle)*direction;
            SpawnArrow(arrow,aim,range,hit,sceneHandle,speed,targetLayers,terrainLayers);
        }
    }

    private void ResolveSword(Vector2 direction, float range, DamageInfo hit,float configuredWidth,WeaponType type)
    {
        Vector2 origin = Origin;
        float width = Mathf.Clamp(CombatHitRules2D.Finite(configuredWidth)?configuredWidth:1,.1f,10f);
        float angle = Mathf.Atan2(direction.y,direction.x) * Mathf.Rad2Deg;
        // Positioned in the aim direction, starting at player's attack origin.
        Vector2 center = origin + direction * range * .5f;
        var filter = new ContactFilter2D();
        filter.SetLayerMask(targetLayers); filter.useTriggers = true;
        meleeResults.Clear(); struck.Clear();
        Physics2D.OverlapBox(center, new Vector2(range,width), angle, filter, meleeResults);
        foreach (var collider in meleeResults)
        {
            if (!CombatHitRules2D.TryTarget(collider, gameObject, out var target) || struck.Contains(target)) continue;
            if (WallBetween(origin, collider.ClosestPoint(origin))) continue;
            struck.Add(target);
            target.TakeDamage(hit);
        }
        ShowMeleeRpc(type,origin, direction, range, width);
    }

    private bool WallBetween(Vector2 from, Vector2 to)
    {
        if (terrainLayers.value == 0 || (to-from).sqrMagnitude < .0001f) return false;
        var filter = new ContactFilter2D(); filter.SetLayerMask(terrainLayers); filter.useTriggers = false;
        wallResults.Clear();
        Physics2D.Linecast(from, to, filter, wallResults);
        foreach (var wall in wallResults)
            if (CombatHitRules2D.IsTerrain(wall.collider, terrainLayers)) return true;
        return false;
    }

    public bool ValidProjectile(GameObject prefab) => prefab!=null&&prefab.GetComponent<NetworkObject>()!=null&&
        prefab.GetComponent<NetworkTransform>()!=null&&prefab.GetComponent<CombatArrow2D>()!=null;
    public GameObject DefaultProjectile => defaultArrowPrefab;
    public void SpawnSkillProjectile(GameObject prefab,Vector2 aim,float range,float speed,DamageInfo hit,LayerMask targets,LayerMask terrain,
        CombatStatusDefinition status=null,float statusMagnitude=1)
    {
        if(!IsServer||!ServerCanContinue(SceneManager.GetActiveScene().handle)||!ValidProjectile(prefab))return;
        SpawnArrow(prefab,aim,range,hit,SceneManager.GetActiveScene().handle,speed,targets,terrain,status,statusMagnitude);
    }
    private void SpawnArrow(GameObject prefab, Vector2 direction, float range, DamageInfo hit, int sceneHandle,
        float flightSpeed,LayerMask targets,LayerMask terrain,CombatStatusDefinition status=null,float statusMagnitude=1)
    {
        if (prefab == null) return;
        GameObject arrow = null;
        try
        {
            var origin = Origin;
            float angle = Mathf.Atan2(direction.y,direction.x) * Mathf.Rad2Deg;
            arrow = Instantiate(prefab, new Vector3(origin.x,origin.y,transform.position.z), Quaternion.Euler(0,0,angle));
            var projectile = arrow.GetComponent<CombatArrow2D>();
            var net = arrow.GetComponent<NetworkObject>();
            projectile.Initialize(this, direction, Mathf.Clamp(flightSpeed,1f,100f), range,
                hit,targets,terrain,sceneHandle,status,statusMagnitude);
            net.Spawn(true);
            if (!net.IsSpawned) Destroy(arrow);
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[Combat] Arrow spawn failed. Check GameNetworkPrefabs. " + exception, this);
            if (arrow != null)
            {
                var net = arrow.GetComponent<NetworkObject>();
                if (net != null && net.IsSpawned) net.Despawn(true);
                else Destroy(arrow);
            }
        }
    }

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void PresentAttackRpc(WeaponType style, Vector2 aim, float duration)
    {
        if (IsOwner) localNextAttack = Time.time + Mathf.Max(.08f,duration - .03f);
        if (style == WeaponType.Sword && floatingSword != null)
            floatingSword.PlayCombatAnimation(aim, duration);
        if (style != WeaponType.Sword && style != WeaponType.Lance && bowAnimator != null && !string.IsNullOrEmpty(bowTrigger))
        {
            foreach (var parameter in bowAnimator.parameters)
                if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.name == bowTrigger)
                { bowAnimator.SetTrigger(bowTrigger); break; }
        }
        OnAttackPresented?.Invoke(style,aim);
    }

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void ShowMeleeRpc(WeaponType type,Vector2 origin, Vector2 aim, float range, float width)
    {
        var prefab=type==WeaponType.Lance?lanceThrustPrefab:swordSlashPrefab;
        if (prefab == null || prefab.GetComponentInChildren<NetworkObject>(true) != null) return;
        Vector2 center = origin + aim * range * .5f;
        float angle = Mathf.Atan2(aim.y,aim.x)*Mathf.Rad2Deg;
        var effect = Instantiate(prefab, new Vector3(center.x, center.y, transform.position.z),
            Quaternion.Euler(0,0,angle));
        effect.transform.localScale = new Vector3(range,width,1f);
        Destroy(effect,.16f);
    }

    public override void OnNetworkDespawn()
    {
        CombatMode.OnValueChanged -= OnCombatModeValueChanged;
        if (modeOverlay != null) modeOverlay.ResetPresentation();
        if (cameraLook != null) cameraLook.RestoreCamera();
        CombatModeChanged?.Invoke(false);
        StopAllCoroutines();
        pendingAttack = null;
        meleeResults.Clear(); wallResults.Clear(); struck.Clear();
        base.OnNetworkDespawn();
    }
}
