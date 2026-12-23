using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Add ONE to each dungeon scene, never the HUB or a permanent town.
// Its scene lifetime defines one expedition. It survives player despawns,
// but is destroyed on unloading the map, so a new visit creates a fresh ledger.
[DisallowMultipleComponent]
public class SmallTalkDungeonScope : MonoBehaviour
{
    private readonly HashSet<string> serverClaims = new HashSet<string>(StringComparer.Ordinal);
    private readonly HashSet<string> localClaims = new HashSet<string>(StringComparer.Ordinal);

    public static SmallTalkDungeonScope FindForScene(Scene scene)
    {
        SmallTalkDungeonScope scope = null;
        foreach (SmallTalkDungeonScope candidate in
            FindObjectsByType<SmallTalkDungeonScope>(FindObjectsSortMode.None))
        {
            if (candidate.gameObject.scene != scene || !candidate.isActiveAndEnabled)
                continue;
            if (scope != null)
                return null; // Reject ambiguous configuration.
            scope = candidate;
        }
        return scope;
    }

    private static string Key(string characterId, string claimKey)
    {
        return characterId + "|" + claimKey;
    }

    internal bool HasServerClaim(string characterId, string claimKey)
    {
        return serverClaims.Contains(Key(characterId, claimKey));
    }

    internal void RecordServerClaim(string characterId, string claimKey)
    {
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            serverClaims.Add(Key(characterId, claimKey));
    }

    public bool HasLocalClaim(string characterId, string claimKey)
    {
        return localClaims.Contains(Key(characterId, claimKey));
    }

    internal void RecordLocalClaim(string characterId, string claimKey)
    {
        localClaims.Add(Key(characterId, claimKey));
    }
}
