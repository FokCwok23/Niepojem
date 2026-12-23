using System;
using UnityEngine;

// Global label templates; these are serialized directly on QuestCanvasView.
// Static tab and close buttons continue to use their existing TMP label objects.
[Serializable]
public class QuestButtonTexts
{
    [Header("Conversation")]
    public string talk = "Talk";
    public string legacyChat = "Chat";
    public string back = "Back";
    public string leave = "Leave";
    public string next = "Continue";
    public string finish = "Finish";
    public string claimReward = "Claim reward";

    [Header("Quest Offer")]
    [Tooltip("Available token: {quest}.")]
    public string newQuest = "[Quest] {quest} (New)";
    [Tooltip("Available token: {quest}.")]
    public string acceptQuest = "Accept — {quest}";
    [Tooltip("Available token: {quest}.")]
    public string declineQuest = "Decline";

    [Header("Quest Objective Dialogue")]
    [Tooltip("Available tokens: {quest}, {objective}.")]
    public string objective = "[Quest] {quest}";
    [Tooltip("Used when several TalkToNPC objectives are available. Tokens: {quest}, {objective}.")]
    public string multipleObjectives = "[Quest] {quest} — {objective}";
    [Tooltip("Available tokens: {quest}, {objective}.")]
    public string finishObjective = "[Quest] {quest} (End)";

    [Header("Item Delivery")]
    [Tooltip("Available tokens: {quest}, {objective}, {item}, {amount}.")]
    public string delivery = "[Quest] {quest} (Deliver {amount} × {item})";
    [Tooltip("Available tokens: {quest}, {objective}, {item}, {amount}.")]
    public string confirmDelivery = "Deliver {amount} × {item}";

    [Header("Quest Completion")]
    [Tooltip("Available token: {quest}.")]
    public string turnInQuest = "[Quest] {quest} (Turn in)";
    [Tooltip("Available token: {quest}.")]
    public string completeQuest = "Complete — {quest}";

    [Header("Quest Board")]
    [Tooltip("Tokens: {quest}, {status}.")]
    public string boardActive = "[Quest] {quest} ({status})";
    [Tooltip("Tokens: {key}, {npc}.")]
    public string boardPrompt = "[{key}] Open {npc}";

    [Header("Quest World Interaction")]
    [Tooltip("Tokens: {key}, {npc}.")]
    public string interactPrompt = "[{key}] Interact with {npc}";
    [Tooltip("Tokens: {quest}, {objective}.")]
    public string interactObjective = "[Quest] {quest} (Interact)";
    [Tooltip("Tokens: {quest}, {objective}.")]
    public string finishInteractObjective = "Interact";
    [Tooltip("Tokens: {quest}, {objective}.")]
    public string rescueObjective = "[Quest] {quest} (Rescue)";
    [Tooltip("Tokens: {quest}, {objective}.")]
    public string finishRescueObjective = "Rescue";

    [Header("Other")]
    [Tooltip("Quest list button title. Available tokens: {quest}, {status}.")]
    public string journalEntry = "{quest}";
    [Tooltip("Interaction prompt. Available tokens: {key}, {npc}.")]
    public string interactionPrompt = "[{key}] Talk to {npc}";
}
