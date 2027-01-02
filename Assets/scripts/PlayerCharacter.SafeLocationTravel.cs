using System.Collections;
using Unity.Collections;
using Unity.Netcode.Components;
using Unity.Cinemachine;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Pre-travel save using the existing exact, locked safe-area inventory save.
// This never creates, consumes or clears a dungeon save marker.
public partial class PlayerCharacter
{
    // 0 = HUB, 1 = City. Valid only while the shared safe session is active.
    public readonly NetworkVariable<byte> SafeAreaLocation = new(0,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private ulong localSavedTravelToken;
    private ulong localWarpToken;
    private Rigidbody2D warpBody;
    private RigidbodyConstraints2D previousWarpConstraints;
    private string travelFeedback = "";
    private float travelFeedbackUntil;
    public bool LocalSafeTravelPending => localSafeTravelToken != 0 || localSavedTravelToken != 0 || localWarpToken != 0;
    public string LocalSafeTravelFeedback => Time.unscaledTime < travelFeedbackUntil ? travelFeedback : "";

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
        if (!IsServer || !IsSpawned || !SafeLocationTravel.IsPlayerTraveling(OwnerClientId))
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
            SafeLocationTravel.SceneForPlayer(this).name == source &&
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
        localSavedTravelToken = saved ? token : 0;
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
        if (IsOwner && (localSafeTravelToken == token || localSavedTravelToken == token))
            ResetSafeTravelSave();
    }

    private void ResetSafeTravelSave()
    {
        if (localWarpToken != 0) ReleaseIndividualWarp();
        if (localSafeTravelRoutine != null)
            StopCoroutine(localSafeTravelRoutine);
        localSafeTravelRoutine = null;
        localSafeTravelToken = 0;
        localSavedTravelToken = 0;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ConfirmSafeTravelSaveRpc(ulong token, bool saved, ulong revision,
        int capacity, FixedString128Bytes hash, RpcParams rpc = default)
    {
        if (!IsServer || !IsSpawned || rpc.Receive.SenderClientId != OwnerClientId)
            return;
        SafeLocationTravel.ReceiveSave(this, token, saved, revision, capacity, hash);
    }

    internal void RequestIndividualWarp(ulong token, string source, string destination, Vector3 arrival)
    {
        if (IsServer && IsSpawned && SafeLocationTravel.IsPlayerTraveling(OwnerClientId))
            IndividualWarpRpc(token, new FixedString64Bytes(source), new FixedString64Bytes(destination), arrival);
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void IndividualWarpRpc(ulong token, FixedString64Bytes source,
        FixedString64Bytes destination, Vector3 arrival)
    {
        if (!IsOwner || !IsSpawned) return;
        Scene target = SceneManager.GetSceneByName(destination.ToString());
        var netTransform = GetComponent<NetworkTransform>();
        bool ok = localSavedTravelToken == token && token != 0 &&
            transitionLock != null && transitionLock.IsLocked.Value &&
            SafeLocationTravel.SceneForPlayer(this).name == source.ToString() &&
            target.IsValid() && target.isLoaded && ExpeditionScenes.IsSafe(target.name) &&
            netTransform != null;
        if (!ok) { ConfirmIndividualWarpRpc(token, false); return; }

        Vector3 delta = arrival - transform.position;
        try
        {
            localWarpToken = token;
            warpBody = GetComponent<Rigidbody2D>();
            if (warpBody != null)
            {
                previousWarpConstraints = warpBody.constraints;
                warpBody.linearVelocity = Vector2.zero;
                warpBody.angularVelocity = 0f;
                warpBody.position = arrival;
                warpBody.constraints |= RigidbodyConstraints2D.FreezePosition;
            }
            // Existing player spawner uses an owner-authoritative NetworkTransform.
            netTransform.Teleport(arrival, transform.rotation, transform.localScale);
            Physics2D.SyncTransforms();

            foreach (var rig in FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
                if (rig.Follow == transform || (rig.Follow != null && rig.Follow.IsChildOf(transform)))
                    rig.OnTargetObjectWarped(rig.Follow, delta);

            ConfirmIndividualWarpRpc(token, true);
        }
        catch (System.Exception exception)
        {
            Debug.LogException(exception, this);
            ConfirmIndividualWarpRpc(token, false);
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ConfirmIndividualWarpRpc(ulong token, bool accepted, RpcParams rpc = default)
    {
        if (IsServer && IsSpawned && rpc.Receive.SenderClientId == OwnerClientId)
            SafeLocationTravel.ReceiveWarp(this, token, accepted);
    }

    internal void FinishIndividualTravel(ulong token, bool success, string reason)
    {
        if (!IsServer || !IsSpawned) return;
        string message = reason ?? "";
        if (System.Text.Encoding.UTF8.GetByteCount(message) > 125) message = "Travel cancelled.";
        FinishIndividualTravelRpc(token, success, new FixedString128Bytes(message));
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void FinishIndividualTravelRpc(ulong token, bool success, FixedString128Bytes reason)
    {
        if (!IsOwner) return;
        if (localWarpToken == token)
        {
            ReleaseIndividualWarp();
        }
        if (localSafeTravelToken == token || localSavedTravelToken == token)
            ResetSafeTravelSave();
        if (!success) SetLocalTravelFeedback(reason.ToString());
    }

    internal void ReportIndividualTravel(string reason)
    {
        if (!IsServer || !IsSpawned) return;
        string message = reason ?? "Travel unavailable.";
        if (System.Text.Encoding.UTF8.GetByteCount(message) > 125) message = "Travel unavailable.";
        IndividualTravelFeedbackRpc(new FixedString128Bytes(message));
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void IndividualTravelFeedbackRpc(FixedString128Bytes message) => SetLocalTravelFeedback(message.ToString());

    private void SetLocalTravelFeedback(string message)
    {
        travelFeedback = message;
        travelFeedbackUntil = Time.unscaledTime + 2f;
    }

    private void ReleaseIndividualWarp()
    {
        if (warpBody != null)
        {
            warpBody.constraints = previousWarpConstraints;
            warpBody.linearVelocity = Vector2.zero;
            warpBody.angularVelocity = 0f;
        }
        warpBody = null;
        localWarpToken = 0;
    }
}
