using UnityEngine;
using Unity.Netcode;
using UnityEngine.SceneManagement;

public static class CombatHitRules2D
{
    public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    // Explicitly restricted to NPC enemies and training dummies. No PvP.
    public static bool TryTarget(Collider2D collider, GameObject attacker, out IDamageable target)
    {
        target = null;
        if (collider == null || attacker == null) return false;
        var mob = collider.GetComponentInParent<Mob2D>();
        if (mob != null && mob.IsSpawned && !mob.IsDead && mob.gameObject != attacker &&
            mob.gameObject.scene == SceneManager.GetActiveScene())
        {
            // Only training dummies are attackable in safe locations.
            if (!ExpeditionScenes.IsDungeon()) return false;
            target = mob;
            return true;
        }
        var dummy = collider.GetComponentInParent<CombatTargetDummy>();
        if (dummy != null && dummy.IsSpawned && dummy.gameObject.scene == SceneManager.GetActiveScene())
        {
            target = dummy;
            return true;
        }
        return false;
    }

    public static bool LayerInMask(int layer, LayerMask mask) => (mask.value & (1 << layer)) != 0;

    // Terrain-only mask. Ignore triggers; enemies should not be in the terrain mask.
    public static bool IsTerrain(Collider2D collider, LayerMask mask) =>
        collider != null && !collider.isTrigger && LayerInMask(collider.gameObject.layer, mask) &&
        collider.GetComponentInParent<PlayerStats>() == null &&
        collider.GetComponentInParent<Mob2D>() == null &&
        collider.GetComponentInParent<CombatTargetDummy>() == null;
}
