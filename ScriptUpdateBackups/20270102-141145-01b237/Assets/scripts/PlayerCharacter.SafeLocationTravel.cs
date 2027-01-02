using System.Collections;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Pre-travel save using the existing exact, locked safe-area inventory save.
// This never creates, consumes or clears a dungeon save marker.
public partial class PlayerCharacter
{
    private Coroutine localSafeTravelRoutine;
    private ulong localSafeTravelToken;

    internal bool TryGetSafeTravelSnapshot(out ulong revision, out int capacity,
        out FixedString128Bytes hash)
    {
        revision = 0;
        capacity = 0;
        hash = default;
        return IsServer && IsSpawned && inventorySynchronization != null &&
            inventorySynchronization.TryGetTransitionSnapshot(out revision, out capacity, out hash);
    }

    internal bool MatchesSafeTravelSnapshot(ulong revision, int capacity, FixedString128Bytes hash)
    {
        return IsServer && IsSpawned && inventorySynchronization != null &&
            inventorySynchronization.MatchesServerSnapshot(revision, capacity, hash);
    }

    internal void RequestSafeTravelSave(ulong token, string source, ulong revision,
        int capacity, FixedString128Bytes hash)
    {
        if (!IsServer || !IsSpawned || !SafeLocationTravel.IsLoading)
            return;
        SaveForSafeTravelRpc(token, new FixedString64Bytes(source), revision, capacity, hash);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void SaveForSafeTravelRpc(ulong token, FixedString64Bytes source,
        ulong revision, int capacity, FixedString128Bytes hash)
    {
        if (!IsOwner || !IsSpawned || token == 0)
            return;

        ResetSafeTravelSave();
        localSafeTravelToken = token;
        localSafeTravelRoutine = StartCoroutine(SaveForSafeTravelRoutine(
            token, source.ToString(), revision, capacity, hash));
    }

    private IEnumerator SaveForSafeTravelRoutine(ulong token, string source,
        ulong revision, int capacity, FixedString128Bytes hash)
    {
        // Give the owner's lock and confirmed inventory revision time to arrive.
        // On host the RPC itself is synchronous, so always yield first.
        yield return null;
        bool saved = false;
        bool sawLock = false;
        float deadline = Time.realtimeSinceStartup + 15f;
        float nextAttempt = 0f;
        while (IsOwner && IsSpawned && localSafeTravelToken == token &&
            Time.realtimeSinceStartup < deadline &&
            ExpeditionScenes.IsSafe(source) &&
            SceneManager.GetActiveScene().name == source &&
            playerStats != null && playerStats.IsAlive)
        {
            bool locked = transitionLock != null && transitionLock.IsLocked.Value;
            if (sawLock && !locked) break;
            sawLock |= locked;
            if (locked && inventorySynchronization != null &&
                inventorySynchronization.MatchesLocalSnapshot(revision, capacity, hash) &&
                Time.realtimeSinceStartup >= nextAttempt)
            {
                nextAttempt = Time.realtimeSinceStartup + 1f;
                try { saved = SaveHubResources(revision, capacity, hash); }
                catch (System.Exception exception) { Debug.LogException(exception, this); }
                if (saved) break;
            }
            yield return null;
        }

        if (localSafeTravelToken != token) yield break;
        localSafeTravelRoutine = null;
        localSafeTravelToken = 0;
        if (IsOwner && IsSpawned)
            ConfirmSafeTravelSaveRpc(token, saved, revision, capacity, hash);
    }

    internal void CancelSafeTravelSave(ulong token)
    {
        if (IsServer && IsSpawned)
            CancelSafeTravelSaveRpc(token);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void CancelSafeTravelSaveRpc(ulong token)
    {
        if (IsOwner && localSafeTravelToken == token)
            ResetSafeTravelSave();
    }

    private void ResetSafeTravelSave()
    {
        if (localSafeTravelRoutine != null)
            StopCoroutine(localSafeTravelRoutine);
        localSafeTravelRoutine = null;
        localSafeTravelToken = 0;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ConfirmSafeTravelSaveRpc(ulong token, bool saved, ulong revision,
        int capacity, FixedString128Bytes hash, RpcParams rpc = default)
    {
        if (!IsServer || !IsSpawned || rpc.Receive.SenderClientId != OwnerClientId)
            return;
        SafeLocationTravel.ReceiveSave(this, token, saved, revision, capacity, hash);
    }
}
