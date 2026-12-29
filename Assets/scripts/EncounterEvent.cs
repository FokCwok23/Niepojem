using System;
using System.Collections.Generic;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public enum EncounterEventKind { Heal, RestoreMana, ItemGift, Trade }

[Serializable]
public class EncounterEventOutcome
{
    public string title = "Altar of healing";
    public EncounterEventKind kind;
    [Min(1)] public int weight = 1;
    [Min(1)] public int amount = 25;
    public ItemData rewardItem;
    public ItemData costItem;
    [Min(1)] public int costAmount = 1;
}

// Each spawned offer can be claimed once by the party (not once per reconnect).
// A weighted pool chooses the visible offer; the player sees it before committing.
[RequireComponent(typeof(NetworkObject))]
public sealed class EncounterEvent : NetworkBehaviour
{
    [SerializeField] private EncounterEventOutcome[] outcomes = Array.Empty<EncounterEventOutcome>();
    [SerializeField, Min(0.2f)] private float interactionRange = 2f;
    [SerializeField] private TMP_Text prompt;
    public readonly NetworkVariable<FixedString128Bytes> Offer = new();
    public readonly NetworkVariable<bool> Used = new();
    private EncounterEventOutcome chosen;
    private static readonly List<EncounterEvent> active = new();

    public override void OnNetworkSpawn()
    {
        active.Add(this);
        if (IsServer)
        {
            long total = 0;
            foreach (var outcome in outcomes ?? Array.Empty<EncounterEventOutcome>())
                if (Valid(outcome)) total += Mathf.Clamp(outcome.weight, 1, 1000000);
            if (total > 0)
            {
                double roll = UnityEngine.Random.value * total;
                foreach (var outcome in outcomes)
                {
                    if (!Valid(outcome)) continue;
                    chosen = outcome;
                    roll -= Mathf.Clamp(outcome.weight, 1, 1000000);
                    if (roll < 0) break;
                }
            }
            if (chosen == null) Used.Value = true;
            else
            {
                string detail = chosen.kind == EncounterEventKind.Trade ?
                    chosen.costAmount + " " + chosen.costItem.itemName + " → " +
                    chosen.amount + " " + chosen.rewardItem.itemName :
                    chosen.kind == EncounterEventKind.ItemGift ? chosen.amount + " " + chosen.rewardItem.itemName :
                    chosen.kind.ToString() + " +" + chosen.amount;
                string label = chosen.title + "\n" + detail;
                if (System.Text.Encoding.UTF8.GetByteCount(label) > 125) label = detail;
                if (System.Text.Encoding.UTF8.GetByteCount(label) > 125)
                { Used.Value = true; Debug.LogError("[Encounter Event] Offer label too long.", this); }
                else Offer.Value = new FixedString128Bytes(label);
            }
        }
        Offer.OnValueChanged += OnOfferChanged;
        Used.OnValueChanged += OnUsedChanged;
        Refresh();
    }

    private static bool Valid(EncounterEventOutcome o)
    {
        if (o == null || o.amount < 1 || o.amount > 10000 || !Enum.IsDefined(typeof(EncounterEventKind), o.kind)) return false;
        if (o.kind == EncounterEventKind.Heal || o.kind == EncounterEventKind.RestoreMana) return true;
        if (o.rewardItem == null || !ItemDatabase.IsValidItemId(o.rewardItem.itemId)) return false;
        return o.kind != EncounterEventKind.Trade || (o.costItem != null &&
            ItemDatabase.IsValidItemId(o.costItem.itemId) && o.costAmount > 0 && o.costAmount <= 10000);
    }

    private void OnOfferChanged(FixedString128Bytes oldValue, FixedString128Bytes newValue) => Refresh();
    private void OnUsedChanged(bool oldValue, bool newValue) => Refresh();
    private void Refresh()
    {
        if (prompt != null) prompt.text = Used.Value ? "Used" : Offer.Value.ToString() + "\n[W] Interact";
    }

    private void Update()
    {
        if (!IsSpawned || !IsClient || Used.Value ||
            !ExpeditionInteraction.TryLocalInput(this, interactionRange, out var player)) return;
        float distance = Vector2.Distance(player.transform.position, transform.position);
        foreach (var other in active)
        {
            if (other == null || other == this || !other.IsSpawned || other.Used.Value ||
                other.gameObject.scene != gameObject.scene) continue;
            float d = Vector2.Distance(player.transform.position, other.transform.position);
            if (d <= other.interactionRange && (d < distance ||
                (Mathf.Approximately(d, distance) && other.NetworkObjectId < NetworkObjectId))) return;
        }
        TryUseRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void TryUseRpc(RpcParams rpc = default)
    {
        var generator = EncounterMapGenerator.Instance;
        if (!IsSpawned || !IsServer || Used.Value || chosen == null ||
            generator == null || !generator.ArrivalConfirmed || generator.gameObject.scene != gameObject.scene ||
            !ExpeditionInteraction.TryGetPlayer(rpc.Receive.SenderClientId, this, interactionRange, out var player)) return;
        var stats = player.GetComponent<PlayerStats>();
        if (chosen.kind == EncounterEventKind.Heal)
        {
            if (stats.CurrentHealth.Value >= stats.MaxHealth.Value) { ResultRpc("Already at full health.", RpcTarget.Single(player.OwnerClientId, RpcTargetUse.Temp)); return; }
            stats.Heal(chosen.amount);
        }
        else if (chosen.kind == EncounterEventKind.RestoreMana)
        {
            if (stats.CurrentMana.Value >= stats.MaxMana.Value) { ResultRpc("Already at full mana.", RpcTarget.Single(player.OwnerClientId, RpcTargetUse.Temp)); return; }
            stats.RestoreMana(chosen.amount);
        }
        else
        {
            var inventory = player.GetComponent<PlayerInventory>();
            if (inventory == null) return;
            if (!inventory.TryEncounterTrade(chosen.kind == EncounterEventKind.Trade ? chosen.costItem : null,
                chosen.costAmount, chosen.rewardItem, chosen.amount, out string reason))
            {
                ResultRpc(reason == null ? "Inventory unavailable." : reason, RpcTarget.Single(player.OwnerClientId, RpcTargetUse.Temp));
                return;
            }
        }
        Used.Value = true;
    }

    // Only the recipient sees rejection; the shared offer remains usable.
    [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
    private void ResultRpc(string reason, RpcParams rpc = default)
    {
        if (prompt != null && !Used.Value)
        {
            prompt.text = Offer.Value.ToString() + "\n" + reason;
            CancelInvoke(nameof(Refresh));
            Invoke(nameof(Refresh), 3f);
        }
        else Debug.Log("[Encounter Event] " + reason, this);
    }

    public override void OnNetworkDespawn()
    {
        CancelInvoke();
        Offer.OnValueChanged -= OnOfferChanged;
        Used.OnValueChanged -= OnUsedChanged;
        active.Remove(this);
        base.OnNetworkDespawn();
    }
}
