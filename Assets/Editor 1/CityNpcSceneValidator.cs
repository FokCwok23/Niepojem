#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Read-only validation of the open scene. Duplicate logical NPC IDs are
// rejected within ONE scene; the same ID in a different scene is allowed.
public static class CityNpcSceneValidator
{
    [MenuItem("Tools/City/3 Validate active scene and NPCs")]
    private static void Validate()
    {
        Scene scene = SceneManager.GetActiveScene();
        int errors = 0, warnings = 0, npcCount = 0, portalCount = 0, spawnerCount = 0;
        var ids = new Dictionary<string, QuestNpc>(System.StringComparer.Ordinal);

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (QuestNpc npc in root.GetComponentsInChildren<QuestNpc>(true))
            {
                npcCount++;
                if (!npc.IsConfigured || !ItemDatabase.IsValidItemId(npc.npcId))
                {
                    Debug.LogError("[City NPC] Invalid QuestNpc ID, name, range, or Visual Root.", npc);
                    errors++;
                }
                else if (ids.TryGetValue(npc.npcId, out QuestNpc prior))
                {
                    Debug.LogError("[City NPC] Duplicate NPC ID in " + scene.name + ": " +
                        npc.npcId + " (also " + prior.name + ")", npc);
                    errors++;
                }
                else ids.Add(npc.npcId, npc);

                if (!npc.gameObject.activeInHierarchy)
                {
                    Debug.LogWarning("[City NPC] Keep the NPC root active. Only Visual Root is toggled per player.", npc);
                    warnings++;
                }

                if (npc.visualRoot != null)
                {
                    if (npc.visualRoot.GetComponentInChildren<NetworkObject>(true) != null ||
                        npc.visualRoot.GetComponentInChildren<QuestNpc>(true) != null)
                    {
                        Debug.LogError("[City NPC] Visual Root must not contain NetworkObject or QuestNpc.", npc);
                        errors++;
                    }

                    foreach (Collider2D collider in npc.visualRoot.GetComponentsInChildren<Collider2D>(true))
                    {
                        Debug.LogWarning("[City NPC] Collider under local Visual Root: do not use it for server-authoritative gameplay.", collider);
                        warnings++;
                    }
                }
            }

            foreach (CityPortal portal in root.GetComponentsInChildren<CityPortal>(true))
            {
                portalCount++;
                if (!ExpeditionScenes.IsSafe(scene.name) ||
                    portal.GetComponent<PortalReadySystem>() == null ||
                    portal.GetComponent<NetworkObject>() == null ||
                    portal.GetComponent<DungeonPortal>() != null ||
                    portal.GetComponent<HubReturnPortal>() != null)
                {
                    Debug.LogError("[City NPC] CityPortal needs only the new CityPortal + PortalReadySystem + NetworkObject, in a safe scene.", portal);
                    errors++;
                }
            }

            foreach (PlayerSpawner spawner in root.GetComponentsInChildren<PlayerSpawner>(true))
            {
                if (!spawner.gameObject.activeInHierarchy) continue;
                spawnerCount++;
                SerializedProperty spawn = new SerializedObject(spawner).FindProperty("spawnPoint");
                if (spawn != null && spawn.objectReferenceValue == null)
                {
                    Debug.LogError("[City NPC] PlayerSpawner has no Spawn Point.", spawner);
                    errors++;
                }
            }

            if (scene.name == ExpeditionScenes.City)
            {
                foreach (HUBSaveSystem hub in root.GetComponentsInChildren<HUBSaveSystem>(true))
                {
                    Debug.LogError("[City NPC] Do not add HUBSaveSystem to City. The host HUB owns that data.", hub);
                    errors++;
                }
                foreach (RoomManager rooms in root.GetComponentsInChildren<RoomManager>(true))
                {
                    Debug.LogError("[City NPC] City is a fixed scene, not a generated dungeon. Remove RoomManager.", rooms);
                    errors++;
                }
            }
        }

        if (ExpeditionScenes.IsSafe(scene.name))
        {
            if (!ExpeditionScenes.TryGetSafeDestination(scene.name, out string destination) ||
                !ExpeditionScenes.IsInBuild(destination) || !ExpeditionScenes.IsInBuild(scene.name))
            {
                Debug.LogError("[City NPC] Add both MapaHUB and City to Build Profiles exactly once.");
                errors++;
            }
            if (portalCount != 1)
            {
                Debug.LogWarning("[City NPC] Recommended: one CityPortal in each safe scene; found " + portalCount + ".");
                warnings++;
            }
            if (spawnerCount != 1)
            {
                Debug.LogWarning("[City NPC] Recommended: one enabled PlayerSpawner in each safe scene; found " + spawnerCount + ".");
                warnings++;
            }
        }

        Debug.Log($"[City NPC] {scene.name}: {npcCount} NPCs, {errors} errors, {warnings} warnings. Validation did not modify the scene.");
    }
}
#endif
