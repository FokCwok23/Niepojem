QUEST BOARD + WORLD OBJECTIVES + HUB NPC RESCUE
===============================================
Install in existing script locations. Replace files with matching names,
add QuestWorldZone.cs. No Canvas regeneration or new NetworkPrefab entry
is required for scene-placed interaction objects or deterministic room zones.

1. Board example
- Create root with QuestNpc and a separate child containing board visuals.
- Assign that child as Visual Root. Interaction Kind = Board.
- NPC ID = board_hub, NPC Name = Quest Board.
- QuestData: Quest Type = Board; Giver NPC ID = board_hub; Turn In NPC ID
  = board_hub. Add an appropriate objective, e.g. DeliverItem.
- Delivery NPC ID = board_hub (or leave it blank; falls back to Turn In).
- Set Repeatable Board Quest and rewards as desired.
- Register QuestData in QuestDatabase. Open with existing F interaction.
- The Board does not offer normal small talk or non-Board quest types.
  Board quests may also use other ordinary NPCs as targets/givers/receivers.

2. Interact example
- Create root with QuestNpc, Interaction Kind = Quest Object.
- NPC ID = lever_ancient; NPC Name = Ancient Lever.
- Assign Visual Root child. Add optional Idle Dialogue.
- QuestData objective: type Interact, Target ID = lever_ancient,
  Required Amount = 1. Configure optional Objective Dialogue and button text.
- The action validates the selected active objective on the host.

3. EnterLocation / ExploreRoom
- Add QuestWorldZone to a scene object or room prefab; configure its
  BoxCollider2D with Is Trigger checked. Set size to cover the entry area.
- Choose Objective Type (EnterLocation or ExploreRoom), Target ID.
- Match type and ID on the QuestData objective (Required Amount = 1).
- Host checks registered players' positions on entry; if entered too early,
  leave and reenter after the objective becomes active.
- Multiple different areas can be represented by separate objectives.
  Generic counters for N distinct randomly generated rooms are not implemented.
  These trigger components do not control special room generation.

4. RescueNPC / HUB station
- Create or use a QuestNpc root, Interaction Kind = NPC.
- Rescue Target = checked; NPC ID must match the RescueNPC objective Target ID.
- To show only while needed: Visibility Quest = the rescue quest,
  Visible From = Active; optionally Hide After Rescue (only when another
  NPC turns the quest in).
- For a station, choose a Hub quest and set the objective Target ID equal
  to HUBStructureData.AssignedNpcId (e.g. npc_upgrader).
- Complete the whole HUB quest. The host checks completed rescue objectives
  after HUBSaveSystem initializes and uses existing CraftingStationState.UnlockNPC.
  The station's NPC visual continues to follow the existing built + unlocked
  rule. Blueprint and construction requirements remain unchanged.
- For personal Main/Destiny rescues, use Visibility Quest on the destination
  NPC. Their progress is personal; they do not unlock shared stations.

5. Tests
Quest Manager -> context menu -> Quest Debug / Test Runtime.
Expected PASS: 71 checks (15 new in-memory logic checks).
Also test with host + client: accept, deliver, use lever, enter zone, rescue,
turn in, revisit HUB, verify station NPC and save after reloading.
These checks were added but not executed by the package author in Unity.
