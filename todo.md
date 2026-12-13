# Traffic, Lanes & Markings (TLM) — TODO

Plan for turning this fork of *Town Road Lane* into **Traffic, Lanes & Markings (TLM)**: one Cities: Skylines II mod that covers what TM:PE, Hide Crosswalks and Intersection Marking Tool (IMT) did in CS1.

Written 2026-12-10. Research only; no code has been changed for this plan.

**Legend**

- `[V]` verified this session (read from this repo, from the linked page, or the name exists in `Game.dll` 1.7.0f1 metadata).
- `[?]` from memory or inference. Confirm in a decompile or the source before writing code against it.
- "Where" paths are relative to the repo root and use today's (pre-rebrand) names.
  - Section 1 is done (2026-12-10). Paths in sections 0 and 2-6 still use the old names: `src/TownRoadLane` is now `src/TrafficLanesMarkings`, `src/TownRoadLaneUI` is `src/TrafficLanesMarkingsUI`, `TownRoadLaneUISystem` is `TLMUISystem`, `TownRoadLaneSetting` is `TLMSetting`, `town-road-lane-panel.tsx` is `tlm-panel.tsx`, `MarkingToolHotkeySystem` is `TLMToolHotkeySystem`.

**State of the repo today**

- Fork of `mxerf/town-road-lane` (GPL-3.0), upstream version 2.5.0, plus a 1.7.0f1 retarget commit (2.5.1). `[V]`
- Upstream `main` last commit: 2026-09-28 (`6ffd1e874a`). Its `stats` branch is still auto-updated by a bot, so the repo's "last pushed" date looks recent. `[V]`
- Committed: `MathF.PI` -> `math.PI` fix in `src/TownRoadLane/Systems/Emission/CustomSecondaryLaneSystem.cs` (net48 has no `MathF`).
- Building on this machine needs `DOTNET_ROLL_FORWARD=LatestMajor`, because the game's `ModPostProcessor.exe` targets .NET 6 and only 8/9/10 are installed.
- The mod is visual only today: a marking editor for junctions plus automatic edge and parking lines. It does not touch traffic. `[V]`

---

## 0. Ground rules

These constrain every item below.

### 0.1 Licensing

- [ ] **TLM must stay GPL-3.0.** The fork inherits it from upstream. Renaming and republishing is allowed, provided the license file stays, the original copyright and credit stay, the changes are stated, and the source is public. `[V]` (`LICENSE`, `README.md`)
- [ ] Reference mods and what may be reused:

  | Mod | Game | License | What we may take |
  |---|---|---|---|
  | Town Road Lane (mxerf) | CS2 | GPL-3.0 `[V]` | Code (this fork), with credit |
  | TM:PE (`CitiesSkylinesMods/TMPE`) | CS1 | MIT `[V]` | Design and code, with the MIT notice. CS1 code is Harmony + managers, not ECS, so mostly the design ports. |
  | Intersection Marking Tool (`MacSergey/NodeMarkup`) | CS1 | MIT `[V]` | Same as above |
  | Hide TM:PE Crosswalks: Renewed (`ary-2k/Hide-Crosswalks-Renewed`) | CS1 | MIT `[V]` | Same as above |
  | Traffic (`krzychu124/Traffic`) | CS2 | No license file `[V]` | **Ideas and behaviour only. Do not copy code.** |
  | Traffic Lights Enhancement (`slyh/Cities2-TrafficLightsEnhancement`) | CS2 | No license file `[V]` | Ideas and behaviour only |
  | TrafficToolEssentials (`ZessonsDE/TrafficToolEssentials`) | CS2 | No license file `[V]` | Ideas and behaviour only |

- [ ] The upstream README says the UI build pipeline and some cohtml patterns are "modelled on" TrafficToolEssentials, which has no license. Review `src/TownRoadLane/TownRoadLane.csproj` (`BuildFrontend` target), `src/TownRoadLaneUI/webpack.config.js` and `src/TownRoadLane/Systems/UI/ExtendedUISystemBase.cs` during the rebrand, and rewrite anything that is a copy and not just the same idea.
- [ ] Check PDX Mods' rules on forks and re-uploads before publishing.
- [ ] Everything new is implemented from the vanilla game code (own decompile), never from the unlicensed CS2 mods.

### 0.2 Technical constraints

- Game 1.7.0f1, `net48` on Mono, Burst jobs. No `MathF`, no newer BCL APIs. C# `LangVersion` is `latest` for syntax only. `[V]`
- Every vanilla system TLM replaces is a conflict with any other mod that touches the same system. Keep the list short and documented:
  - Today: `Game.Net.SecondaryLaneSystem` is disabled and replaced by `CustomSecondaryLaneSystem` at `Modification4B`; `MarkingAreaTriangulationSystem` re-triangulates after `Game.Areas.GeometrySystem` at `Modification2B`. `[V]` (`src/TownRoadLane/Mod.cs`)
  - Since 2026-12-11: `Game.Net.LaneSystem`, replaced by `CustomLaneSystem` at `Modification4` (2.5), and `Game.Pathfind.LanesModifiedSystem`, replaced by `CustomLanesModifiedSystem` at `ModificationEnd` (3.10). Both are generated from the decompile by a script in `tools/` and each has a hidden setting that hands the job back to the game.
  - Likely later: `Game.Net.TrafficLightInitializationSystem`, `Game.Simulation.TrafficLightSystem` (section 3.8).
    - 2026-12-12: not needed. Manual and Timed Traffic Lights set the signals from a TLM system that runs right after `TrafficLightSystem` (3.8); neither game system is replaced or disabled.
- System order `[V]` (`Game.UpdateSystem`): a phase runs its systems in the order they were registered, mods after the game's. `[UpdateBefore]` / `[UpdateAfter]` attributes on a class are not read. To run next to a game system, register with `updateSystem.UpdateBefore<Mine, Theirs>(phase)` or `UpdateAfter<Mine, Theirs>(phase)`.
- Prefer writing the flags vanilla already understands over inventing parallel data (section 2.2). A save then still behaves sensibly if TLM is removed.
- Saved components follow the existing pattern in `src/TownRoadLane/Components/`: `ISerializable`, a leading `kVersion` int, append-only enums.

---

## 1. Rebrand to Traffic, Lanes & Markings (TLM) — do this first

Goal: nothing a player or the game sees still says "Town Road Lane", the mod publishes as a new PDX Mods entry, and saves made with the original mod still load.

### 1.1 Decisions to make before touching files

- [x] **Internal identifier.** Suggestion: assembly, namespace and folder `TrafficLanesMarkings`; type prefix `TLM` (`TLMSetting`, `TLMUISystem`); UI module id and binding group `TLM`. A three-letter assembly name alone risks clashing with another mod.
  - Decision: type prefix (TLMSetting, TLLMUISystem, etc). Nothing that can clash with another mod.
- [x] **Starting version.** Suggestion: `1.0.0` for the first TLM release (upstream is at 2.5.x; a lower number under a new mod id is fine).
  - Decision: V1.0.0
- [x] **Load saves from the original mod?** Suggestion: yes (section 1.6). Otherwise every subscriber who switches loses their markings.
  - No, it's a new mod.
- [x] **Keep the Russian locale?** It was written by the original author. Keep it as is, or drop it until someone can maintain it.
  - No, drop it.
- [x] **Keep the G87 packs as hard dependencies** (PDX ids 97828, 98624, 99062)? The styles need them.
  - Yes

### 1.2 Credit and legal files

- [x] Keep `LICENSE` unchanged minus addition of "Christopher Dickinson"
  - Done: three-line notice above the GPL text (mxerf, Christopher Dickinson). The GPL text itself is untouched.
- [x] `README.md`: new title and description; a "Based on" section naming *Town Road Lane* by **mxerf**, the upstream repo, the fork point (2.5.0, commit `6ffd1e874a`), and a short list of what changed. Keep the G87 credit.
- [x] Add a copyright line for the new maintainer next to the original author's.
- [x] Remove from `README.md`: the four PDX badges (they query mod id 150863), the "Subscriber growth" chart (it reads `mxerf/town-road-lane`'s `stats` branch), and the link to `README.ru.md` (the file is not in this repo).

### 1.3 Publishing identity

Where: `src/TownRoadLane/Properties/PublishConfiguration.xml`

- [ ] `ModId`: clear the value. `150863` is the original author's entry and cannot be updated from another account. Publish with the `PublishNewMod` profile, then put the new id back in.
  - Cleared. Still open: publish with `PublishNewMod`, then put the new id in.
- [x] `DisplayName` -> `Traffic, Lanes & Markings`.
- [x] `ShortDescription`, `LongDescription`: rewrite. Remove or re-translate the Russian half.
- [x] `ForumLink`: remove (it is the original mod's thread) until TLM has its own.
- [x] `ExternalLink` github -> the new repo URL.
  - Points at `theelderemo/TrafficLanesMarkings`. The repo is private until the mod goes public.
- [x] `ModVersion` -> starting version. This is the single version source for the assembly and the UI banner. `[V]`
- [x] `ChangeLog` -> first TLM entry.
- [ ] `Thumbnail` and `Screenshot` entries: replace `Properties/Thumbnail.jpg`, `Properties/Screenshots/Screenshot_04.jpg` and the eight `TRL_*.jpg` files with new captures. The file names carry a content hash on purpose (PDX CDN caches by name), keep that habit. [deferred till mod is complete with all new features, to get screenshots of everything.]
  - Thumbnail replaced with the TLM logo (also the README header image). The ten original screenshots are deleted and their `Screenshot` entries removed; `[Screenshots Coming]` stands in for them in the README and in `LongDescription`. Still open: new captures.
- [x] Review the three `Properties/PublishProfiles/*.pubxml` files for the old name.
  - None of them names the mod.

### 1.4 Folders, project and build

- [x] Rename the GitHub repo (currently `town-road-lanes-community-hotfix`). [migrated to new repo, fresh git history]
- [x] `src/TownRoadLane/` -> `src/<NewName>/`; `TownRoadLane.csproj` -> `<NewName>.csproj`. The assembly name decides the deploy folder, so the mod will deploy to `Mods/<NewName>` instead of `Mods/TownRoadLane`. Delete the old local `Mods/TownRoadLane` folder afterwards, or the game loads both.
  - Rename done (`TrafficLanesMarkings`). The old local `Mods/TownRoadLane` folder is gone (checked 2026-12-10).
- [x] `src/TownRoadLaneUI/` -> `src/<NewName>UI/`.
- [x] Inside the csproj: `PathMap` value, the `BuildFrontend` and `BuildFrontendMissingWarn` targets (paths `..\TownRoadLaneUI\`, the copied `TownRoadLane.mjs` and `TownRoadLane.css`, the `TRLUIImageFiles` item name).
- [x] `src/TownRoadLaneUI/webpack.config.js`: `PUBLISH_CONFIG_PATH` points at `../TownRoadLane/Properties/PublishConfiguration.xml`. The output file names come from `mod.json`'s `id`.
- [x] `src/TownRoadLaneUI/mod.json`: `id` and `author`.
- [x] `src/TownRoadLaneUI/package.json`: `name` (`town-road-lane-ui`). Regenerate `package-lock.json`.
  - The lock file's two `name` fields were edited in place; nothing else in it depends on the name.
- [x] `src/TownRoadLane/LocalRefs.props` and `.gitignore`: comments that name the old folders.
- [x] Document the `DOTNET_ROLL_FORWARD=LatestMajor` requirement in the README's build section.

### 1.5 C# identifiers

The old name appears in 60 tracked files. Do it as one mechanical pass, then build.

- [x] Namespace `TownRoadLane` and `TownRoadLane.*` in every `.cs` file.
- [x] `src/TownRoadLane/Mod.cs`: the logger name `$"{nameof(TownRoadLane)}.{nameof(Mod)}"` (log file `Logs/TownRoadLane.Mod.log`), and `LoadSettings(nameof(TownRoadLane), ...)`.
- [x] `src/TownRoadLane/Setting.cs`: class `TownRoadLaneSetting` and `[FileLocation(nameof(TownRoadLane))]` (settings file `TownRoadLane.coc`). The class name must be unique across all installed mods; the comment in that file explains why. `[V]`
- [x] `src/TownRoadLane/Systems/UI/TownRoadLaneUISystem*.cs` (three partial files) and the `BindingGroup` constant in `ExtendedUISystemBase.cs`. It must equal `BINDING_GROUP` in `src/TownRoadLaneUI/src/bindingGroup.ts`, or every UI call silently does nothing. `[V]`
- [x] `TRLSegmentLink`, `TRLAreaLink` (`src/TownRoadLane/Components/`), and the `__TownRoadLane_*` field names in `CustomSecondaryLaneSystem.cs` (around lines 1871-2007).
- [x] Tool id `"MarkingNodeTool"` in `Systems/Tool/MarkingNodeToolSystem.cs:38`. Consider a prefixed id so it cannot clash.
  - Now `TrafficLanesMarkings.MarkingNodeTool`.
- [x] Hotkey action names in `Setting.cs` (`ToggleMarkingTool`, `CycleMarkingStyle`, `EnterAreaMode`, `CycleAreaStyle`) can stay; they are scoped to the mod.
- [x] Localization: `Localization/LocaleEN.cs` and `LocaleRU.cs` (64 references each, mostly the setting class name) and the options-page title `"Town Road Lane"` at `LocaleEN.cs:15`.
  - `LocaleRU.cs` and the `ru-RU` UI strings are deleted (decision 1.1).

### 1.6 Save compatibility with the original mod

- [x] **Serialized component names.** Eleven `[FormerlySerializedAs("TownRoadLane.X, TownRoadLane")]` attributes already exist in `Components/` for an earlier namespace move. After the rename, the *current* names (for example `TownRoadLane.Components.MarkingLine, TownRoadLane`) also become former names and must be registered, for: `MarkingArea`, `MarkingAreaVertex`, `TRLAreaLink`, `MarkingAreaPiece`, `MarkingAreaPieceVertex`, `MarkingLine`, `MarkingOverride`, `MarkingPair`, `MarkingSegment`.
  - Closed by decision 1.1 (no loading of original-mod saves): no new attributes, and the eleven existing `FormerlySerializedAs` attributes were removed.
  - [x] Confirm in the decompile whether `FormerlySerializedAs` can be applied more than once to a type. `[?]` If not, a small load-time migration is needed instead.
    - Not needed, see above.
- [x] **Clone prefab names are in saves.** `Systems/Prefabs/EdgeLineCloneSystem.cs` (33 names such as `"TownRoadLane EU Auto Edge Line"`), `ParkingLineCloneSystem.cs` and `VanillaSurfaceLateClone.cs` create prefabs whose names the game stores with every sublane and area that uses them. `[?]` Lines are rebuilt after load, but emitted area entities are saved as they are. Options: keep the old prefab names forever (simplest, invisible to players), or rename and add a migration. Decide after a test with a real save from the original mod.
  - Closed by decision 1.1: renamed to `TrafficLanesMarkings ...`, no migration.
- [ ] **Running both mods at once must not happen.** Both disable `SecondaryLaneSystem` and define the same components. On load, detect the original mod and show a clear message telling the player to remove one.
  - Implemented in `Mod.cs` (`IsOriginalModInstalled`, `WarnOriginalModConflict`): TLM shows a warning dialog and registers nothing. Builds; the in-game check is the 1.8 item.
- [ ] Optional: on first run, copy values from an existing `TownRoadLane.coc` into the new settings file.

### 1.7 UI identifiers

- [x] `src/TownRoadLaneUI/src/bindingGroup.ts`: `BINDING_GROUP`.
- [x] `src/TownRoadLaneUI/src/index.tsx`: import path, component name `TownRoadLanePanel`, console message.
- [x] `src/TownRoadLaneUI/src/mods/town-road-lane-panel.tsx`: file and component name.
  - Now `tlm-panel.tsx`, component `TLMPanel`.
- [x] `src/TownRoadLaneUI/src/i18n/strings.ts`, `hooks/useToolState.ts`, `assets/marking-tool.svg`: remaining mentions.

### 1.8 Verify the rebrand

- [x] Clean build; the deploy folder contains `<id>.mjs`, `<id>.css`, `mod.json`, the dll.
- [x] New game: toolbar button, panel, options page, all four hotkeys.
  - Confirmed in-game by the maintainer, 2026-12-10.
- [ ] Load a save made with the original mod: lines, area fills, hidden-vanilla junctions and pinned styles are all still there.
  - Not applicable after decision 1.1: original-mod data is not read.
- [ ] Original mod and TLM both enabled: the warning appears and nothing crashes.
- [x] Log file and settings file carry the new name.
  - `Logs/TrafficLanesMarkings.Mod.log` and `TrafficLanesMarkings.coc` exist (2026-12-10).

---

## 2. Groundwork before features

### 2.1 Reference material

- [x] Decompile `Game.dll` 1.7.0f1 into `decomp/` (already in `.gitignore`, not present in this clone). Needed first: `Game.Net.LaneSystem`, `LaneOverlapSystem`, `LaneConnectionSystem`, `TrafficLightInitializationSystem`, `Game.Simulation.TrafficLightSystem`, `CarNavigationSystem`, `CarLaneSpeedIterator`, `CarLaneSelectIterator`, `Game.Pathfind.LaneDataSystem`, `ParkingLaneDataSystem`, `Game.Tools.UpgradeToolSystem`, `NetToolSystem`. All exist. `[V]`
  - Done 2026-12-10 with `ilspycmd` 11.2.0 (global dotnet tool): 4758 files, 44 MB, in `decomp/Game/`, one file per type, folders by namespace (`decomp/Game/Game/Net/LaneSystem.cs`). All twelve are present. `CarLaneSpeedIterator` and `CarLaneSelectIterator` are in `Game/Simulation/`.
  - To redo after a game patch (rename the old folder first, for the diff in the next item): `ilspycmd --nested-directories -p -o decomp/Game -r "<game>/Cities2_Data/Managed" "<game>/Cities2_Data/Managed/Game.dll"`
- [ ] After each game patch, diff the decompile against the previous one for every system TLM replaces. The upstream author already did this for `SecondaryLaneSystem`.
- [ ] Survey PDX Mods for current CS2 traffic and road mods and record what each covers. Known so far: Traffic (lane connector, priorities), Traffic Lights Enhancement (predefined signal modes), TrafficToolEssentials (custom traffic lights, green wave), Road Builder, a Thunderstore-era Speed Limit mod. `[?]` for anything beyond the first three.

### 2.2 Reuse what vanilla already has

Vanilla CS2 stores per-segment-end traffic choices as upgrade flags on `Game.Net.Upgraded.m_Flags` (a `CompositionFlags` with `m_General`, `m_Left`, `m_Right`). `[V]` Side flags sit on the edge, node flags on the node; see the findings under the first item. Available flags `[V]`:

- `CompositionFlags.General`: `TrafficLights`, `RemoveTrafficLights`, `AllWayStop`, `Crosswalk`, `Roundabout`, `LevelCrossing`, `MedianBreak`.
- `CompositionFlags.Side`: `ForbidLeftTurn`, `ForbidRightTurn`, `ForbidStraight`, `ForbidSecondary`, `AddCrosswalk`, `RemoveCrosswalk`, `ParkingSpaces`.

- [x] Read `Game.Tools.UpgradeToolSystem` and `NetToolSystem` to learn how the vanilla road-upgrade tool writes these, which side (`m_Left`/`m_Right`) maps to which end, and which update tags (`Updated`, `PathfindUpdated`) it adds. `[?]`
  - Read 2026-12-10 from `decomp/Game/Game/`. Everything below is `[V]` from the decompile unless marked; none of it is tested in-game yet.
  - **Wrong system.** `UpgradeToolSystem` places building service upgrades (`InstalledUpgrade`) and never touches roads. Road upgrades are `NetToolSystem` in `Mode.Replace`, driven by the upgrade prefab's `PlaceableNetData.m_SetUpgradeFlags` / `m_UnsetUpgradeFlags`.
  - **Where the flags live.** Side flags (`Forbid*`, `AddCrosswalk`, `RemoveCrosswalk`, `ParkingSpaces`) go in `Upgraded` on the **edge**. Node flags (`TrafficLights`, `RemoveTrafficLights`, `AllWayStop`, `Roundabout`) go in `Upgraded` on the **node** entity (`NetToolSystem.CreateUpgrade`, both overloads, lines 3648 and 3699; read back at `CompositionSelectSystem.cs:936`).
  - **Which side is which end.** For the directional side flags, in right-hand traffic `m_Left` is the edge's **start-node** end and `m_Right` is its **end-node** end. `CompositionSelectSystem.GetNodeFlags` toggles `General.Invert` for the start node, then reads `m_Left` when `Invert` is set and `m_Right` otherwise (lines 507-511, 837-929, 967-978). The tool agrees (`NetToolSystem.cs:8262-8317`). In left-hand traffic the two are swapped for prefabs with `InvertCompositionHandedness` (`GetHandednessFlags`, line 481); `FlipTrafficHandednessSystem` rewrites saved flags when a map's handedness changes. Confirm the left-hand case in-game before relying on it. `[?]`
  - **Vanilla deletes flags that change nothing.** `CompositionSelectSystem` strips "obsolete" bits from `Upgraded` and removes the component when it is empty (lines 1142-1217): `RemoveCrosswalk` where there is no crosswalk anyway, `AddCrosswalk` where one exists by default, `TrafficLights` where lights are the default, `Forbid*` at anything that is not an intersection. So `Upgraded` cannot store a player's intent that has no effect right now; TLM needs its own component if a choice must survive a road change.
  - **Update tags.** On apply, `ApplyNetSystem` copies `Upgraded` onto the original entity and adds `Applied` + `Updated` to it (lines 401, 455, 695, 909). It adds no `PathfindUpdated`. `Updated` is what drives the rest: `CompositionSelectSystem` (`Updated` + `Composition`/`Orphan`), `NetComponentsSystem` (adds or removes the node's `TrafficLights` and `Roundabout` components from the composition flags, lines 78-153), `LaneSystem` (`SubLane` owners that are `Updated`), `TrafficLightInitializationSystem` (`TrafficLights` + `Updated`). Rebuilt lanes are new entities, so pathfinding picks them up without a `PathfindUpdated` tag.
  - **How `LaneSystem` uses them.** Turn bans come from the node composition's side flags (`LaneSystem.cs:5877-5880`); `AllWayStop` and `TrafficLights` set the yield behaviour (5648-5652); the node composition's `General.Crosswalk` gates the pedestrian crossing lanes (8064-8216, 8705).
  - **For TLM's tools.** Two ways to write a flag: (a) go through the tool pipeline like vanilla (a `CreationDefinition` + `Upgraded` definition entity, which gives preview, cost and undo for free), or (b) set `Upgraded` directly and add `Updated`. For (b), tag the edge and both of its nodes: node lanes belong to the node. Which neighbours need the tag is inferred, not read. `[?]` Test (b) first with Toggle Traffic Lights (3.6), the simplest case.
- [ ] Rule for every feature in section 3: if a vanilla flag expresses it, TLM's tool writes that flag. Only add TLM components for what vanilla cannot express (per-lane connections, custom signal phases, per-lane speed).

### 2.3 Tool and UI framework

Today there is one tool (`Systems/Tool/MarkingNodeToolSystem.cs`, a `ToolBaseSystem`), one overlay (`MarkingOverlaySystem.cs`, drawing through `Game.Rendering.OverlayRenderSystem`), one UI system and one panel mounted at `GameTopRight`, with a button at `GameTopLeft` (`src/TownRoadLaneUI/src/index.tsx`). `[V]`

- [ ] Split out a shared tool base: raycast and picking of nodes, segments, segment ends and lanes; hover/selection state; Esc and right-click to step back; underground view toggle. Source material: `MarkingNodeToolSystem.HitTest.cs`.
  - Partly done 2026-12-10: `Systems/Tool/TLMToolSystemBase.cs`. It owns the tool registry, the vanilla apply/cancel actions, the road raycast, cursor position and hovered node, and the frame order (Esc steps back and closes the tool from its first state, then right-click, then left-click). The marking tool runs on it; checked in-game 2026-12-11.
  - Still open: picking of segments, segment ends and lanes (add each with the first tool that uses it; lanes need 2.4), and the underground toggle.
  - 2026-12-12, underground toggle built in the base class, switched on for Speed Limits only (`TLMToolSystemBase.SupportsUnderground`, `Underground`), not tested in-game. The game's own default tool is the model `[V]` (`Tools/DefaultToolSystem.cs:680, 758-777, 781-787`): `allowUnderground` true makes the game's UI offer its underground button and forward the elevation keys as `ElevationUp` / `ElevationDown` / `ElevationScroll` / `SetUnderground` (`UI/InGame/ToolUISystem.cs:211-212, 555-592, 801-806`); `requireUnderground` switches the view (`Rendering/UndergroundViewSystem.cs:115`); the raycast takes `CollisionMask.Underground` instead of `OnGround | Overground` (`Tools/NetToolSystem.cs:6398-6405`). Whether the elevation keys reach a mod tool's `ElevationUp` without the net tool's options panel on screen is not shown by the decompile (the key handling is in the game's UI) `[?]`; the window has its own Underground button for that case.
- [ ] One `ToolBaseSystem` per TLM tool, registered in `Mod.cs` at `SystemUpdatePhase.ToolUpdate`, each with its own overlay pass.
  - How to add a tool: derive from `TLMToolSystemBase`, give it a `ToolKey` and optionally a `ToggleActionName`, register it in `Mod.cs`, and add its icon, tooltip and name to `TOOLS` in the UI's `mods/toolbar.tsx`. Optional, all on the base class: `HintKey` and `ShowMessage` for the hints panel, `CollectRings` for the shared hover and selection rings, `CollectIcons` for world icons, `ResolveHoveredJunction` and `RightClicked` for picking and for right-click that is not a camera drag (see 3.0). `TrafficLightToolSystem` is the small example to copy; `JunctionRestrictionToolSystem` is the example with a selection and clickable icons; `LaneConnectorToolSystem` with `LaneConnectorOverlaySystem` is the example with two selection levels, markers on the road and its own overlay. A key action two tools share (`ResetSelection`) is switched on every frame the tool is active, not once on activation: when the player goes from one such tool to the other, the first tool's deactivation can run after the second's activation. A tool that draws more than a ring keeps its own overlay system (`MarkingOverlaySystem`).
- [ ] TM:PE-style toolbar: one main button that opens a strip of tool buttons (TM:PE opens it with `Shift+;`). Each tool gets a rebindable hotkey through the existing pattern in `Setting.cs` (`SettingsUIKeyboardAction` + `ProxyBinding`) and `MarkingToolHotkeySystem.cs`.
  - Built 2026-12-10, checked in-game 2026-12-11 (open, drag, resize, toggle all work). One main button in `GameTopLeft` opens the **tool box**: a floating window with one button per tool, dragged by its title bar and resized by the corner grip, so TLM adds a single button to the row other mods share. Its rectangle is saved in the hidden `ToolboxLayout` setting. UI: `mods/toolbar.tsx`, `mods/toolbox.styles.ts`, `hooks/useToolbar.ts`; C#: `TLMUISystem.Toolbar.cs` (`GetToolbar`, `GetToolboxLayout`, `ToggleTool`, `SetToolboxLayout`). `MarkingToolHotkeySystem` is replaced by `TLMToolHotkeySystem`, which polls every registered tool's toggle action. Still open: a hotkey for the tool box itself.
  - First attempt (tool buttons added as extra `FloatingButton`s in the `GameTopLeft` row when the main button was clicked) failed in-game: the new button took up space but stayed blank until its tool was activated. The tool list did reach the UI (`ValueBinding` resends its value on subscribe, checked in the decompile), so it was a paint problem with buttons added to that row after mount; the exact cause was not found. Do not add buttons to that row dynamically.
- [ ] On-screen hints panel listing the active tool's shortcuts (TM:PE has one).
- [ ] Persistent overlays: each tool's icons can stay visible while another tool is active, switchable in options (TM:PE "Overlays" tab).
- [ ] Options page laid out like TM:PE: General, Gameplay, Policies, Overlays, Maintenance, Keybinds, plus the existing Markings groups.
- [ ] Split `src/TownRoadLaneUI/src/mods/town-road-lane-panel.tsx` (1058 lines) into a markings panel and shared parts before adding more panels.

### 2.4 Lane identity

- [ ] Markings identify points by "edge entity + gap index" (`Geometry/MarkingEndpointExtractor.cs`), which survives save/load. Traffic tools need the same for lanes: "edge entity + lane index at that end + lane group". Extend the extractor or add a sibling `LaneEndpointExtractor` so both systems share one model. This is also what lets markings follow traffic rules later (section 6).
  - Read 2026-12-11, `[V]` from `decomp/Game/Game/Net/LaneSystem.cs`: vanilla already names a junction connection this way. `ConnectionKey` (line 62) is `(source edge entity, source lane index, target edge entity, target lane index)`, where the lane index is `NetCompositionLane.m_Index`, the lane's position in the edge's composition. Use the same four values for TLM's saved connections.
  - The same `NetCompositionLane` carries `m_Group` (the lanes of one carriageway direction form a group) and `m_Carriageway`. Path-finding works on groups (master lanes); individual lanes (slave lanes) are chosen while driving. A connection rule is therefore per lane, and whether a turn exists at all is per group.
  - Lane indices belong to a composition. Upgrading a road (adding a bus lane, a median) changes them, so saved connections for that edge must be dropped or remapped when its composition changes. Decide which with the first tool that saves them.
  - Decided 2026-12-11 with Lane Connectors: **dropped**, as TM:PE does. Each saved connector stores a fingerprint of the lane layout of both its roads (`LaneConnectorUtils.Signature`: index, group, carriageway, kind and position of every road lane in the edge's composition; prefab data only, so it survives save and load). `Systems/Lanes/LaneConnectorValidationSystem.cs` runs on junctions being rebuilt, just before the lane system, and removes connectors whose road is gone, no longer meets the node, or has another fingerprint. Not tested in-game yet.
  - The tool does not use a `LaneEndpointExtractor`: it reads the road's own lane entities at the junction end (`LaneConnectorUtils.CollectLaneEnds`), the same way `LaneSystem.GetNodeConnectPositions` does, and matches junction lanes to road lanes through the path nodes they share. Sharing one model with the markings (section 6) is still open.

### 2.5 How to change lane generation

`Game.Net.LaneSystem` builds every lane, including the connection lanes inside junctions, and sets `CarLaneFlags` on them (`Yield`, `Stop`, `RightOfWay`, `TrafficLights`, `Forbidden`, `TurnLeft`, `TurnRight`, `Forward`, `UTurnLeft`, `UTurnRight`, `Roundabout`, `ForbidPassing`, `PublicOnly`, `ForbidBicycles`, ...). `[V]` for names, `[?]` for which system sets which flag. Lane connectors, lane arrows and priority signs all need to influence this.

- [ ] Spike, in this order of preference:
  1. A post-pass that runs right after `LaneSystem` and edits, removes or adds connection lanes and flags. No vanilla system replaced.
  2. A patched copy of `LaneSystem`, the same technique as `CustomSecondaryLaneSystem`. Most control; conflicts with any mod doing the same (the Traffic mod is believed to `[?]`).
  3. Harmony patches. Avoid unless 1 and 2 fail; Burst jobs cannot be patched.
  - **Outcome, 2026-12-11: option 2, a patched copy.** Built as `Systems/Lanes/CustomLaneSystem.cs`; it compiles, Burst-compiles for all three platforms and is deployed, with no behaviour change yet. Checked in-game 2026-12-11: reported working (roads build, upgrade and carry traffic as before), then committed.
  - **How vanilla builds junction car lanes** (`[V]`, `LaneSystem.cs`): for each incoming carriageway (source group) it collects that group's lanes and every outgoing lane of a matching road type, then `ProcessCarConnectPositions` (called at line 984) creates the per-lane connections (slave lanes) and the loop after it (986-1033) creates one master lane per source group / target group pair.
  - **Vanilla does not connect every lane to every lane.** `CreateNodeCarLanes` (5762-6576) splits the targets into U-turn, turn and straight ranges, gives each target road a contiguous range of source lanes, and pairs them one to one, merging or splitting at the edges. A connection from, say, the kerb lane to a far-side turn is never created.
  - **Three grades of connection**, set in `CreateNodeLane` (6835, flags at 7107-7113): normal, `CarLaneFlags.Unsafe` (merges, splits and crossings the game allows but dislikes) and `Unsafe | Forbidden`. Vanilla's own turn bans (`Side.Forbid*`) do not remove lanes: they build them as `Forbidden`.
  - **`Forbidden` is a cost, not a wall** (`PathUtils.GetCarDriveSpecification`, line 950: adds `PathfindCarData.m_ForbiddenCost`). A vehicle with no other way still uses the lane. A strict ban, which is what TM:PE's lane connectors are, means the lane must not exist.
  - **Why not a post-pass (option 1).** Setting flags after `LaneSystem` could only produce soft bans on connections vanilla happened to create. Adding a connection means building a lane entity the way `CreateNodeLane` does (about 780 lines: prefab choice, auxiliary lanes, track and bus variants, curve, master/slave bookkeeping), and `LaneSystem` deletes any node lane it did not create itself on the next update (`RemoveUnusedOldLanes`, line 1107). Lane arrows need added connections as much as lane connectors do.
  - **Where the TLM change goes.** One hook: at the `ProcessCarConnectPositions` call, a node that has TLM connections for this source group gets them from a TLM routine that calls the unchanged `CreateNodeLane` for each saved `(source lane, target lane)` pair. It must also keep the counters the master loop reads (`m_UnsafeCount`, `m_ForbiddenCount`, and `m_SkippedCount` for a target group left with no connection, so that no master lane is made for a turn that has no lanes).
  - **Keeping the copy current.** `tools/port-lanesystem.ps1` regenerates the file from `decomp/` and lists each mechanical edit in the file header (type handles, `MathF`, stack lists without `Span<T>`, name aliases, block namespace). After a game patch: refresh `decomp/`, run the script, build. Since 2026-12-11 the script also inserts the `TLM:` hooks (eight small edits) and stops with an error when the place for one is not found exactly once, so nothing is re-applied by hand and the generated file is never edited.
  - **The hook as built, 2026-12-11** (`Systems/Lanes/CustomLaneSystem.Connectors.cs`, hand-written half of the partial class; in-game check pending). Not one routine in place of `ProcessCarConnectPositions`, but a wrapper in front of `CreateNodeLane`, because lanes without connectors in the same group must keep the game's choice exactly: (1) `TlmBeginGroup` switches recording on when a lane of the source group has connectors; the wrapper then records the game's calls and creates nothing; (2) `TlmEndGroup` drops the recorded connections of lanes that have connectors, adds the player's, orders all of them left to right (the order the game numbers a group's lanes in, which `LaneReferencesSystem` sorts by) and creates them through the unchanged vanilla code; (3) `TlmGroupBlocked` stops the master lane for a carriageway the group no longer reaches.
  - **Correction to the note above about `m_SkippedCount`.** A "skipped" lane is not a missing lane: where two lanes touch (roads of one shape meeting end to end) the game creates no junction lane and `LaneReferencesSystem` joins their path nodes instead (`FillNodeMapJob`). Setting `m_SkippedCount` would therefore connect the carriageways, not separate them. A turn with no lanes needs the master lane left out, which is what `TlmGroupBlocked` does.
  - Player-made connections are created neither `Unsafe` nor `Forbidden`, whatever the game would have made of the same pair, and the master lane of a pair that has one loses those flags too. Tool previews (temporary copies of a junction while a road tool hovers) get the game's connections; the real node is rebuilt with the connectors when the preview is applied `[?]`.
  - **Way back.** Hidden setting `UseVanillaLaneSystem` (set to `true` in `TrafficLanesMarkings.coc`) leaves the game's own system running.
  - The project now allows unsafe code and references `Colossal.Collections`, both needed by the copy.
- [ ] Write down the outcome and the resulting conflict list in the README.
  - Conflict: any other mod that replaces `Game.Net.LaneSystem`. The Traffic mod is believed to `[?]`; a web search on 2026-12-11 did not settle it, so read its source before writing the README line.

### 2.6 Conflict detection

- [ ] At load, detect Traffic, Traffic Lights Enhancement, TrafficToolEssentials and the original Town Road Lane, and tell the player which TLM tools are disabled or which mod to remove. Never run two replacements of the same vanilla system.
  - Built 2026-12-11, not tested in-game: `Systems/City/ModConflicts.cs` (the checks and the table) and `ModConflictSystem` in the same file (the second look). `Mod.cs` no longer disables game systems itself.
  - **By behaviour.** Every replaced game system is disabled through `ModConflicts.Claim<Vanilla, Custom>(world, tool keys...)`. A system that is already disabled when TLM loads is left alone and `Claim` returns false: `Mod.cs` then takes the same path as the hidden `UseVanilla...` setting for that system (for `SecondaryLaneSystem`, checked first with `ModConflicts.IsFree`, nothing of TLM is registered, as with the original mod). After the first city has loaded (`GameSystemBase.OnGameLoadingComplete`, `[V]` `GameSystemBase.cs:122`), `CheckAfterLoad` looks again: a claimed system that is enabled again was switched back on by another mod, so TLM's copy is disabled (`Enabled = false`) and its tools are blocked for the session (`ModConflicts.IsToolBlocked`, read by `CityFeatures.IsToolAvailable`).
  - **A second replacement that leaves the game system disabled cannot be seen by behaviour.** What is done instead: any system from another assembly whose type name ends with a claimed system's name is reported, as a warning only, because a name proves nothing `[?]`.
  - **By name.** `kKnownMods`, matched against `ModManager.ModInfo.asset.name` (`[V]` the list exists before the first mod loads: `ModManager.cs:264-265`, `RegisterMods` then `InitializeMods`). `TownRoadLane` `[V]` stops all of TLM. `Traffic` `[?]` leaves lane building to the game for the session. `C2VM.TrafficLightsEnhancement` `[?]` is a warning. Not listed: Road Builder (no system both replace is known), TrafficToolEssentials (assembly name unknown). The two `[?]` names must be read from those mods' own files before release.
  - **To add a replaced system** (traffic lights, 3.8): one `ModConflicts.Claim<...>` line in `Mod.cs` where it is disabled today by hand. Nothing in `ModConflicts.cs` changes.
  - Messages: one dialog per batch of warnings, each warning once per session (`ShowSoftWarnings`). The text is English in the code, like the dialog for the original mod: at that point the mod's locale source may not be registered.

---

## 3. TM:PE feature set

Reference: <https://doc.tmpe.me> (TM:PE 11.x docs). All 95 pages were read in full on 2026-12-11; this section is rewritten from them. Feature inspiration only: no TM:PE code is used. Each item lists what TM:PE does, what CS2 offers, and where TLM would implement it.

Pages that are empty stubs upstream (nothing to learn there): Bus Lane Restrictions, Flexible Bus Routing, Evacuation Bus Rules, Policies and Restrictions, Collector Roads, Unprotected Turns, Pedestrian Crossings, Lane Changes. The new-style pages for Manual Traffic Lights, Timed Traffic Lights, Parking AI and Dynamic Lane Selection only point at the legacy pages, which were read instead. Icon tables are marked "todo" on several pages, so exact icons are not documented.

### 3.0 How TM:PE fits together `[V]`

TM:PE is one system, not a set of separate tools. Every tool follows the rules below. TLM's tools must share them, so they are built once, before or with the first tool.

**Where each tool applies** (Key Features page; node types from the Nodes, Segments, Lanes guide):

| Tool | Junction (3+ segments) | 2-segment junction (road type changes) | Middle node | Bend node | Segment |
|---|---|---|---|---|---|
| Lane Connectors | yes | yes | yes | yes | no |
| Lane Arrows | yes | yes | no | no | no |
| Priority Signs | yes | redundant | no | no | no |
| Toggle / Manual / Timed Traffic Lights | yes | yes | no | no | no |
| Junction Restrictions: enter blocked junction | yes | yes | no | no | no |
| Junction Restrictions: pedestrian crossing | yes | yes | no | yes | no |
| Junction Restrictions: U-turn | yes | yes | no | redundant | no |
| Junction Restrictions: turn on red, lane changes | yes | no | no | no | no |
| Speed Limits, Parking Restrictions, Vehicle Restrictions | no | no | no | no | yes |
| Adjust Roads (Priority Routes, High Priority Roads, Roundabout Policies) | no | no | no | no | yes (a route) |
| Clear Traffic, Toggle Despawn | whole city | | | | |

Other node types in the guide: terminal (dead end; U-turns always allowed, unmarked crossing always on), asymmetric (lane count changes; no crossing, no U-turn by default), level crossing (road meets track; U-turns off; signals mandatory). Lane changes happen only at nodes, never mid-segment.

**Networks** (Supported Networks page): roads get every feature. Tram, metro and monorail get speed limits and lane routing. Train gets speed limits, lane routing and vehicle restrictions. Paths, bike paths, aircraft, cable cars and ships get nothing.

**Selection** (Select a Junction page and every tool page):

- Moving the mouse over something the tool can use shows a circle; click selects it and deselects the previous one.
- Right-click steps back one level: deselect a lane, then the node; with nothing selected it leaves the tool. Some tools have several nested levels.
- `Esc` leaves the tool. Leaving a tool returns to the open toolbar, which is itself a mode: clicking a road there opens Adjust Roads (3.12).
- `PageDown` / `PageUp` switch underground / overground view while a tool is active (they reuse the game's elevation keys). Underground view also turns on a simplified traffic info view.

**Overlays**, three levels:

- *Detailed*: the active tool shows everything for what is selected, default values included.
- *Summary, tool active*: nearby junctions and segments show icons, mostly only where something was customised, to cut clutter.
- *Persistent*: shown whenever the toolbar is open, whichever tool is active. One switch per tool in the Overlays tab (Priority Signs, Timed Traffic Lights, Speed Limits, Vehicle Restrictions, Parking Restrictions, Junction Restrictions, Lane Connectors). Only non-default values, not clickable unless that tool is active. Toggle Traffic Lights and Lane Arrows have none.
- Icons are hidden beyond a camera distance; the player moves closer to see more. One overlay opacity setting covers all icon overlays (lane connector curves ignore it).
- In Priority Signs, holding `Ctrl` shows the persistent overlays of Junction Restrictions and Speed Limits; holding `Shift` highlights the route under the mouse.

**Defaults and overrides**: the Policies tab (3.14) sets city-wide defaults; the tools override them per junction, segment or lane. Changing a policy later updates everything still on the default and keeps every override. Overlays therefore need a "default" and an "overridden" look.

**When changes take effect**: vehicles plan their route when they spawn, so by default only vehicles spawned after a change obey it. "Apply AI changes right away" re-plans existing vehicles from where they are when Junction Restrictions, Lane Arrows, Lane Connectors or Vehicle Restrictions change (not for highway rules or speed limits); TM:PE 11.6.5.1 made this permanent. Clear Traffic is the manual alternative. Parking restrictions and enter-blocked-junction and turn-on-red settings apply at once.

**Who may ignore what**:

| Rule | Reckless drivers | Emergency vehicles on a call | Buses | Evacuation buses (policy on) |
|---|---|---|---|---|
| Lane connectors | obey | may ignore (the only ones) | obey, always | obey |
| Lane arrows | sometimes ignore | ignore | ignore if "buses may ignore lane arrows" (on by default for new cities), at a cost so they still prefer correct lanes | ignore |
| Priority signs, red lights, speed limits | ignore | ignore | obey | ignore |
| Vehicle restrictions | ignore | ignore | obey | |
| Parking restrictions | ignore | | | |
| Enter-blocked-junction setting | obey | | | |

Also: at junctions with traffic lights, priority signs are ignored unless the policy "vehicles follow priority rules at junctions with timed traffic lights" is on. A vehicle held at a yield or stop sign too long gives up waiting and drives in. A segment too short to brake on makes vehicles overrun the junction.

**Feature switches** (Maintenance tab): Priority Signs, Timed Traffic Lights, Speed Limits, Vehicle Restrictions, Parking Restrictions, Junction Restrictions and Lane Connectors can each be switched off; the button disappears and the simulation cost goes, but the saved data stays and works again when switched back on. Options that depend on a feature switch it on, and switching a feature off switches off what depends on it. Toggle Traffic Lights, Lane Arrows, Toggle Despawn and Clear Traffic cannot be switched off.

**Where settings live**: TM:PE stores its options in the save game, so each city has its own. Window positions, tutorial state and fine-tuning numbers live in a global XML file with "reload" and "reset" buttons.

**Roads changing under a customisation**: TM:PE does nothing clever. If the player rebuilds roads, customisations there are not migrated.

- [ ] Selection framework in `TLMToolSystemBase`: hover circle, select, right-click steps back one level, `Esc` leaves. The base has `StepBack()` already; add the hover circle and a shared "selected junction / segment / lane" state.
  - Built 2026-12-11, checked in-game: the hover circle. A tool overrides `TryGetHoverRing` (position, diameter, style Normal / Pressed / Locked) and `TLMToolOverlaySystem` draws it. Still open: a shared "selected junction / segment / lane" state; the first tool that selects something adds it.
  - 2026-12-11, in-game check pending: `TryGetHoverRing` became `CollectRings`, so a tool can show several rings, with a `Selected` style for what it has selected. `ResolveHoveredJunction` (node under the cursor, or the near end of the road under it) and `RightClicked` (a right-click that is not a camera drag) moved into the base class. Junction Restrictions is the first tool with a selection: click selects, right-click or `Esc` deselects, then closes. The selection itself still lives in that tool; lift it into the base when a second tool needs the same.
- [ ] Icon overlay layer shared by all tools: world-anchored icons with a camera distance cut-off, one opacity setting, a default look and an overridden look, click targets only for the active tool. React icons at projected screen points, as `TLMUISystem.ScreenPoints.cs` does for marking popovers.
  - Built 2026-12-11, checked in-game. A tool overrides `CollectIcons(level, cameraPosition, icons)` and adds `WorldIcon { entity, position, kind }`; `TLMUISystem.Overlay.cs` projects them and publishes `GetWorldIcons`; the UI's `hooks/worldIcons.ts` draws them as plain `<img>` elements outside React, under the game's HUD. Opacity is the "Overlay opacity" option. A new icon needs a `WorldIconKind` value in `ToolOverlayTypes.cs` and an image in `ICONS` in `worldIcons.ts`.
  - The icons take no mouse input: a click lands on the map and the tool's raycast picks the junction. Clickable icons (per-approach signs in 3.4 and 3.5) are still open, as is the default / overridden look.
  - 2026-12-11, in-game check pending: clickable icons. The images still take no mouse input; the tool compares the mouse with each icon's place on screen (`WorldIconMetrics.HitRadiusPixels`, which assumes one UI unit is one pixel at 1080p and does not know the player's UI scale `[?]`) and sets `WorldIcon.highlight` on the one under the cursor, which the UI draws 1.3 times larger. Default and overridden looks are done per icon picture (grey rim = as built; red or green rim = changed). `WorldIcon.id` replaced `entity`, so one entity can have several icons.
- [ ] Three overlay levels, with a registry so each tool contributes a detailed, a summary and a persistent pass; persistent passes run while the tool box is open.
  - 2026-12-11: overlays that are not icons (the lane connector curves) have their own overlay system, which reads `TLMUISystem.ToolboxOpen` for its persistent pass; second switch in the Overlays group (PersistentLaneConnectors). In-game check pending.
  - Partly built 2026-12-11: `OverlayLevel.Active` and `OverlayLevel.Persistent`. Every registered tool is asked for `Persistent` icons while the tool box is open (the UI reports that through `SetToolboxOpen`). Junction Restrictions has the first persistent pass, behind the first switch in a new Overlays group of the options page (PersistentJunctionRestrictions, off by default as in TM:PE); in-game check pending.
- [ ] Defaults-and-overrides model: each per-junction or per-segment value is "default" or an explicit override; policies resolve defaults at read time, so changing a policy needs no data rewrite.
- [ ] Per-city settings: policies and feature switches belong in the save (a saved singleton component), not in the global `.coc` file. UI layout, opacity, keys and tutorials stay global.
  - Not built with the first tool (2026-12-11): Toggle Traffic Lights has no policy or switch to store, and a save format should not be fixed before something uses it. Build it with the first policy (the automatic-traffic-lights policy in 3.6 is the likely one).
  - Built 2026-12-11, not tested in-game: `Components/CitySettings.cs` (the data), `Systems/City/CitySettingsSystem.cs` (the store), `Systems/City/CityPolicies.cs` (the list of policies).
  - **Where it is saved**, `[V]`: on the game's city entity, `CitySystem.City` (`Simulation/CitySystem.cs:29`). That entity is where the game keeps its own city-wide data (`PlayerMoney`, `XP`, the `Policy` and `CityModifier` buffers, created at lines 78-112) and it is in the save query by its `Game.City.City` tag (`Serialization/SerializerSystem.cs:184`); a mod's `ISerializable` component on a saved entity is written like the game's own (the same loop at line 196 that already saves TLM's node and edge components). `DevTreePoints` on that entity holds a `FixedList128Bytes` (`City/DevTreePoints.cs:12`), which is why the policy slots are a `FixedList512Bytes<int>`.
  - **Layout**, `kVersion` 1: `featuresOff` (uint, one bit per `Feature`, set = off) and `policies` (count, then one int per slot). Append only. A city without the component, and a slot or bit a save does not have, read as the default (`CityPolicies.FillDefaults`).
  - **When it is read**, `[V]`: `GameSystemBase.OnGameLoaded` (`GameSystemBase.cs:118`), which `LoadGameSystem` calls right after the Deserialize phase and before any other phase of the new city (`Serialization/LoadGameSystem.cs:53-55`). Between `OnGamePreload` and that point the store answers with the defaults.
  - **Calls for other code.** Main thread: `CitySettingsSystem.IsOn(Feature.X)`, `CitySettingsSystem.Get(PolicyId.X)` / `IsSet(PolicyId.X)`, `CitySettingsSystem.SetFeature(feature, on)`, `SetPolicy(id, value)`. In a job: a field `public CitySettings m_City;` filled with `CitySettingsSystem.Current`, then `m_City.IsOn(Feature.X)` and `m_City.Get(PolicyId.X)`. The three lane jobs already carry it as `m_TlmCity` (port scripts, 5f and 3c). `CitySettingsSystem.Version` goes up with every change and every load, `Generation` with every load only; the store rebuilds nothing, a system that must react compares the number it saw last (`CityFeatureSystem` is the example).
- [ ] Feature switches that hide a tool and stop its systems but keep its data.
  - Built 2026-12-11, not tested in-game. Six switches (`Feature` in `Components/CitySettings.cs`): Junction Restrictions, Lane Connectors, Priority Signs, Speed Limits, Parking Restrictions, Vehicle Restrictions. `CityFeatures` (in `Systems/City/CityFeatureSystem.cs`) maps a tool key to its feature; `CityFeatures.IsToolAvailable(toolKey)` is what the toolbar (`TLMUISystem.Toolbar.cs`) and the hotkeys (`TLMToolHotkeySystem`, which also closes a tool whose switch is flipped while it is open) ask.
  - **Where the data is skipped**: `TlmBeginGroup` / `TlmEndGroup` (connectors, U-turn and lane-change rules) and `TlmYield` (priority signs) in `CustomLaneSystem.Connectors.cs`; `TlmSpeed` in `CustomLaneSystem.Speed.cs`; `TlmRestrict` in `CustomLanesModifiedSystem.Restrictions.cs`; `ParkingBanSystem.OnUpdate`; `TurnOnRedSystem.OnUpdate`; the persistent-overlay test of each of the six tools. Lane arrows on a lane that has stored connectors apply while Lane Connectors is off (the connectors no longer decide).
  - **Taking effect at once**: `CityFeatureSystem` (Modification1) sees the changed bit and refreshes only the carriers: `MarkJunctionUpdated` for nodes with `LaneConnector`, `PrioritySign`, or a `JunctionRule` with lane rules; `SpeedLimitUtils.Refresh` for edges with `SpeedLimit`; `ParkingRestrictionUtils.Refresh` (parking lanes tagged `PathfindUpdated`; switching on applies the ban as when it was set, so cars parked there move away) for edges with `ParkingBan`; `VehicleRestrictionUtils.Refresh` (`PathfindUpdated` on the restricted lane groups) for edges with `VehicleRestriction`. A changed mask that comes with a load rebuilds nothing.
  - **Not possible: crossings.** Junction Restrictions stores a crossing as the game's own `AddCrosswalk` / `RemoveCrosswalk` road-upgrade flag (`CrosswalkUtils`), and TLM keeps no record of which it set. Making the game ignore them would mean deleting the saved flags, after which switching back on could not restore them. They stay in force while the feature is off.
  - Open: `LaneConnectorValidationSystem` and `SegmentRuleSystem` keep dropping entries whose road changed while a feature is off (they are outside this package; the entries would be meaningless anyway). The Lane Arrows tool still shows a lane with stored connectors as locked while Lane Connectors is off.
  - 2026-12-12, a seventh switch, not tested in-game: `Feature.TimedTrafficLights` (bit 6), named in the Features tab by the Timed Traffic Lights tool's key. `CityFeatures.TryGetFeature` maps the Manual Traffic Lights tool to the same switch, since a manual setting is a one-step program. Off: `TrafficLightProgramSystem` stands aside and every junction runs the game's cycle again on its next step (within 64 frames); nothing is rebuilt, so `CityFeatureSystem.Refresh` has nothing to do for it.
- [ ] "Changes apply immediately": find out how CS2 vehicles react when their planned lane disappears (`PathfindUpdated`, `PathOwner` obsolete flags `[?]`) and whether a re-plan must be forced.
  - Partly answered 2026-12-11 by a crash; the full account and the guard are in section 8. In short, `[V]`: a car standing on a vanished lane is moved by `FixLaneObjectsSystem` (Modification5); a car's current lane is re-checked with `Exists` at the start of each update; upcoming lanes are checked before the car moves onto them. One place is unchecked, and TLM now covers it.
  - Fixed on the way: `TurnOnRedSystem` asked for its component access inside `OnUpdate`, so on its first frame its job was not ordered after the game's jobs that touch `LaneSignal`. Access is now requested in `OnCreate`. Not the cause of the crash.
  - Still open: whether rule changes should force a re-plan of vehicles already on their way.
  - 2026-12-12, built for speed limits and vehicle restrictions, not tested in-game: `Systems/Lanes/RouteReplanSystem.cs` (GameSimulation) with the queue `Utilities/RouteReplanUtils.cs`. The tools' utilities queue the lanes they change (`SpeedLimitUtils.SetEdge` / `SetLane`: every car and track lane along the edge; `VehicleRestrictionUtils.Set`: the group's path-finding lane); once per batch a Burst job over every car and train with a route (`PathOwner` + `PathElement`, `CarCurrentLane` or `TrainCurrentLane`) sets `PathFlags.Obsolete` when one of those lanes is still ahead of `m_ElementIndex`, skipping routes that are pending, scheduled or already obsolete. `[V]` that is what the game does when a lane under a route is gone (`Simulation/CarNavigationSystem.cs:704`) and `VehicleUtils.RequireNewPath` (`Vehicles/VehicleUtils.cs:199-206`) then has the AI ask for a new route from the current location. Only the flag is set; the elements are left for the game to clear, so 8.1 is not touched. Feature switches, policy changes and "reset all" do not re-plan.
- [ ] Decide the exemptions table for CS2: emergency vehicles on a call are the only certain case; there are no reckless drivers in CS2 unless 3.15 adds them.
- [ ] Underground toggle (already listed in 2.3).
  - 2026-12-12: built in the base class for Speed Limits (see 2.3). The other tools can opt in with one property.
- [ ] Decide what to do when a road under a customisation is rebuilt (CS2 replaces edge entities on upgrade `[?]`): drop, keep by position, or warn.
  - Lane connectors: drop (see 2.4). The log gets one line per junction that lost connectors; the player is not told in the UI yet.
  - Rules on edges (speed limits): answered in 3.9. An upgrade keeps the edge entity, so they stay; a split replaces it, and `SegmentRuleSystem` copies them to the pieces. The junction tools still drop what names an edge that was split.

### 3.1 Toolbar, hints, shortcuts `[V]`

TM:PE:

- A menu button (top-left by default) opens the toolbar; default shortcut `Shift+;`. Both can be dragged, and each position can be locked in General settings. The button can instead live in the Unified UI mod's shared panel.
- One button per tool; hovering a button shows its shortcut. Tool shortcuts only work while the toolbar is open. Buttons for switched-off features are missing.
- Hints panel under the toolbar: context-sensitive, lists the most important mouse and key shortcuts for the current tool and the current step inside it (Lane Connectors has several steps). A small `?` on the toolbar toggles it.
- Advisor tutorials the first time each tool is used; can be switched off, and reopened from a help button.
- UI scale slider, window opacity slider, overlay opacity slider (General tab).
- Keybinds tab: click a binding and press keys; `Esc` or an `x` clears it. The exit key is fixed. Each tool has an activation key plus tool-specific keys, some rebindable.
- Path-find statistics can be shown as text under the toolbar (developer option).

TLM today: main button plus a draggable, resizable tool box with saved position; `Ctrl+M` for markings.

- [ ] Hotkey for the tool box itself.
- [ ] Tooltip on each tool button showing its current binding (not hard-coded text). Today the tooltips name the default keys (`Ctrl+M`, `Ctrl+Shift+T`) and are wrong after a rebind.
- [ ] Hints panel attached to the tool box, driven by the active tool's current step; a toggle on the tool box.
  - Built 2026-12-11, checked in-game. A tool returns `HintKey` for its current step and calls `ShowMessage(key)` for a few-second message (a refused click); `TLMUISystem.Overlay.cs` publishes both as `GetToolHint`; the tool box shows the lines under the buttons. Text lives in `HINTS` and `MESSAGES` in the UI's `mods/toolbar.tsx`. The `?` in the title bar hides the hints (saved as `HintsVisible`); a message still shows. The marking tool has hints for its four states.
- [ ] Lock option for the tool box position; UI scale; window opacity; overlay opacity.
  - Overlay opacity is built (options page, 20 to 100 %, default 90). The other three are open.
- [ ] First-use tutorial text per tool, with an off switch.
- [ ] The rest is covered by section 2.3.

### 3.2 Lane Connectors `[V]`

TM:PE: select a node, click an incoming lane, then click outgoing lanes to add or remove connections. It hard-wires the paths through the node.

- Works on junctions, 2-segment junctions, middle nodes and bends, for roads, tram, metro, rail, monorail and level crossings.
- `Delete` / `Backspace` resets the node. Right-click deselects the lane, then the node.
- **Stay In Lane** (`Ctrl+S`, rebindable) cycles: all lanes straight ahead only; on two-way roads one direction straight and the other cleared; the reverse; all connections removed. Only for nodes with four or fewer segments. Typical uses: 2-segment nodes, split segments, an alley meeting a main road, highway ramps, roundabout overpasses.
- An incoming lane with no connectors falls back to lane-arrow behaviour. An outgoing lane nobody connects to may become unreachable; TM:PE warns this "can wreak havoc".
- Connectors are strict: only emergency vehicles on a call may ignore them. Buses can never be exempted.
- A U-turn connector (incoming lane to an outgoing lane of the same road) allows U-turns for that segment; the Junction Restrictions U-turn icon then has no effect until the connector is removed.
- Overriding a highway junction switches off the highway rules (3.17) for the whole junction, so connect all of its lanes or none.
- Detailed overlay of every customised node while the tool is active; a persistent detailed overlay is optional. Connector curves do not follow the opacity setting.
- Lane connectors take precedence over lane arrows; arrows cannot be edited on a node that has connectors.

CS2: connection lanes are node sublanes created by `LaneSystem`; `Game.Net.LaneConnection` and `LaneConnectionSystem` exist `[V]` but their role needs reading `[?]`.

- [ ] Component: per-node buffer of `{ sourceEdge, sourceLane, targetEdge, targetLane, vehicleGroupMask }`, saved, in `Components/`.
  - Built 2026-12-11, in-game check pending: `Components/LaneConnector.cs`, a buffer on the node, with the two lane-layout fingerprints (2.4) and a version number. No `vehicleGroupMask` yet: nothing uses one, and the version number lets it be added.
- [ ] Generation through the mechanism chosen in 2.5. Mark changed lanes `Updated` and `PathfindUpdated` `[V]` so pathfinding refreshes.
  - Built 2026-12-11, in-game check pending: see 2.5. A change tags the node, its roads and their far nodes `Updated` (`TrafficLightUtils.MarkJunctionUpdated`, the set that works for traffic lights); the game then rebuilds the lanes, and new or changed lane entities reach path-finding the usual way. Whether vehicles already on a removed connection re-plan at once is the open item in 3.0.
- [ ] Tool: source and target markers per lane, colour per source lane, curves drawn in the overlay. Track lanes as a second mode.
  - Built 2026-12-11, checked in-game the same day (reported working, then committed): `Systems/Tool/LaneConnectorToolSystem.cs`, `LaneConnectorOverlaySystem.cs`, `Utilities/LaneConnectorUtils.cs`. Tool box button, hotkey `Ctrl+Shift+C`, hints for three steps (no junction, junction, lane).
  - Select a junction; a filled marker on each incoming car lane, a hollow one on each outgoing lane, set 2.2 m back from the junction so the two rows stay apart where roads meet end to end. Click a filled marker, then hollow markers to add or remove connectors. Right-click or `Esc`: lane, junction, close.
  - What is drawn: every connection that exists now, read from the junction's lanes: the player's in the incoming lane's colour, the game's thin and grey. Unlike TM:PE, which shows only connectors, so the player sees what a lane does before changing it. Other junctions near the camera (600 m, nearest 40) show the player's connections only.
  - Rule, as TM:PE: a lane with at least one connector leads only where its connectors go; a lane with none keeps the game's connections. The first click on a lane therefore replaces all of its defaults.
  - Works on any node where two or more roads meet, including bends and points where the road changes. Not on roundabouts (the game builds those lanes in a separate routine), which the tool refuses with a message. Car lanes only: bicycle-only lanes, tram tracks on roads and two-way single lanes keep the game's connections.
  - Still open: track lanes (tram, train, metro) as a second mode; the tool's own underground view.
- [ ] Shortcuts: reset node, Stay In Lane with its four-state cycle.
  - Built 2026-12-11, in-game check pending. `Delete` (the shared `ResetSelection` action) removes the junction's connectors. `Ctrl+S` (`StayInLane` action, rebindable, not checked against vanilla keys `[?]`) cycles both directions, forward only, backward only, none; junctions of up to four roads.
  - TLM's own pairing rule, not TM:PE's code: each approach is tied to the road most nearly straight ahead (within 45 degrees at a junction; whatever the angle where only two roads meet); lanes pair from the median outwards; spare kerb-side lanes merge into or split from the kerb-most paired lane. "Forward" is traffic driving along its road's own direction. Left-hand traffic mirrors the median side; untested `[?]`.
- [ ] Validation: warn when an outgoing lane is left with no way in, or an incoming lane with no way out.
  - Built 2026-12-11, in-game check pending, in the overlay of the selected junction: a red rim on a lane nothing leads into or out of, and a red dashed line for a connector the game did not turn into a lane (a U-turn the road forbids, for example). No text warning yet.
- [ ] Precedence: a node with connectors locks Lane Arrows there and disables highway rules there.
  - Lane Arrows half built 2026-12-11, per lane rather than per node: a lane with connectors ignores its arrows, and the arrow tool shows it locked. The highway rules (3.17) do not exist yet; a lane with connectors already ignores the game's turn bans and highway lane rules for itself, because none of the game's connections for it are kept.
- [ ] Emergency vehicles on a call may ignore connectors (3.0 table). Not built: a missing lane cannot be driven. Decide with the exemptions item in 3.0.
- [ ] To confirm in-game: traffic follows the connectors; painted lane arrows on the approach follow them (3.3); traffic lights still cycle with player-made lanes; a save and load keeps them; upgrading or bulldozing a road drops only that road's connectors.

### 3.3 Lane Arrows and dedicated turning lanes `[V]`

TM:PE: click a segment where it enters a junction; a panel shows one group of left / forward / right buttons per lane; click to toggle. An arrow sets a general direction, pictured as an arc around the junction: any road with outgoing lanes inside the arc is a valid exit.

- Road traffic only; tracks need Lane Connectors. No overlay of its own.
- `Delete` / `Backspace` resets the segment. Right-click deselects, then leaves.
- `Alt+Click` a segment builds dedicated turning lanes for it; repeating cycles through alternative layouts. `Ctrl+Click` a junction does the same for every approach. Lane priority when lanes are scarce: far-side turn first, then near-side turn, then ahead.
- Policy "Dedicated turning lanes" applies this city-wide where feasible, including roads with centre bus lanes; it can take minutes to spread.
- Cannot be edited where Lane Connectors exist or where highway rules apply.
- The painted arrows on the road come from the road asset and do not follow the setting in CS1.
- Lane arithmetic guide: at highway junctions the number of incoming and outgoing lanes should match, so every turning lane is a dedicated one and merges do not stall.

CS2: vanilla has whole-approach bans only (`Side.ForbidLeftTurn`, `ForbidRightTurn`, `ForbidStraight`) `[V]`. Per-lane direction is not a vanilla setting. The painted arrows come from `Game.Prefabs.LaneDirectionObject` / `LaneDirectionData` (`m_Left`, `m_Forward`, `m_Right`) `[V]` and follow the generated lanes `[?]`.

- [ ] Implement as a simplified front end to 3.2: an arrow choice per lane expands to "connect to all lanes of the allowed directions". One data model, two tools.
  - Built 2026-12-11, in-game check pending, with a change of plan: **arrows are their own saved data** (`Components/LaneArrow.cs`: edge, lane, directions, the lane-layout fingerprint of that one road), not connectors. A connector names a target lane and dies when the target road changes; an arrow names only a direction, and the lanes are worked out each time the junction is built, so it survives changes to the other roads. One mechanism still: both go through the recording in `CustomLaneSystem.Connectors.cs` (2.5).
  - `TlmApplyArrows`, per target carriageway of an approach: its direction (left / ahead / right, U-turn or not) from the game's `NetUtils.IsTurn` on the averaged lane positions and tangents of the two carriageways; the lanes the game led there (recorded, not `Forbidden`); the lanes the arrows want there (a lane with arrows: its arrows; a lane without: what the game gave it). Only where the two sets differ are the recorded car-lane connections replaced by a left-to-right pairing: left turns pair from the left, right turns from the right, straight on from the median; spare lanes of the wider side merge or split at the far edge, marked `Unsafe` and merging as the game marks its own. Every other carriageway keeps the game's connections untouched.
  - U-turns: a lane keeps the U-turn the game gave it only while it has the arrow on that side; none is ever added. A lane with connectors ignores its arrows.
  - The tool computes directions with the same function on the same averages (`LaneArrowUtils.Direction`); a lane's shown arrows are the player's when set, otherwise read from the junction's existing lanes.
- [ ] When a whole approach bans a direction, write the vanilla `Forbid*` flag instead.
  - Not done, on purpose (2026-12-11): the vanilla flag is a path-finding penalty, not a ban (2.5), and the player can set it too with the game's road upgrades, so two owners would fight over one flag. An approach whose lanes all lack a direction simply gets no lanes and no master lane that way. What is lost is the game's turn-ban sign at that approach `[?]`; decide whether to write the flag for the sign alone.
  - 2026-12-12, built, not tested in-game: the sign without the flag. `[V]` what makes the game put the sign up (`Objects/SecondaryObjectSystem.cs`): for every junction car lane it finds the sign post beside the lane's start that faces it (2085-2104) and, when the lane has any turn, yield, stop or limit flag (2065), adds `NoTurnLeft` to that post if the lane carries `CarLaneFlags.LeftLimit`, has no left-turn flag, and a road end points 45° to 124° to its left (2144-2150; the direction buckets are filled at 1320-1332 from every road that has lanes at the node). A lane at the same post that does turn left takes the sign off again (2140-2143, `m_RemoveSignTypeMask`). `NoTurnRight` is the mirror image with `RightLimit` (2164-2175). An `Unsafe` lane counts as not turning (2061-2064), which is how the game's own turn ban, whose lanes are built `Unsafe | Forbidden`, gets its sign. `NoUTurnLeft` / `NoUTurnRight` are for a road at a very sharp angle (11° to 45°), not for a U-turn into the lane's own road, so a U-turn ban has no sign to get.
  - The game sets `LeftLimit` only on the connection from the approach's leftmost lane to the leftmost outgoing lane of all (`LaneSystem.cs:6510`, flag set at 7119-7126), that is, on the very left turn the arrows take away. TLM: `TlmApplyArrows` reports a side as closed when the game led lanes into a carriageway there and the arrows leave none (`closed`), and `TlmMarkClosed` (both in `CustomLaneSystem.Connectors.cs`, called from `TlmEndGroup` after the connectors are in) then puts `LeftLimit` (`RightLimit`) on the outermost connection that is left. Everything else is the game's: whether a road lies on that side, and whether another lane at the post still turns that way (so a direction closed for one lane and open for another gives no sign). `[V]` the limit flags are read nowhere else for junction lanes (`SecondaryLaneSystem.cs:1495-1522` roundabouts only, `MaintenanceVehicleAISystem.cs:1139` an animation side); on a one-way approach the flag also asks for the game's Do-not-enter face on the far-side post (2206-2231), as the game's own turn ban does. This is the one change of the package that is not behind a policy or new data: an approach whose stored arrows close a direction gets the flag the next time its junction is rebuilt.
- [ ] Confirm the painted arrows update on their own; if not, handle in section 6.
  - Read 2026-12-12, nothing built: they do, `[V]`. A painted arrow is a net object with `LaneDirectionData`; `SecondaryObjectSystem.cs:2810-2887` takes the nearest car lane of the **road** (not the junction) at the arrow's place (`GetClosestCarLane`, 3428-3477, which skips `Unsafe` lanes) and reads its `CarLaneFlags`: `TurnLeft` / `TurnRight` square arrow, `GentleTurn*` gentle arrow, `UTurn*` U-turn arrow, `Forward` straight arrow; the prefab that fits best is picked at 3363-3375. Arrows are only painted when some lane of that carriageway turns, or the lane ahead is a forbidden turn (2853-2857). A road lane gets those flags from `LaneOverlapSystem.cs:179` (cleared) and 236-326 (the union of the flags of the junction lanes that start where it ends). TLM builds every junction lane through the game's `CreateNodeLane` with the turn values of the pair it connects, so connectors, arrows, rules and the policies all reach the paint, and `MarkJunctionUpdated` rebuilds the roads as well as the node.
  - Where the paint does not show a connection: junction lanes built `Unsafe` are left out when the road lane's flags are collected (`LaneOverlapSystem.cs:813`). TLM marks as unsafe (a) the spare lanes of an arrow pairing where more lanes turn than the road they turn into has (`TlmApplyArrows`, `m_IsUnsafe = flag4`), (b) the U-turn an "allow" rule or the "always" policy adds, (c) the lane-change siblings. So a second left-turn lane that merges into a one-lane road has no left arrow painted (none at all when left is its only direction), and an added U-turn has no U-turn arrow. The game's own merges and U-turns behave the same. A player-drawn connector is never unsafe, so connectors always show.
- [ ] Turning-lane generator with a cycle of layouts, for a segment (`Alt+Click`) and a junction (`Ctrl+Click`); the same generator serves the city-wide policy and the route applicators in 3.12.
  - Built 2026-12-11, in-game check pending: `LaneArrowUtils.Layouts`. `Alt`+click a lane's button cycles one approach; `Ctrl+D` (`DedicatedTurningLanes` action, rebindable, not checked against vanilla keys `[?]`) cycles the whole junction; after the last layout the arrows are removed. TLM's own rule: with enough lanes each direction gets its own and spare lanes go straight on (layout 1), then one spare to the far-side turn (2), then to the near-side turn (3); with two lanes and three directions the far-side turn gets its own lane (1), then the near-side turn (2). The city-wide policy and the route applicators are open.
  - 2026-12-12, built, not tested in-game: the policy (`PolicyId.DedicatedTurningLanes`, a switch, off by default). Nothing is written to the junctions. In `CustomLaneSystem.Connectors.cs`, `TlmTurningLanes` decides per source group while the junction is built: policy on, the node is a junction (`TlmIsJunction`: the game's `General.Intersection`, no roundabout, no level crossing), the road does not use highway rules, no lane of the group has an arrow or a counted connector, and `LaneArrowUtils.FirstLayoutArrow` has a layout; `TlmApplyArrows` then runs with those arrows in place of stored ones (`policy`). `FirstLayoutArrow` is a list-free twin of the first entry of `LaneArrowUtils.Layouts`, because a Burst job cannot use the lists; the two must be kept in step. `TlmAvailable` works out the directions as `LaneArrowUtils.Collect` does for the tool. Changing the policy: `Systems/Lanes/PolicyRebuildSystem.cs` (see 3.14).
  - In the tool the policy's arrows look like the game's (pale). The first arrow the player sets on such an approach stores all of that approach's arrows as shown (`LaneArrowToolSystem.KeepPolicyLayout`), because an approach with any arrow of the player's no longer follows the policy and its other lanes would otherwise jump back to the game's own.
- [ ] Per-lane arrow panel, anchored at the selected approach.
  - Built 2026-12-11 as buttons on the road, not a panel: `Systems/Tool/LaneArrowToolSystem.cs`, `LaneArrowOverlaySystem.cs`. Select a junction (no separate approach step); each incoming car lane shows up to three round buttons side by side 3.2 m before the junction, one per direction a road leaves in. Tool box button, hotkey `Ctrl+Shift+A`, `Delete` resets the junction, hints and messages. Roundabouts refused. No overlay outside the tool, as in TM:PE.

### 3.4 Priority Signs `[V]`

TM:PE: select a junction; a spot appears on each road entering it; click to cycle Priority -> Yield -> Stop -> Priority. Works on road junctions, tracks and level crossings.

- Priority: right of way. Yield: slow, enter only when no priority vehicle is waiting. Stop: as yield, but always come to a full stop. Setting side roads to Yield fills the empty spots with Priority.
- A reset icon clears the junction.
- Without signs the default is priority to the right (left-hand traffic) or to the left (right-hand traffic).
- `Shift` highlights the route under the mouse: it goes straight ahead through junctions, follows one-way loops to find roundabouts, and stops where no onward road fits.
- `Shift+Click` a segment: signs along the whole route; repeat to cycle patterns.
- `Ctrl+Click` a junction: High Priority Road rules there; again to remove. Does nothing when it cannot tell main road from side road (all roads the same size).
- `Ctrl+Shift+Click` a segment: Roundabout Policies on a roundabout or semi-roundabout, otherwise High Priority Road rules along the route (a roundabout met on the way gets roundabout rules); again to remove.
- Summary overlay of customised junctions while active; persistent overlay optional.
- Sign icons follow the road-sign theme (American by default, Chinese; British and Welsh pending).
- Tuning values in TM:PE's config: how near a conflicting vehicle must be (squared distance 225), how close in arrival time (15), how long a vehicle waits before ignoring the sign (100), approach speed at a yield (2.5) and at a stop (0.1). "Simulation accuracy" in General sets how much CPU the junction checks get.
- Managing priority at junctions is called computationally expensive.

CS2: `CarLaneFlags.Yield`, `Stop`, `RightOfWay` and `General.AllWayStop` exist `[V]`; `LaneSignalType` has `Stop`, `SafeStop`, `Yield`, `Go` `[V]`. Which system assigns them (`LaneSystem` or `LaneOverlapSystem.UpdateLaneFlagsJob`) `[?]`.

- [ ] Component: per segment end, `{ Default, Priority, Yield, Stop }`.
  - Built 2026-12-11, in-game check pending: `Components/PrioritySign.cs`, a buffer on the node of `{ edge, sign }`; no entry means default. Dropped by the validation system when its road no longer meets the node.
- [ ] Apply by overriding the flags on that approach's connection lanes (mechanism from 2.5). Use `AllWayStop` where it fits.
  - Built 2026-12-11, in-game check pending. Read first, `[V]` from the decompile: `LaneSystem.CalculateYieldOffset` gives each source group a value that `CreateNodeLane` turns into a lane flag (1 `Yield`: a side road meeting bigger roads; 2 `Stop`: all-way stop; 0 with lights or a level crossing; -1 `RightOfWay` is used only on roundabouts). `LaneOverlapSystem` (lines 1376-1400) decides who gives way where two junction lanes cross from the difference in those flags: the lane with `Stop` yields, then the lane with `Yield`, then the lane without `RightOfWay`; equal flags fall back to the side rule. `CarLaneSpeedIterator` makes `Stop` lanes halt.
  - TLM: one call after `CalculateYieldOffset` (`TlmYield`, inserted by the port script) replaces the value for a road that has a sign: Priority -1, Yield 1, Stop 2. Nothing else changes. With traffic lights or a level crossing the game's value stands (signs ignored, as TM:PE does by default); tool previews keep the game's value.
  - `AllWayStop` is not written: a stop sign on every approach gives the same lane flags.
- [ ] Signs in the world: find out whether stop and yield sign props follow the lane flags automatically `[?]`.
  - They do, `[V]` `SecondaryObjectSystem.cs:2125-2137`: a sign post near the lane gets the Stop type when the lane has `Stop`, and Yield when it has `Yield`; `SecondaryLaneSystem.cs:448-453` picks the stop-line marking from the same flags. To confirm in-game. There is no "priority road" sign type in that code `[?]`.
- [ ] Tool with sign icons on each approach, a reset icon, and "fill the rest with Priority".
  - Built 2026-12-11, in-game check pending: `Systems/Tool/PrioritySignToolSystem.cs`, `Utilities/PrioritySignUtils.cs`. Tool box button, hotkey `Ctrl+Shift+P`, hints. Click cycles none, priority, yield, stop, none (TM:PE has no "none" in the cycle; it is here so one approach can be undone). Yield or stop fills approaches without a sign with priority, as TM:PE. `Delete` instead of a reset icon. Unset approaches show the game's own rule, read from the junction's lanes. Summary icons within 500 m (nearest 60 junctions); persistent overlay switch. Junctions with signals and roundabouts are refused; Toggle Traffic Lights clears a junction's signs when it adds lights (3.6).
  - 2026-12-12, built, not tested in-game: policy "priority signs count at traffic lights" (`PolicyId.PrioritySignsAtLights`, off by default). Read first, `[V]`: on a lane with a signal the car AI takes the signal branch and never reaches the stop-sign branch (`CarLaneSpeedIterator.cs:398-437`, the `Stop` flag is an `else if` at 438), so a stop sign makes nobody halt at lights. While the signal is `Go` nothing overrides the give-way value, and the lane overlap's own priority decides (1283-1296), which `LaneOverlapSystem.cs:1376-1400` works out from the `Stop` / `Yield` / `RightOfWay` flags of the two lanes; equal flags fall back to the side rule. So a sign at lights decides who gives way between movements that have green together (a turn across oncoming traffic, two streams merging), and nothing else. A `Yield` signal (the moment before a phase, and TLM's turn on red) makes the lane give way to everything whatever its sign (432-434). The game gives no yield flags at lights itself (`LaneSystem.cs:5652-5655`). With the policy on: `TlmYield` no longer stands aside for `General.TrafficLights` (level crossings still), `PrioritySignUtils.GetState` calls a junction with ordinary lights usable, and adding lights no longer clears the signs (`TrafficLightUtils.SetLights`, `keepSigns`). The game then also puts its stop and yield posts and stop lines there.
- [ ] Route highlight on `Shift`, and the three bulk shortcuts (shared with 3.12), each undone by repeating it.
  - 2026-12-12: the high-priority-road and roundabout rules exist as Adjust Roads bundles (3.12), applied and removed from its window; not as shortcuts in this tool.
  - 2026-12-12, built, not tested in-game: the first shortcut. With a junction selected and an approach icon under the cursor, `Shift`+click gives that road priority and every side road yield at each junction along the street; `Shift`+`Ctrl`+click uses stop signs. Rings show the junctions while `Shift` is held. "The same road" is the game's street: `[V]` every road edge has `Aggregated.m_Aggregate` (`Net/Aggregated.cs`), an entity whose `AggregateElement` buffer lists the street's edges in order; `AggregateSystem` (Modification2B) builds it by joining an edge to the edge that continues it best at each node, and only when that edge picks it back (`GetBestConnectionEdge` 312-382, `AddElements` 384-400, `CreateAggregate` 195-229). `PrioritySignUtils.CollectStreetJunctions` takes the nodes where two edges of the street meet and a road outside it brings traffic in; `ApplyAlongStreet` writes the signs. Junctions with traffic lights, level crossings and roundabouts are skipped, the street's two ends are not signed (the street does not pass through there), at most 150 junctions. Not built: undo by repeating, cycling patterns, the high-priority-road and roundabout shortcuts (3.12).
- [ ] Sign themes shared with 3.9 and 3.11.
  - 2026-12-12, built for this tool's icons, not tested in-game: in a North American city the player's yield sign is drawn as the red triangle with a white centre and the priority sign as a thick through-road pictogram, there being no priority diamond (`WorldIconKind.SignYieldNA`, `SignPriorityNA`). The theme test is `Utilities/ThemeUtils.IsNorthAmerican`: the city's default theme prefab is named "North American…" or "NA …", the same test the yellow edge line uses (`MarkingSegmentEmissionSystem.IsNATheme`; repeated, not shared, because markings code was out of this package's reach). Speed and parking icons are untouched.
- [ ] Find out what CS2 does when a yielding vehicle waits very long `[?]`.

### 3.5 Junction Restrictions `[V]`

TM:PE: select a junction; icons at each approach show every toggle and its state; click to toggle. City-wide defaults live in Policies (3.14). `Delete` resets the junction to defaults.

| TM:PE toggle | Where it applies | Behaviour | CS2 mapping | Notes |
|---|---|---|---|---|
| Pedestrian crossing allowed | junction, 2-segment, bend | Path-finding skips a banned crossing. The CS1 paint stays. Banning crossings adds path-finding load. Crossings exist at dead ends, bends and junctions. | `Side.AddCrosswalk` / `Side.RemoveCrosswalk` on `Upgraded` `[V]` | Functional ban. See section 4 for the paint. |
| U-turn allowed | junction, 2-segment | Only from a lane with a far-side turn arrow. Costed as two lane changes so drivers prefer another way round. Off by default at 2-segment junctions unless one side is one-way. Always allowed at dead ends (vanilla). | `CarLaneFlags.UTurnLeft` / `UTurnRight` connection lanes `[V]` | Add or drop the U-turn connection via 2.5. A lane-connector U-turn overrides this toggle. |
| Lane change while going straight | junction | Off by default: vehicles keep their lane across the junction. | Extra straight-to-neighbour connection lanes | Preset over 3.2. |
| Enter blocked junction | junction, 2-segment | Off by default: vehicles wait until there is room beyond the junction. On helps closely spaced junctions and small roundabouts. Applies at once. | No obvious flag. Look at `CarNavigationSystem`, `CarLaneSpeedIterator`, `LaneReservation`, `Game.Vehicles.Blocker` `[V]` names, `[?]` behaviour | Research item. May not be possible without replacing navigation code. |
| Turn on red, near side | junctions with lights | The turn toward the driving side. Works with plain and timed lights. Vehicles stop, then yield. Applies at once. Works best with dedicated turning lanes. | `LaneSignal.m_Signal` set by `TrafficLightSystem` `[V]` | Give the turning lane `Yield` instead of `Stop` during red. Depends on 3.8's signal work. |
| Turn on red, far side | junctions with lights | Only from a one-way into a one-way, and only where near-side is allowed. | as above | Icon direction follows the map's driving side. |

- Summary overlay shows only junctions with changes; persistent overlay optional.
- Level crossings are the only rail junctions supported.

- [ ] Pedestrian crossing toggle, through the vanilla flags. No TLM data.
  - Built 2026-12-11, checked in-game the same day (reported working, then committed): `Systems/Tool/JunctionRestrictionToolSystem.cs` and `Utilities/CrosswalkUtils.cs`. Tool box button, hotkey `Ctrl+Shift+J`, hints.
  - Rules, `[V]` from `CompositionSelectSystem.GetNodeFlags` (lines 498-930): whether an approach has a crossing is `General.Crosswalk` in the node composition of that edge end. The flags for an end are read from `m_Left` when that end's composition is inverted, else `m_Right`; inverted means the start-node end, flipped for prefabs with `InvertCompositionHandedness` when the prefab's handedness differs from the map's (`GetHandednessFlags`, line 481). `CrosswalkUtils.UsesLeftSide` repeats that calculation; the left-hand-traffic branch is not tested `[?]`.
  - `RemoveCrosswalk` removes a default crossing; `AddCrosswalk` adds one where the game built none; the game deletes a flag that changes nothing; dead ends have no crossing and lose both flags. At a node joining only two roads, either road's flag decides for both ends (lines 719-735, 837-882).
  - Toggle: untouched approach gets the opposite of what the game built; a changed approach goes back to default. `Delete` (rebindable `ResetSelection` action, not checked against vanilla keys) resets the selected junction.
  - Icons: selected junction shows every road approach (as built with or without crossing, removed, added); elsewhere only changed approaches, within 500 m, nearest 150.
  - To confirm in-game: the crossing paint and the pedestrian crossing lanes both go when a crossing is removed (section 4's first item), and both come when one is added.
- [ ] Component: per segment end bit set for the toggles vanilla cannot store.
  - Built 2026-12-11, in-game check pending: `Components/JunctionRule.cs`, a buffer on the node of `{ edge, flags }` with `AllowUTurn`, `BanUTurn`, `LaneChange`, `TurnOnRedNear`, `TurnOnRedFar`. Dropped by the validation system when its road no longer meets the node.
  - 2026-12-12, built, not tested in-game: city-wide defaults (3.14) and the "forced off" state they need. Appended flags `NoLaneChange` 32, `NoTurnOnRedNear` 64, `NoTurnOnRedFar` 128; the byte is now full, the layout and `kVersion` are unchanged, and without a policy the three do nothing. Policies: `UTurns` (as built / never / always), `LaneChange`, `TurnOnRedNear`, `TurnOnRedFar`, all at "as the game does" by default. `TlmLaneRules` (lane system) gives an approach the player's U-turn and lane-change flags where set and the policy's otherwise, at junctions only (`TlmIsJunction`); `TurnOnRedSystem` walks every junction with lights while a turn-on-red policy is on, and applies the far side by policy only from a one-way road into a one-way road (worked out from the junction's own lanes). All of it stands aside while the Junction Restrictions feature is off.
  - "Always" U-turn is the existing "allow" rule on every approach: one unsafe connection from the median-side lane, where the road has an opposite carriageway and its composition does not block it. "Never" removes the U-turns the game builds at junctions. Dead ends and points where a road only bends or changes type are not junctions for the policies. Open: `TrafficRulesFile` import keeps only the old flags (`Lanes | TurnOnRed`), so an exported "not here" is dropped on import; that file belongs to the city-settings package.
- [ ] U-turn and lane change, through the lane system (2.5).
  - Built 2026-12-11, in-game check pending: `TlmApplyRules` in `CustomLaneSystem.Connectors.cs`, after the arrows and before the connectors; a lane with connectors takes no part. A U-turn carriageway is found as for the arrows (`NetUtils.IsTurn` reports `uturn`). Ban: the approach's connections there are removed. Allow: when none is left, one is added from the lane nearest the median to the nearest lane of the opposite carriageway; the game still refuses it where the road composition blocks U-turns (`CompositionState.BlockUTurn`), and the icon then shows "allowed" with no lane behind it `[?]`. Lane change: each connection to a carriageway straight ahead gets a sibling to the lane either side of its target, `Unsafe` and merging like the game's own splits.
  - The tool shows the U-turn as the game built it (exists or not, read from the junction's lanes) until the player changes it; a click on an untouched U-turn sets the opposite, a click on a changed one takes the change back, as with crossings.
- [ ] Turn on red.
  - Built 2026-12-11, in-game check pending, without waiting for 3.8: `Systems/Lanes/TurnOnRedSystem.cs`, a small job in `GameSimulation` after the game's `TrafficLightSystem`. `[V]` `TrafficLightSystem.UpdateLaneSignal` gives a lane `Go` in its phase and `Stop` outside it (`Yield` only for a moment before its phase starts); `CarLaneSpeedIterator` (lines 409-435) brakes for `Stop` and treats `Yield` as "give way to everything you cross". The job turns `Stop` into `Yield` on the turning lanes (`TurnRight` / `GentleTurnRight`, or left for the far side) of an approach with the rule. Nothing is tagged on lanes: the job walks the few nodes that carry the rule. Level crossings and moveable bridges are skipped.
  - Differences from TM:PE: vehicles do not come to a full stop first, they roll through when clear; the signal head still shows red. Far side is offered only from a one-way approach into a one-way road, as TM:PE.
  - The near-side icon always shows a right turn; in left-hand traffic the rule applies to left turns but the picture is not mirrored `[?]`.
- [ ] Enter blocked junction.
  - **Not possible without replacing vehicle navigation** (read 2026-12-11, `[V]` `CarLaneSpeedIterator.cs:398-456`). CS2 already does what TM:PE's default does: before any junction lane (a lane with a turn or forward flag, at lights, at a stop sign) a vehicle calls `CheckSpace` and waits when there is no room beyond. Only roundabout lanes skip it. The check is inside `CarLaneSpeedIterator`, part of `CarNavigationSystem`'s Burst job, and reads nothing a mod could set per lane, so "may enter a blocked junction" needs a patched copy of that system. Left out; revisit only if TLM replaces `CarNavigationSystem` for another reason (3.15).
- [ ] Tool: icons at each approach, click to toggle, default vs overridden shown differently, `Delete` to reset.
  - Built 2026-12-11, in-game check pending: each approach now has a row of icons across the road, 4.2 m apart, each rule in a fixed place (crossing in the middle, U-turn on the median side, lane change and near-side turn on red towards the kerb, far-side turn on red beyond the U-turn; mirrored in left-hand traffic). Summary and persistent overlays show the player's rules from the nodes that carry them.
  - 2026-12-12: three looks for lane change and turn on red (`JunctionRestrictionToolSystem.OnOffIcon`): green = allowed by you, red with a slash = banned by you, grey = untouched, drawn lit when the city's policy switches the rule on there (six new icon kinds, 44-49). A click on an untouched rule stores the opposite of the policy's default, a click on a changed one takes the change back, as the U-turn icon already did. A "banned by you" is shown on other junctions only while its policy is on.
- [ ] Only offer each toggle where it applies (the "where" column), and the turn-on-red icons only where the junction has lights.
  - Built 2026-12-11 (`JunctionRuleUtils.Describe`): U-turn where the road also has lanes leaving the junction; lane change where a road lies straight ahead and either side has two lanes; turn on red only with ordinary traffic lights. Rules stay saved when lights are removed and apply again when they return.

### 3.6 Toggle Traffic Lights `[V]`

TM:PE (docs page plus its source `ToggleTrafficLightsTool.cs` and `TrafficLightManager.cs`, read for behaviour only):

- Click a junction: lights on if it had none, off if it had them. Right-click or `Esc` leaves. Hint text: "Click junctions to toggle traffic lights".
- Applies to road junctions, 2-segment junctions ("may work, unreliable" on transition nodes) and train junction nodes.
- Icons on every suitable junction near the camera, three states: no light, normal light, timed light. The hovered junction gets a ring, drawn differently while the button is held. Icons go when the tool closes; there is no persistent overlay for plain lights.
- Eligible in the source: at least two road segments, or two train segments, or two monorail segments, or one segment with a pedestrian lane. Other nodes are ignored silently.
- Refused with a message: removing lights at a level crossing (mandatory there), and removing lights that belong to a timed program (protected; remove the program first).
- Toggling removes the priority signs at that junction.
- Described as the safe version of the game's own Traffic Routes > Junctions view, because it cannot destroy a timed program.
- Cannot be switched off in Maintenance; costs no performance.
- Policy "Automatically add traffic lights if applicable": the game adds lights to big junctions when on. Maintenance "Remove all existing traffic lights" removes plain lights everywhere and skips timed ones; the docs tell the player to switch the policy off as well, or lights come back.
- Lights that do not appear are a road asset without light props; mixed light styles come from mixed road assets.

CS2: `General.TrafficLights` and `General.RemoveTrafficLights` upgrade flags; node component `Game.Net.TrafficLights`; road prefab flag `RoadFlags.PreferTrafficLights` `[V]`. Rules, `[V]` from `CompositionSelectSystem.cs:943-966`, `NetToolSystem.cs:8443-8497` and `3660`, `NetComponentsSystem.cs:78-153`:

- **Eligible:** the node is an intersection or has a crosswalk (so a 2-edge node with a crossing counts), and is neither a roundabout nor a level crossing. Elsewhere vanilla clears lights and deletes all three flags (`TrafficLights`, `RemoveTrafficLights`, `AllWayStop`).
- **Default on or off:** lights are on by default when a connected road has `RoadFlags.PreferTrafficLights` and there are enough approaches (line 945). This is CS2's built-in "automatically add traffic lights". On a default-on junction, `RemoveTrafficLights` or `AllWayStop` turns them off. On a default-off junction, `TrafficLights` turns them on. Vanilla strips whichever flag repeats the default.
- **What to write** (same result as the vanilla upgrade tool): on = set `TrafficLights`, clear `RemoveTrafficLights` and `AllWayStop`; off = set `RemoveTrafficLights`, clear `TrafficLights`. Read the current state from the node's `Game.Net.TrafficLights` component (without `TrafficLightFlags.LevelCrossing`).
- **Level crossings** always carry signals (`TrafficLights` component with the `LevelCrossing` flag) and cannot be switched off, as in TM:PE.

Spec for TLM. Built 2026-12-11 where noted and checked in-game the same day (reported working, then committed). This confirms the direct write from 2.2: setting `Upgraded` on the node and tagging it and its neighbours `Updated` makes the game rebuild the junction.

- [ ] Tool `TrafficLightToolSystem` on `TLMToolSystemBase`: click toggles the hovered junction by writing the node's `Upgraded` flags as above and adding `Updated` to the node and its edges (the direct write from 2.2). No TLM data. Free, like TM:PE. Always available (no feature switch).
  - Built. The flag logic is `Utilities/TrafficLightUtils.cs` (`GetState`, `SetLights`, `MarkJunctionUpdated`). `Updated` goes on the node, the edges that start or end at it, and those edges' far nodes; which neighbours vanilla tags was not traced in the decompile, so this is the cautious choice `[?]`.
  - A click on a road within 8 m of a junction counts as a click on that junction.
  - `Esc` closes the tool. Right-click closes it too, but only as a click (released within 0.35 s and 6 px), so turning the camera with the right button does not.
- [ ] Icons on every eligible junction within the overlay distance, built on the shared icon layer (3.0): no light, light, locked (level crossing now; custom program when 3.8 exists).
  - Built: within 500 m of the camera, nearest 150. The junction list is rebuilt every 0.5 s, when the camera moves 25 m, and every frame for a moment after a click. Roundabouts get no icon.
- [ ] Hover ring on the eligible junction under the cursor; pressed look while the button is held.
  - Built: cyan ring sized from the node geometry, white while pressed, orange over a level crossing or roundabout.
- [ ] Refusal messages in the hints panel for level crossings, roundabouts and (later) custom programs. Other nodes: no icon, no reaction.
  - Built for level crossings and roundabouts.
- [ ] Adding lights clears `AllWayStop`; toggling clears TLM priority signs at that node once 3.4 exists.
  - Both built: adding lights removes the node's priority signs (2026-12-11, in-game check pending).
- [ ] Policy "Automatically add traffic lights": off means no junction gets lights by default. CS2 decides this inside `CompositionSelectSystem`, so it needs either `RemoveTrafficLights` written on every default-on junction (and kept up as roads are built) or a change to that decision `[?]`. Decide with 2.5.
  - 2026-12-12, built, not tested in-game, without replacing a game system: `PolicyId.AutoTrafficLights` (on by default) and `Systems/Lanes/TrafficLightChoiceSystem.cs`, registered with `UpdateBefore<TrafficLightChoiceSystem, CompositionSelectSystem>(Modification3)`. `[V]` the game decides in `CompositionSelectSystem.GetNodeFlags`: default lights need a connected road with `RoadFlags.PreferTrafficLights` (577) and enough approaches (945); the node's `RemoveTrafficLights` flag switches them off (947-950); the flag is deleted where it changes nothing (959, 965, applied at 1142-1185); `NetComponentsSystem` (Modification4, 78-153) then adds or removes the node's `TrafficLights`. With the policy off the system writes `RemoveTrafficLights` on the nodes of edges being rebuilt that have a road preferring lights, no light or all-way-stop flag and no record of the player's, and marks them `TrafficLightChoice.PolicyOff`; the game deletes the flag again where the junction would have had no lights anyway, and the mark is then taken off on the system's next update. Level crossings and moveable bridges are not written to (the game ignores the flag there, 943 and 964). Lights the player added stay: a `TrafficLights` flag, or the `PlayerOn` record (needed because the game deletes that flag on a junction that has lights by default). Switching the policy: `PolicyRebuildSystem` rebuilds the junctions whose lights nobody chose (off), or clears flag and mark on the `PolicyOff` nodes (on), a hundred per frame.
  - Tool previews are not touched (Temp), so a preview can show lights the built junction will not have.
- [ ] Maintenance "Remove all traffic lights": `RemoveTrafficLights` on every node with plain lights, skipping level crossings and custom programs, behind a confirmation; tells the player about the policy above.
  - Built: a button with a confirmation in the options page (Maintenance group), disabled outside a loaded city; `TrafficLightMaintenanceSystem` carries it out. Its description says new large junctions still get lights, since the policy does not exist yet.
  - 2026-12-12: the description now names the policy. The button writes flags only and records no choice per junction (`SetLights(..., remember: false)`), as before.
- [ ] Remember an explicit "no lights" on a junction that has none by default (vanilla stores nothing there, so lights appear if the road is later upgraded). Needs a small TLM component; TM:PE keeps this choice.
  - 2026-12-12, built, not tested in-game: `Components/TrafficLightChoice.cs`, a one-byte component on the node (`kVersion` 1; `PlayerOff`, `PolicyOff`, `PlayerOn`). The tool records its choice with every click (`TrafficLightUtils.SetLights`). Where the choice is lost today, `[V]`: `CompositionSelectSystem.cs:959` and 965 put `RemoveTrafficLights` among the obsolete flags whenever the junction has no lights by default at that moment, and 1142-1185 delete it from the node's `Upgraded`; after a later upgrade to a road that prefers lights nothing is left to stop them. `TrafficLightChoiceSystem` writes the flag again on a `PlayerOff` node each time its roads are rebuilt, just before that game system runs. Lights asked for afterwards with the game's own road tool (a `TrafficLights` flag) end the record. "Reset all traffic rules" removes the record together with the flags (`TrafficLightUtils.ResetToDefault`), but only reaches nodes that still carry a road-upgrade flag or another rule (the query is `CityMaintenanceSystem`'s). Junctions toggled before this existed have no record and behave as before.
- [ ] Rail junctions: find out how CS2 signals track junctions before promising TM:PE's train-junction support `[?]`.
  - Read 2026-12-12, `[V]`. The game's road tool offers the traffic-light upgrade only on nets whose prefab has the flag in `NetData.m_GeneralFlagMask` (`Tools/NetToolSystem.cs:8148`, 8318), and `Prefabs/NetInitializeSystem.cs:142-145` gives that flag to nets with a Road, PublicTransportRoad or TramTrack layer: not to train or metro tracks. Built for tram tracks: `TrafficLightUtils.GetState` now also accepts a junction whose nets carry that mask, so a junction of tram tracks alone can be toggled like a road junction (same flag, same rebuild). Whether tram-track prefabs have signal objects to show is not known `[?]`.
  - Train and metro junctions: not enabled. The code behind the flag does not look at the net type (`CompositionSelectSystem.cs:941` takes the node's flags as they are, `LaneSystem.cs:7270-7274` gives track lanes a `LaneSignal` under `General.TrafficLights`, `TrafficLightInitializationSystem.cs:290` groups every lane that has one, `TrainLaneSpeedIterator.cs:187-213` stops trains at `Stop`), so writing the flag directly would most likely make trains obey signals that cycle like a road junction's. But the game never does this itself, those prefabs are not known to carry signal objects, and trains already keep apart by reserving track, so it would be invisible red lights with no gain. Left out until someone wants it enough to test it `[?]`.
- [ ] Tool box button, rebindable hotkey, hint line, underground toggle.
  - Built: button, hotkey (default `Ctrl+Shift+T`, not checked against vanilla or other mods' keys), an "activate" button in the options, hint lines. The underground toggle is open.
- [ ] README: no lights on CS2 roundabouts (vanilla rule).
- 2026-12-12: removing a junction's lights with the tool (and "remove all traffic lights", which goes through the same `TrafficLightUtils.SetLights`) also removes its manual setting or timed program (`TrafficLightProgramUtils.Remove`); lights removed any other way are caught by `TrafficLightProgramValidationSystem` (3.8). TM:PE's protection of timed junctions against this tool is not built: the prompt for 3.7/3.8 asked for removal instead.

### 3.7 Manual Traffic Lights `[V]`

TM:PE (legacy page; the new page is a stub awaiting a UI overhaul): click a junction to take its lights over by hand.

- Every approach except outgoing one-ways gets a large vehicle light and a small pedestrian light, a counter showing roughly the seconds since the light last changed, and a "Change Mode" button.
- Click the vehicle light to switch red / green. The pedestrian light follows it while in Auto; clicking its yellow header switches it to Manual, where it is toggled freely.
- "Change Mode" cycles between one light for the approach and separate lights per direction (left, forward, right). Separate lights only make sense with separate lanes per direction (3.3).
- Leaving the mode resets the junction to game control. Nothing is saved. It is presented as practice for timed lights.

- [ ] Build on 3.8: a manual program is a custom program that never advances by itself and is discarded on exit.
  - 2026-12-12, built, not tested in-game: `Systems/Tool/ManualTrafficLightToolSystem.cs` (tool key `manualTrafficLights`, `Ctrl+Shift+N`). Unlike TM:PE the setting is kept: it is a `TrafficLightProgram` of kind Manual (one step that never advances) and stays, saved with the city, until the player clicks AUTO in the junction's middle or presses the reset key. Taking control starts from what the junction shows at that moment (the lanes whose `LaneSignal.m_Signal` is Go), so nothing changes until a light is clicked. A light switched from green to red goes through the game's amber and all-red (the snapshot step described under 3.8). Per approach one light per way through the junction that exists (left, ahead, right, U-turn, from the junction lanes' `CarLaneFlags`) and one per signalled crossing. No "change mode" between one light and per-direction lights: the lights are always per direction. Refused on junctions with a timed program, level crossings and moveable bridges.

### 3.8 Timed Traffic Lights `[V]`

TM:PE (legacy page):

- **Create:** choose the tool, click one junction, optionally more junctions to form a group, then "Setup timed traffic light".
- **Steps:** "Add step", set every approach's vehicle and pedestrian lights, enter a minimum and a maximum time, "Add". At least two steps. Steps can be moved up and down, edited (times) and deleted.
- **Per-direction lights:** each approach can show one light or separate left / forward / right lights ("Change Mode", as in 3.7).
- **Run:** Start, Stop, and Skip to force the next step while running.
- **Adaptive timing:** a step always runs its minimum time. After that it stays while roughly more vehicles are flowing than waiting, and ends when waiting outweighs flowing or the maximum is reached. The measure is total vehicle length divided by segment length. Config: compare by mean or by total, default flow-to-wait ratio 0.8, smoothing factor 0.1 to damp spikes.
- **Sensitivity slider** per step: left favours keeping the flow going (longer greens), right favours short bursts.
- **Switch condition** per step, checked continuously after the minimum time: flow < wait (default); flow > 0 (first vehicle able to pass); wait > 0 (first vehicle made to wait); flow = 0 (nobody passing); wait = 0 (nobody waiting). The extra conditions exist for cases such as rail switches.
- **Test mode:** "stay in current step" while running; the panel shows average flow and average wait live, and the step turns green (would stay) or red (would switch) as the slider moves.
- **Pedestrian lights:** Auto or Manual per approach, per step. Auto shows red when vehicles going straight have green, or when the far-side turn has green (left turn in right-hand traffic). A pedestrian light that is never green anywhere in the program is forced to permanent green, and citizens are steered away from crossing there.
- **Vehicle-type lights:** an approach with a lane reserved for buses and/or taxis, trams, monorails, cargo trucks or service vehicles (by road design or by Vehicle Restrictions) automatically gets a separate light for that group.
- **Groups:** "Add junction to this traffic light" (joining a junction that belongs to another group merges the groups) and "Remove junction".
- **Copy and paste:** Copy on a junction, then click a junction without a program; right-click cancels. Single-junction programs only. A program copied while running starts running where pasted.
- **Rotate left / right:** shifts the program round the approaches, mainly to fix orientation after a paste.
- Persistent summary overlay optional. Timed junctions are protected from Toggle Traffic Lights, from "remove all traffic lights" and from the Adjust Roads clear button.
- Policy: vehicles follow priority rules at junctions with timed lights (yield on unprotected turns). The Junction Routes guide names the three cases a signal plan has to handle: unprotected turn (right of way, risk of conflict), permissive turn (may enter, must yield), protected turn (waits for its own green).
- Not available in the asset editor.

CS2: `Game.Net.TrafficLights` has `m_State`, `m_Flags`, `m_SignalGroupCount`, `m_CurrentSignalGroup`, `m_NextSignalGroup`, `m_Timer`; `TrafficLightState` is `None, Beginning, Ongoing, Ending, Changing, Extending, Extended`; each lane's `LaneSignal` has `m_GroupMask`, `m_Signal`, `m_Priority`, `m_Petitioner`, `m_Blocker`. `TrafficLightInitializationSystem` assigns lanes to groups; `Game.Simulation.TrafficLightSystem` steps the groups. `[V]` for names, `[?]` for exact behaviour.

- [ ] Read both systems fully before designing. The group mask on `LaneSignal` suggests custom phases can be expressed as custom group assignments, with vanilla still doing the stepping.
- [ ] Components: per-node program `{ steps[], per-step light state per approach and direction and vehicle group, pedestrian mode and state, min, max, switch condition, sensitivity }`; group membership for multi-junction programs; running / stopped state.
- [ ] Systems: either patched copies of the two vanilla systems, or a TLM system that takes over nodes carrying a custom program and leaves the rest to vanilla. Prefer the second.
- [ ] Flow and wait measurement per approach (`LaneSignal.m_Petitioner` / `m_Blocker` look like the vanilla hooks `[?]`), with smoothing and the five switch conditions.
- [ ] Automatic pedestrian lights with TM:PE's rules, including the never-green safeguard.
- [ ] Separate lights for reserved lanes (bus, tram, and whatever 3.10 can express).
- [ ] Panel: step list with reorder / edit / delete, light editor in the overlay, per-direction mode, start / stop / skip, test mode with live flow and wait, copy / paste, rotate, group editing.
- [ ] Protection: a node with a program is locked against 3.6, the bulk removals and the 3.12 clear button.
- [ ] Preset generators so players rarely build programs by hand: protected left turns, split phasing, pedestrian scramble (TLM extra; TM:PE has a "quick setup" outside these docs).
- [ ] Pedestrian signals tie in with 3.5 and section 4.
- 2026-12-12, Manual and Timed Traffic Lights built, not tested in-game.
  - **Route taken: no game system replaced.** `Systems/TrafficLights/TrafficLightProgramSystem.cs` (namespace `TrafficLanesMarkings.Systems.Signals`: a namespace named `TrafficLights` would hide `Game.Net.TrafficLights` from every other TLM system namespace) is registered with `UpdateAfter<TrafficLightProgramSystem, TrafficLightSystem>(GameSimulation)` and has the game system's update interval (4), so it inherits its frame offset and runs in exactly its frames, right after it. `[V]` `UpdateSystem.cs:161-164` (registration), `224` (interval and offset), `404-420` and `440-487` (an after-system with the same interval and no offset of its own takes the target's offset). `[V]` the game system runs every 4 frames and steps each junction once every 64 (`TrafficLightSystem.cs:728-731`, `747`; `SimulationUtils.cs:155-158`).
  - **Nobody sees the game's value.** Every reader of a signal comes before `TrafficLightSystem` in the phase and reads in the next frame: `CarNavigationSystem` (`SystemOrder.cs:321`, signals read in `CarLaneSpeedIterator.cs:398-435`), `TrainNavigationSystem` (323), `HumanNavigationSystem` (354, `HumanNavigationSystem.cs:718-721`, `1183-1209`), `ResidentAISystem` (363); `TrafficLightSystem` is at 544 `[V]`. The program job writes `LaneSignal` and `Game.Objects.TrafficLight`, so the job system orders it after the game's job and before any later reader. Light props: `SecondaryObjectSystem` (Modification4B) computes a new prop's state from the node's `TrafficLights` with the game's masks; the program system corrects it within 4 frames.
  - **Why the other route was not needed**: the game's per-lane `m_GroupMask` and its cycle stay untouched. `TrafficLightInitializationSystem` groups lanes by start direction and puts opposite straight approaches in one group (`TrafficLightInitializationSystem.cs:367-501`, combining at 445), so its masks cannot express split phasing, and rewriting them would also need the props' masks (`SecondaryObjectSystem.cs:3621-3622`), which only a rebuild sets. Instead the program decides per lane from roads and directions, and the game's cycle carries on underneath, so stopping or removing a program hands the junction back at the game's next step with no rebuild.
  - **Change-over**: the game's own static `TrafficLightSystem.UpdateLaneSignal` (779-873) and `UpdateTrafficLightState` (875-972), called with a virtual `TrafficLights` whose group 1 is "green in the step being left" and group 2 "green in the step coming"; per lane the mask is built from the program. Those functions read the previous signal, which the game's own update may just have changed, so the signal is computed from the start of the step each time: Ongoing, then Ending (amber, `SafeStop`), Changing (all red), Beginning (`Yield`) up to the current phase. Durations are the game's, in frames: 128 / 64 / 64 (`TrafficLightSystem.cs:268-333`: Ending 2 steps, Changing 1, Beginning 1, a step being 64 frames). `[V]` the game calls the same static from a Burst job (`TrafficLightInitializationSystem.cs:605`).
  - **`m_Blocker`**: the game names the vehicle holding the green there (`TrafficLightSystem.cs:387-411`); on program lanes it is cleared. Petitions (`m_Petitioner`, `m_Priority`, queued by `CarNavigationSystem.cs:2580-2598`) are left to the game.
  - **Matching lanes to roads**: a junction car lane's `Lane.m_StartNode` is owned by the road it comes from (`PathNode.GetOwnerIndex`, `PathNode.cs:113`; as in `TurnOnRedSystem`), its direction from `CarLaneFlags` (U-turn, turn left / gentle left, turn right / gentle right, otherwise ahead). Crossing lanes have path nodes owned by the node (`LaneSystem.cs:8346-8357`) and only the ones that cross a road get a signal (`8378`), so a crossing is given to the road whose direction from the junction best matches the direction to its middle. Props: each lane goes to the prop the game gave it (`SecondaryObjectSystem.cs:2075-2120` vehicles, `2318-2367` crossings; forward direction from the rotation, `1548`), kept to props whose game mask contains the lane's.
  - **Data** (`Components/TrafficLightProgram.cs`, all `kVersion` 1, on the node): `TrafficLightProgram` (kind, Running, leader, step, next step, phase, frames, road count), buffers `TrafficLightStep` (min, max, name) and `TrafficLightStepLight` (edge, step, green movements). Test, Hold and Skip are not saved. Step 255 is the snapshot of what was shown when a shown light is switched or a program takes over, so that change also goes through amber. Groups: each member stores its leader node; the game writes and remaps an entity in a mod's saved component like its own (`LaneSignal.cs:21-27` saves entities the same way). A city saved before this loads with no programs.
  - **Validation**: `Systems/TrafficLights/TrafficLightProgramValidationSystem.cs`, Modification5, on program nodes that are Updated or Deleted: lights gone or a level crossing → program removed; a road removed or replaced (a split replaces the edge) → its lights dropped and one log line, program removed when nothing green remains; a road added → one log line, red until set; a group whose leader went → the first remaining member leads. `[V]` `ConnectedEdge` is not saved and is rebuilt in the Deserialize phase (`ConnectedEdgeSystem.cs:38-48`, `SystemOrder.cs:850`), so it is complete before the first Modification phase after a load.
  - **Adaptive timing, `[V]` game data used**: the `LaneObject` buffer of a lane (the vehicles on it; curve position `.x` as `TrafficLightSystem.cs:596` reads it). Wait = vehicles within 60 m of the junction on the road lanes leading in (`EdgeLane.m_EdgeDelta` touching the node) none of whose junction lanes shows Go or Yield; flow = the same on lanes with one that does, plus the vehicles inside the junction on lanes showing Go. Measured every 16 frames, summed over a group; after the minimum a step ends when wait > flow, at the maximum in any case. `LaneFlow` and `Road.m_TrafficFlow*` were read and not used: they are averages for the info view (`LaneFlow.cs`), too slow for a step decision.
  - **Time**: frames counted by the program system, which runs only with the simulation (`SimulationSystem.cs:221-224` no steps while paused, `238` 60 frames a second at speed 1, `277-287` GameSimulation once per frame).
  - **Tool and panel**: `Systems/Tool/TimedTrafficLightToolSystem.cs` (`timedTrafficLights`, `Ctrl+Shift+G`), `Systems/UI/TLMUISystem.TrafficLights.cs`, UI `mods/traffic-lights-panel.tsx`, `hooks/useTrafficLights.ts`. Presets in `Utilities/TrafficLightProgramUtils.cs`: Opposite (pairs of roads facing each other ahead + kerb-side turn, then their far-side turns and U-turns as a protected step; a road without a partner gets a step of its own), Split (one step per road), Empty; Add pedestrian step (scramble). Crossings in a preset are green where no green movement of the step enters or leaves that road, turns not counting in an "ahead" step, as in the game's own grouping (`TrafficLightInitializationSystem.cs:503-575`).
  - **Groups**: one timeline at the leader; steps (count, order, names, times) are edited at every member, lights are per junction. Joining: a junction without a program joins with every light red; one with a timed program must be on its own with as many steps; a junction already in a group is refused (TM:PE merges groups; not built). Presets and Paste are refused in a group; Rotate is allowed.
  - Open: separate lights for reserved lanes; TM:PE's other switch conditions and sensitivity slider; automatic pedestrian lights and the never-green safeguard; group merging; a light prop has one vehicle head per road, so it shows green when any way from that road is green; the hand-back to the game when a program stops is the game's next step and can switch a green lane straight to red (the game's cycle is in a state of its own) `[?]`; key bindings not checked against other mods.

### 3.9 Speed Limits `[V]`

TM:PE: a floating **speed palette** (draggable by its title bar; size and opacity follow the UI settings) plus speed icons on the map.

- **Mode buttons:** segment or lane; override or default-speed; km/h or mph.
- **Speed bar:** reset-to-default, the speed values, unlimited.
- **Set:** pick a speed, click a speed icon on the map. `Shift+Click` applies along the route (override mode only).
- **Default-speed mode:** icons turn green and circular; clicking sets the default for that network asset on all its elevations (ground, elevated, bridge, slope, tunnel). Reset in this mode restores the asset's own speed.
- **Unlimited:** removes the limit, so vehicles run at their own top speed (meant for high-speed rail).
- **Keys:** hold `Ctrl` to flip segment/lane temporarily; hold `Alt` to flip override/default; `Alt+0..9` picks a speed (1 = 10, 6 = 60); `-` / `=` (or numpad) step the picked speed by 5; `/` unlimited; `Delete` / `Backspace` picks reset.
- Applies to roads and to metro, train, monorail, tram and trolleybus tracks. A tram track inside a road gets the road's speed.
- Sign themes set the look and the unit: American, British (mph); Brazilian, Canadian, French, German, Indonesian, Japanese, South Korean, Swedish (km/h).
- Path-finding cost is segment length divided by speed limit, so limits steer routes as well as speed.
- Roundabout Policies can set speed from curvature for a whole roundabout. Highway guide: build a speed gradient along ramps (fast at the highway end, slower at the street end).
- Icons for nearby roads while active; persistent overlay optional. No performance cost.
- Ignored by emergency vehicles on a call, reckless drivers, and evacuation buses when their policy is on.

CS2: `Game.Net.CarLane.m_SpeedLimit` and `m_DefaultSpeedLimit`, `TrackLane.m_SpeedLimit`, prefab `RoadData.m_SpeedLimit` `[V]`. District and city modifiers exist (`DistrictModifier`, `CityModifier`) `[V]` and may change speed `[?]`.

How the game handles speed `[V]` (1.7.0f1):

- `LaneSystem` writes the road prefab's speed (`RoadComposition` / `TrackComposition.m_SpeedLimit`, m/s) into `CarLane.m_DefaultSpeedLimit` of edge lanes and into `TrackLane.m_SpeedLimit`; a junction lane gets the mean of the two lanes it joins (`ConnectPosition.m_CompositionData`).
- `Pathfind.LaneDataSystem` sets `m_SpeedLimit = m_DefaultSpeedLimit` for every `Updated` car lane, then applies the district modifier `StreetSpeedLimit` and the city option `UnlimitedHighwaySpeed` (111.11 m/s). So a value put into the default stacks with policies by itself.
- `PathUtils` takes `m_MaxSpeed` of a path edge from `m_SpeedLimit`; `CarLaneSpeedIterator` and `VehicleUtils.GetMaxDriveSpeed` drive by it; emergency vehicles get a factor (`GetSpeedLimitFactor`).
- `SecondaryObjectSystem` places a `TrafficSignType.SpeedLimit` sign where the default speed of the lanes entering a node differs by more than 1 m/s from the lanes leaving it, and picks the sign prefab whose `TrafficSignData.m_SpeedLimit` is nearest to the lane's default speed times 3.6.
- A lane the lane system reuses gets its components set again and is tagged `Updated`, so a changed speed reaches existing lanes.
- Splitting an edge (a new junction on it): `GenerateEdgesSystem.SplitEdge` builds two new edges and copies a fixed list of game components; `ApplyNetSystem` tags the original `Deleted` in the same frame. Replacing a road by another type keeps the edge entity (`UpdateComponent` onto `Temp.m_Original`).
- `[V]` 2026-12-11, from the sign prefabs' `TrafficSignData`: the simulation runs at twice the number on a sign. `EU_Speedlimit40` stands for 80 km/h, `EU_Speedlimit120` for 240; `NA_Speedlimit25` for 60, `NA_Speedlimit70` for 240. So the tool shows m/s times 1.8 as km/h (`SpeedUnits`). The North American signs are not conversions of the European ones (25 mph stands where Europe shows 30 km/h), so the tool's mph, a plain conversion, can differ from a North American sign by a few mph.

- [ ] Component: per-edge override, optional per-lane override, with "unlimited" as a value.
  - Built and checked in-game 2026-12-11: `Components/SpeedLimit.cs`, a buffer on the edge; lane -1 is the whole road, a lane entry wins over it and stores the lane layout signature; unlimited is 111.11 m/s, the game's own value.
- [ ] System after lane generation writes `m_SpeedLimit` on the edge's lanes (and the node lanes that belong to it), then tags `PathfindUpdated`. Check how `m_DefaultSpeedLimit` is used so modifiers still stack correctly.
  - Done differently, checked in-game 2026-12-11: not a system after lane generation but three hooks inside it (`TlmSpeed`, `CustomLaneSystem.Speed.cs`; port script 5h), which replace the prefab speed where edge lanes and junction connect positions take it. Nothing to redo when lanes are rebuilt, and signs, policies and path costs follow by the game's own code. A master lane over driving lanes with different limits gets their mean. Cost: the tool needs TLM's lane system, so `UseVanillaLaneSystem` switches it off.
  - `SegmentRuleSystem` (Modification4, before the lane system): copies an edge's limits to the pieces when the edge is split, and drops lane limits whose lane layout changed.
- [ ] Per-prefab defaults: a settings table applied the same way, not by editing prefabs at runtime (the comment in `Setting.cs` records that refreshing prefabs in a live world crashed). Stored per city.
  - Not built. It needs the per-city settings store (3.0) and a rebuild of every edge of that road type when a default changes.
  - Built 2026-12-12, not tested in-game. `Components/RoadTypeSpeed.cs`: a buffer on the game's city entity (the entity the policies live on, 3.0), one entry per road type with a default: the prefab's type name and name, as the game names a prefab in a save `[V]` (`Prefabs/PrefabID.cs:38-44`; `Serialization/PrefabReferences.cs` turns an entity's prefab into that id on save and back on load), plus the speed. Not a policy slot: those are fixed ints, and a default per type is an open list. `Systems/Lanes/RoadTypeSpeedSystem.cs` (Modification1) is the store (`Set`, `TryGet`, `Version`), matches the names to the installed net prefabs after each load (a type that is not installed keeps its entry and does nothing), and rebuilds the roads of a changed type that have no limit of their own, 100 per frame. `TlmSpeed` reads the buffer through a `BufferLookup` on the city entity (port script 5f: `m_TlmTypeSpeeds`, `m_TlmCityEntity`): lane limit, else road limit, else type default, else the prefab's speed; a few entries at most, read only for lanes being built. Tool: third mode "Road type" in the window; `Road's own` in that mode removes the default; green-rimmed icons (`WorldIconKind.SpeedTypeDefault` / `...Mph`, 52 and 53) mark roads that follow a default.
- [ ] Palette window with the three mode buttons and the speed bar; the key set above; temporary mode flips on held keys.
  - Built and checked in-game 2026-12-11: `mods/speed-palette.tsx`, shown while the tool is active whether or not the tool box is open; Road / Lane, km/h / mph, the speeds, "Road's own" and "No limit". Keys: `=` / `-` step, `/` no limit, `Delete` road's own, `Ctrl` held flips road / lane. Left out: the override / default button (no default mode yet), `Alt+0..9`, and saving the window position.
- [ ] Speed icons per segment or per lane, default look vs override look, route apply on `Shift+Click`.
  - Built and checked in-game 2026-12-11. `WorldIcon.label` puts a number on an icon. The route is the stretch through nodes where the same road type simply continues; lanes are matched across edges by their place across the road, mirrored where an edge runs the other way.
- [ ] Track speed limits.
  - 2026-12-12: a speed from the radius for player-built one-way rings exists as an Adjust Roads button (3.12), not in this tool.
  - Built with the rest (train, tram, subway edges above ground; the raycast does not reach underground yet), checked in-game 2026-12-11.
- [ ] Unit and sign theme options (shared with 3.4 and 3.11).
  - Unit built (option "Speeds in mph", also in the window); round sign for km/h, upright sign for mph. Country looks not built.
  - 2026-12-12, not tested in-game: the look now follows the city's theme (`ThemeUtils.IsNorthAmerican`, as Priority Signs does), the unit stays the player's: round sign in a European city, upright sign in a North American one, icons and window alike (the `...Mph` icon kinds keep their names and mean the upright sign). In a North American city with mph the speeds on offer are the sign-post numbers 25, 30, 35, 45, 55, 65, 70, each mapped to the internal speed of the European sign 30, 40, 50, 60, 80, 100, 120 (`SpeedUnits.kNaSignsMph`; the pairing is the one logged from `TrafficSignData` on 2026-12-11, above), plus 40, 50 and 60 as plain conversions; a road at one of those internal speeds is labelled with its sign number. Elsewhere mph stays a plain conversion.
  - 2026-12-12, also not tested in-game: `Shift`+`Alt`+click sets the whole named street (`SpeedLimitUtils.CollectNamedRoad`): the edges of the road's aggregate `[V]` (`Net/Aggregated.cs`, `Net/AggregateElement.cs`; `Net/AggregateSystem.cs:195-229, 384-397` builds the list by walking from road to road through the nodes, one prefab per aggregate), each oriented by walking the shared nodes from the clicked edge so `MapLane` can mirror lanes. The window position is saved (hidden setting `SpeedPaletteLayout`, trigger `SetSpeedPaletteLayout`, as `ToolboxLayout`). Underground tracks: see 2.3; the icons then show tunnels and lowered roads only (`SpeedLimitUtils.GetLayer`, the composition flags `NetUtils.GetCollisionMask` reads, `Net/NetUtils.cs:589-610`).

### 3.10 Vehicle Restrictions `[V]`

TM:PE: click a road or rail segment; each lane shows a row of vehicle icons; click to switch a category between allowed and discouraged.

- Road categories: cars (with motorbikes), buses (passenger, sightseeing, evacuation), taxis, trucks (all industry trucks and vans), services (all, including emergency), emergencies (sirens on). Rail: passenger trains, cargo trains.
- `Shift+Click` an icon applies that change along the route.
- It is a path-finding penalty, cumulative along a route, not a wall. Policy "vehicle restrictions aggression" sets the multiplier: low 10, medium 100, high 1000, strict infinite. A route whose penalty is too high with no alternative is cancelled: the vehicle does not spawn, or despawns.
- Policy "Ban private cars and trucks on bus lanes": bus lanes become buses-only, except for vehicles spawning, delivering or arriving. In path-finding a bus on a bus lane costs 0.1 and a regular vehicle on one costs 10. A normal lane restricted to buses is not a "preferred" bus lane, so buses may still avoid it.
- Vanilla district policies (heavy traffic ban factor 10, old town factor 5, and others) stack on top as a separate layer.
- Not possible in TM:PE: bicycles, local vs regional traffic, vans vs trucks vs trailers, per-industry, per-asset. Paths get no icons.
- Reckless drivers and emergency vehicles on a call ignore restrictions.
- Icons for nearby segments while active; persistent overlay optional. Adds path-finding work; can be switched off in Maintenance.

CS2: `CarLaneFlags.PublicOnly`, `ForbidBicycles`; `Game.Pathfind.RuleFlags` has `ForbidCombustionEngines`, `ForbidTransitTraffic`, `ForbidHeavyTraffic`, `ForbidPrivateTraffic`, `ForbidSlowTraffic`, `AvoidBicycles`; `PathfindCarData.m_ForbiddenCost`; `CarLane.m_AccessRestriction`; `CarLaneData.m_RestrictedCarTypes` `[V]`. How rule flags reach individual lanes (district policies today) `[?]`.

How the game keeps vehicles off lanes `[V]` (1.7.0f1). There are two separate mechanisms:

- **Rules, a cost.** A path edge has `PathSpecification.m_Rules` (`RuleFlags`: forbid combustion engines, transit traffic, heavy traffic, private traffic, slow traffic; avoid bicycles). `LanesModifiedSystem.GetRuleFlags` sets them from the policies of the districts on either side of the road; `PublicOnly` lanes add `ForbidPrivateTraffic`, highways `ForbidSlowTraffic`. Each route request names the rules it ignores (`PathfindParameters.m_IgnoredRules`, from `VehicleUtils.GetIgnoredPathfindRules` and per vehicle AI). A rule that is not ignored adds 1 per metre to one cost component (`PathfindJobs.CalculateCost`): a penalty, not a wall. Who obeys which rule does not follow vehicle kinds (delivery trucks obey "private traffic"; "heavy traffic" goes by size class).
- **Vehicle types, a wall.** A path edge has `m_RestrictedVehicles` (`Game.Vehicles.CarTypes`: PersonalCar, Taxi, PublicTransport, WorkCar, DeliveryTruck, Maintenance, Ambulance, Hearse, GarbageTruck, FireTruck, Police, PostVan). Every route request sets `m_VehicleTypes` to one of them, and `PathfindJobs.DisallowConnection` drops an edge whose restricted types include it. The game fills the field only from the lane prefab (`CarLaneData.m_RestrictedCarTypes`). Bicycle trips set no vehicle type.
- Path edges exist per lane the game plans on: car lanes without `SlaveLane`. Side-by-side driving lanes of one direction share one such lane (their master), so path-finding cannot tell them apart; a `PublicOnly` bus lane is a group of its own.
- `LanesModifiedSystem` (`ModificationEnd`) builds the edges: `CreateAction` for `Created` lanes (all lanes after a load), `UpdateAction` for `Updated` or `PathfindUpdated` ones. Nothing else refers to that system.

- [ ] Read `Game.Pathfind.LaneDataSystem` to see whether rule flags can be set per lane, or only per district/edge.
  - Answered above 2026-12-11: rules come from districts, in `LanesModifiedSystem`; the per-lane mechanism is the vehicle-type wall.
- [ ] Map TM:PE's categories onto what exists (heavy, private, transit, bicycles, public-only). List the ones with no equivalent (taxi vs car, service, emergency) and decide whether to drop or build them. CS2's bicycle and combustion flags may allow categories TM:PE never had.
  - Decided 2026-12-11: six groups over the game's twelve types. Cars = PersonalCar; taxis = Taxi; buses = PublicTransport; trucks = DeliveryTruck + WorkCar; services = Maintenance + GarbageTruck + PostVan + Hearse; emergency = Ambulance + FireTruck + Police. Bicycles cannot be restricted this way.
- [ ] Decide penalty vs hard ban, and whether an "aggression" setting is possible (`m_ForbiddenCost` suggests a cost model `[?]`).
  - Hard ban, 2026-12-11: it is the only mechanism that follows vehicle kinds. `m_ForbiddenCost` is the cost of lanes flagged `Forbidden` and is the same for every vehicle. A "discouraged" level would have to go through the rule flags and would not match the six groups; open.
  - **"Discouraged": not possible for any of the six kinds**, 2026-12-12, `[V]` from every `m_IgnoredRules` assignment in `Simulation/*AISystem.cs` and `VehicleUtils.GetIgnoredPathfindRules` (`Vehicles/VehicleUtils.cs:1017-1032`). A rule flag on an edge costs every request that does not ignore it (`Pathfind/PathfindJobs.cs:612-613, 648`), so a kind can only be discouraged by a flag that all of its vehicles obey and no other kind's vehicle obeys. Who obeys each flag: `ForbidPrivateTraffic`: personal cars (`PersonalCarAISystem.cs:844`), delivery trucks (`DeliveryTruckAISystem.cs:1114`), work cars (`WorkCarAISystem.cs:203`), maintenance vehicles (`MaintenanceVehicleAISystem.cs:566`), hearses (`HearseAISystem.cs:479`): cars, trucks and part of services together. `ForbidTransitTraffic`: the same five plus taxis (`TaxiAISystem.cs:805`) and buses (`TransportCarAISystem.cs:592`). `ForbidHeavyTraffic`: every vehicle of size class Large (`VehicleUtils.cs:1020-1023`), in any kind. `ForbidCombustionEngines`: every fuel vehicle (`:1024-1027`), in any kind. `ForbidSlowTraffic`: every vehicle slower than 80 km/h (`:1028-1031`). `AvoidBicycles`: only bicycles obey it. Garbage trucks, post vans and police ignore every flag (`GarbageTruckAISystem.cs:412`, `PostVanAISystem.cs:413`, `PoliceCarAISystem.cs:477`); ambulances and fire engines ignore all but heavy and combustion (`AmbulanceAISystem.cs:504`, `FireEngineAISystem.cs:585`). No flag matches one kind, so the tool keeps two states for all six.
- [ ] Component, tool with per-lane vehicle icons, route apply on `Shift+Click`.
  - Built 2026-12-11, in-game check pending. `Components/VehicleRestriction.cs`: a buffer on the edge, one entry per lane group (the index of its path-finding lane), with TLM's own append-only `VehicleKinds`. `CustomLanesModifiedSystem` is a generated copy of the game's `LanesModifiedSystem` (`tools/port-lanesmodifiedsystem.ps1`), registered in its place with the original disabled; every edge passes through `TlmRestrict` (`CustomLanesModifiedSystem.Restrictions.cs`), which adds the banned types. The taxi-ride edge of a car lane is closed only when taxis are banned. A change tags the group's lanes `PathfindUpdated`; no lane is rebuilt. `SegmentRuleSystem` carries restrictions over a split and drops them when the lane layout changes. Tool: `VehicleRestrictionToolSystem` (`Ctrl+Shift+V`). Way back after a patch: hidden setting `UseVanillaLanesModifiedSystem`.
  - Not per lane: a lane among several of one direction cannot be restricted, because the game plans on the group. That needs TLM's lane system to split groups (give the lane its own path-finding lane); open.
  - **Single lane among several: not possible as specified**, 2026-12-12, nothing built. What it would take, `[V]`: groups come from the prefab composition (`Prefabs/NetCompositionLane.cs`: `m_Group`, `m_Flags` Slave / Master, `m_Index`); the edge lanes get `SlaveLane` / `MasterLane` with `m_Group = prefab group | segment << 8` (`Net/LaneSystem.cs:4376, 4462-4475`) and a lane without `Slave` is its own path-finding lane, so splitting a lane off means clearing its Slave flag and giving it a group of its own where the composition lane is read: for the edge lanes (`LaneSystem.cs:2685, 2697`) and again, independently, where the junction collects the road's lanes (`:5355-5370`, `value.m_GroupIndex`, `value.m_LaneData.m_Flags`) and where building driveways pick a lane (`:3041-3200`). `LaneReferencesSystem` would follow: it sorts a road's lanes by group and index and gives each slave the index range of its group (`Net/LaneReferencesSystem.cs:424-507, 553-569`). Where it fails: a car changes lane to any lane of that range, not only a neighbour, the switch cost growing with the index distance (`Simulation/CarLaneSelectIterator.cs:430-501`, `GetLaneSwitchCost`), and a master lane's slave is picked from the same range (`Simulation/CarNavigationSystem.cs:1283, 1343-1353`). A lane split out of the middle of its group leaves a range with a hole: the neighbours either side stay one group and cars change lane across the restricted lane, through its traffic. Only an outermost lane could be split cleanly, and "one lane of three" means any lane. Stopping the jump is `CarLaneSelectIterator`, used by `CarNavigationSystem`, which is never replaced. Not built.
  - Vehicles already on their way keep their route (3.0, "changes apply immediately").
  - 2026-12-12: no longer. `VehicleRestrictionUtils.Set` queues the group's path-finding lane for `RouteReplanSystem`, which marks the routes that still have it ahead obsolete (3.0). Not tested in-game.
- [ ] Rail: passenger vs cargo per track.
  - **Not possible**, 2026-12-12, `[V]`. `m_RestrictedVehicles` is a `CarTypes` wall checked against the request's `m_VehicleTypes` (`Pathfind/PathfindJobs.cs:938-943`), and a train request sets no vehicle type: `TransportTrainAISystem.FindNewPath` builds `PathfindParameters` with `m_Methods = PathMethod.Track` and ignored rules only (`Simulation/TransportTrainAISystem.cs:621-629`), for passenger and cargo trains in one method (`:619`, `ref CargoTransport cargoTransport, ref PublicTransport publicTransport`), and the only train-specific field, `SetupQueueTarget.m_TrackTypes`, tells train from tram from subway (`Net/TrackTypes.cs`), not passenger from cargo. Nothing on a track edge can tell the two apart, so a per-edge change in `TlmRestrict` has nothing to test.
- [ ] Bus-lane policy.
  - Built 2026-12-12, not tested in-game: policy slot 7 `busLanes` (group "On roads", off). `TlmRestrict` adds `PersonalCar | DeliveryTruck | WorkCar` to the banned types of every road path edge that carries the `ForbidPrivateTraffic` rule, which is the mark of a `PublicOnly` lane: `[V]` `PathUtils.GetCarDriveSpecification` sets it for such lanes (`Pathfind/PathUtils.cs:975-978`, also `:1070-1073`) and no district policy does (`LanesModifiedSystem.GetRuleFlags`, `Pathfind/LanesModifiedSystem.cs:395-440`, sets combustion, transit and heavy only). Taxis, buses, services and emergency vehicles are not in the mask. `Systems/Lanes/BusLanePolicySystem.cs` (Modification1) tags every `PublicOnly` car lane `PathfindUpdated` when the policy changes (2000 per frame), also when the Vehicle Restrictions feature is switched while the policy is set.

### 3.11 Parking Restrictions `[V]`

TM:PE: an allow / deny icon per roadside parking lane; click to toggle.

- `Shift+Click` applies between the two junctions.
- Applies at once: cars parked there teleport to nearby spaces; drivers already heading there notice and look elsewhere.
- Only roads that have parking lanes get icons. Known gaps: a one-way road with parking on both sides shows one icon; lanes whose direction is "both" do not highlight.
- The persistent overlay shows only the bans; the green "allowed" icons appear only while the tool is active.
- Road paint and parking meters do not change in CS1.
- With all roadside parking banned, citizens rely on building parking; with Parking AI on they may fail to reach destinations or stations.
- Reckless drivers ignore the ban.

CS2: `ParkingLaneFlags.ParkingDisabled`; `Game.Pathfind.ParkingLaneDataSystem`; `Side.ParkingSpaces` `[V]`.

How the game handles the flag `[V]` (1.7.0f1):

- `Pathfind.ParkingLaneDataSystem` (`ModificationEnd`) recalculates every `Updated` or `PathfindUpdated` parking lane: it clears `ParkingDisabled` and sets it again only for the spaces of a parking building that is switched off. `LanesModifiedSystem`, registered right after it, hands the lanes to path-finding.
- `PathUtils.GetParkingSpaceSpecification`: a disabled lane's free space becomes 1, so no vehicle fits and nothing is routed there to park. The `Boarding` method stays, so stopping at the kerb still works.
- `VehicleUtils.ValidateParkingSpace` and `FindFreeParkingSpace` are called with `ignoreDisabled: true` by the vehicle AI systems (`PersonalCarAISystem` and the service vehicles): a driver heading for a space on a disabled lane finds none and re-plans.
- Cars already parked stay: `Vehicles.FixParkingLocationSystem` (`Modification5`) re-checks the cars of an `Updated` lane against that same lane with `ignoreDisabled: false`.
- That system is also the game's way to re-park a car: a parked car with `FixParkingLocation` and `Updated` is taken off its lane; if `ParkedCar.m_Lane` is null it searches the lane tree (`ignoreDisabled: true`, `ParkingParametersData.m_MaxParkingSearchDistance`, 150 m by default), then around the owner's home, and otherwise leaves the car unspawned.

- [ ] Component: per edge, per side. System sets `ParkingDisabled` on that side's parking lanes after lane generation; tag `PathfindUpdated`.
  - Built and checked in-game 2026-12-11: `Components/ParkingBan.cs` (left / right as seen along the edge, matching `ParkingLaneFlags.LeftSide` / `RightSide`). `ParkingBanSystem` is registered right after `ParkingLaneDataSystem` and sets the flag on the lanes that system has just recalculated. Independent of TLM's lane system. `SegmentRuleSystem` carries a ban to the pieces of a split edge, mirrored for a piece that runs the other way.
- [ ] Find out what vanilla does with cars already parked there `[?]`; move them if it does nothing.
  - Answered above: it does nothing. `ParkingRestrictionUtils` sets the flag on the lanes at once, clears `ParkedCar.m_Lane` of every car parked there and gives each `FixParkingLocation` and `Updated`, so the game re-parks them in the same frame. Checked in-game 2026-12-11.
- [ ] Tool: one icon per side (both sides on one-way roads), block apply on `Shift+Click`.
  - Built and checked in-game 2026-12-11: `ParkingRestrictionToolSystem` (`Ctrl+Shift+K`). Stop-only (virtual) parking lanes do not count as parking. A ban on a road later upgraded to a type without parking stays on the edge unused.
- [ ] TLM extra: `ParkingLineCloneSystem` markings are hidden on sides where parking is banned (section 6).

### 3.12 Adjust Roads, Priority Routes, High Priority Roads, Roundabout Policies `[V]`

TM:PE: the **Adjust Roads panel** applies bundles of rules to a route.

- **Open it** by clicking a road while the toolbar is open with no tool active, or by clicking a road's name.
- **Buttons:** clear all customisations on the route (except vehicle restrictions and timed lights); stop signs on/off along the route; yield signs on/off; High Priority Road on/off; Roundabout on/off (enabled only when the route is entirely one-way); select or alter the route. Clicking a button again removes what it applied.
- **Route:** a thick green bar. Alter it by clicking another road, dragging the large circles at its ends, or dragging the smaller middle circle to pin it to a particular road. The whole route shares one road name, editable in the panel's title bar.
- While the panel is open the overlays of several tools show at once (speed limits, lane connectors, priority signs), only where changed.
- The bundles only apply the parts whose features are switched on.

**Priority Route:** yield or stop signs on every side road along the route.

**High Priority Road** (defaults; each is a policy in 3.14):

- Side roads yield (or stop); the main road has priority.
- No pedestrian crossings across the main road.
- Side roads may not enter a blocked junction; main-road traffic always may.
- Lane arrows stop far-side turns across oncoming traffic, from and into side roads.
- Route detection for the shortcuts: a smaller road joining a bigger one; a two-way road splitting into two one-ways; a T-junction with a one-way. Fails when all roads are the same size.
- The two end nodes of the route are treated differently so a roundabout at the end is left intact.
- It can cut a city in half: the player must provide collector roads, bridges or signalled crossings. No dedicated turning lanes here, because they push most traffic into the inner lane.
- An on-ramp that keeps lane parity neither yields nor keeps clear.

**Roundabout Policies** (`Ctrl+Shift+Click`, or the panel; each is a policy in 3.14):

- No crossings to the centre; optionally none on the approaches.
- Entering traffic yields and keeps clear of a blocked roundabout; traffic on the roundabout may enter blocked junctions.
- Stay in lane on the roundabout; optionally also on approach nodes close to it.
- Dedicated exit lane (outer lane leaves at the next exit).
- Parking bans on the roundabout and on its branches; speed limit from curvature.
- At highway junctions, "lane change while going straight" is set as a guard against highway rules.
- A **semi-roundabout** is a one-way road that does not close the loop: same rules, no dedicated exit lane.
- Applies Priority Signs, Lane Connectors, Junction Restrictions, Speed Limits and Parking Restrictions.

CS2: `Game.Net.Roundabout` component, `CarLaneFlags.Roundabout`, `General.Roundabout` `[V]`. CS2 roundabouts are a node upgrade, not a ring of one-way roads, so vanilla already handles their internal lanes `[?]`; player-built one-way rings still exist and are where these policies matter.

- [ ] Route selection helper (walk straight-ahead from a segment; detect one-way loops and partial loops).
- [ ] Route editor: highlight bar, draggable end handles, middle anchor.
- [ ] Adjust Roads panel with the six buttons, each a toggle; opened by clicking a road while the tool box is open and no tool is active.
- [ ] Applicators that call 3.2 to 3.5, 3.9 and 3.11 in one undoable step, and remember what they applied so a second click removes exactly that. Do this after those tools exist.
- [ ] Clear button that spares vehicle restrictions and custom signal programs.
- [ ] Each applicator's sub-rules are options in 3.14.
- [ ] Road renaming from the panel: check whether CS2 already covers it.
- 2026-12-12, Adjust Roads built, not tested in-game. Files: `Systems/Tool/AdjustRoadsToolSystem.cs` (`Ctrl+Shift+R`, last in the tool box), `Systems/Tool/AdjustRoadsOverlaySystem.cs` (Rendering), `Utilities/RouteUtils.cs`, `Utilities/BulkRuleUtils.cs`, `Systems/UI/TLMUISystem.AdjustRoads.cs`, UI `mods/adjust-roads-panel.tsx`, `hooks/useAdjustRoads.ts`. No saved data.
  - **Route.** Click: `SpeedLimitUtils.CollectRoute` (the Speed Limits Shift+click walk, which also stops where the road type changes), roads only. Shift+click: `SpeedLimitUtils.CollectNamedRoad` (the game's aggregate). No walk of its own: `RouteUtils.Build` only orders a set of edges into one line or one closed ring (every node met by at most two of them, all connected) and refuses anything else. The tool keeps the route as stretches; a click on a road whose stretch touches an end of an open route adds it there, a click on the first or last stretch takes it off. Junctions along the route = the nodes it passes through where a road outside it meets (`RouteUtils.CollectJunctions`); the two ends of an open route are never written to (as `PrioritySignUtils.ApplyAlongStreet` leaves a street's ends). The route is dropped when one of its roads is bulldozed, split or replaced (`RouteUtils.IsIntact`, every frame). Street name: `NameSystem.GetRenderedLabelName(aggregate)`, the call the game's street labels use `[V]` (`Rendering/AggregateMeshSystem.cs:1583`, `UI/NameSystem.cs:270-281`).
  - **On / remove without saved data.** A bundle is a fixed list of rules for the route as it is (`BulkRuleUtils`, one pass with three modes: check, apply, remove). It is on when every rule of the list holds; remove gives each rule of the list back to the game, so a matching rule set by hand goes too (said in the window and the hints).
  - **Priority route** (yield / stop): at each junction along the route that `PrioritySignUtils.GetState` calls usable (lights, level crossings and game roundabouts skipped and counted; lights also under the `prioritySignsAtLights` policy, see Decisions in the report), every approach from `PrioritySignUtils.CollectApproaches`: a route road gets Priority, any other Yield or Stop, through `PrioritySignUtils.Set` where it differs. Remove: `Set(None)` on every approach there.
  - **High-priority road**: the yield route, plus at the same junctions: crossings over the route's own two roads off (`CrosswalkUtils.Toggle` on DefaultOn or Added; remove toggles Banned back), crossings over side roads untouched; lane changing inside the junction off for the route's approaches where `JunctionRuleUtils.Describe` says it applies and `IsJunction` holds (the player's `LaneChange` cleared; under the `laneChange` policy `NoLaneChange` set; remove clears both); far-side turns (left in right-hand traffic) taken off the arrows of the route's lanes (`LaneArrowUtils.Collect` / `Set`, remove `LaneArrowUtils.ResetLane` on the route lanes whose stored arrows lack the far side). Far turns only where both route roads at the junction are divided two-way roads: driving lanes both ways (`CompositionState.HasForwardRoadLanes | HasBackwardRoadLanes`) and every carriageway one way only (`CompositionState.SeparatedCarriageways`) `[V]` (`Prefabs/NetCompositionHelpers.cs:1199-1224, 1373, 1411-1414, 1502-1512`). Skipped and counted: a one-way route road (a one-way pair cannot be told from a one-way street, so which turn crosses the other carriageway is not defined), an undivided road, a junction where the route itself turns to the far side, a route lane decided by lane connectors, a lane that would keep no direction. Side roads turning far side onto the route are not touched.
  - **Roundabout** (offered only for `RouteUtils.IsOneWayRing`: the route is closed, every road carries all its car lanes one way, read from the lanes' `EdgeLane.m_EdgeDelta` `[V]` (`Net/EdgeLane.cs:38-53`), all the same way round, and no node is a game `Roundabout`): yield signs on entering roads as above; stay in lane; no crossings over the ring's roads at every ring node (`CrosswalkUtils`); both parking sides of every ring road banned (`ParkingRestrictionUtils.Set`). Stay in lane does **not** use `LaneConnectorUtils.StayInLane`: that replaces every connector of the junction and ties every lane of every approach with a road ahead, so the ring lane that also leads out would lose its exit. Instead, at each ring junction where the ring has as many lanes after it as before (at least two), each ring lane whose existing connections all go on round the ring gets one connector to the lane at the same place on the next ring road (`LaneConnectorUtils.SetLaneTargets`, new); a lane with an exit keeps the game's connections. Remove: `SetLaneTargets` with no targets on the same lanes.
  - **Ring speed**: NCHRP Report 672 (Roundabouts: An Informational Guide, 2nd ed.), circulating roadway with superelevation -0.02: V = 8.6164 R^0.3673 (km/h, m); R = mean distance of points along the ring's centre lines from their centroid. The result is read as the sign number, rounded down by game speed to a speed the Speed Limits window offers in the player's unit (`SpeedUnits.RoundDownOffered`, new; the lowest offered when every one is above), and offered only below every ring road's own speed (`RoadComposition.m_SpeedLimit`, or the city's type default). Applied with `SpeedLimitUtils.SetEdge`; remove `SetEdge(null)`.
  - **Clear**: per node the route passes through `LaneConnectorUtils.Reset`, `LaneArrowUtils.Reset`, `PrioritySignUtils.Reset`, `JunctionRuleUtils.Reset`, `CrosswalkUtils.Reset`; at the two ends only the crossing flags of the route's own roads (`CrosswalkUtils.Toggle`); per road `SpeedLimitUtils.SetEdge(null)`, `ParkingRestrictionUtils.Clear`, `VehicleRestrictionUtils.Clear`. Lights stay. **Clear traffic lights**: per node `TrafficLightProgramUtils.Remove` and `TrafficLightUtils.ResetToDefault`; a node with a program is left alone while Timed Traffic Lights is off. Both need a second click.
  - **Feature switches**: a part whose tool does not run this session or whose feature is off (`CityFeatures.IsToolAvailable`) is not written to and is listed in the report. Lane arrows have no switch but need TLM's lane system.
  - **One action**: a button press is carried out in the tool's next update (ToolUpdate), all writes in that call; each junction is only tagged `Updated` (`TrafficLightUtils.MarkJunctionUpdated`, as every tool does), so the lane system rebuilds it once in that frame's Modification4 however many rules changed there. Nothing is spread over frames. The states the buttons show are worked out twice a second and four frames after a press.
  - Not built: dragging the ends, pinning the route to a road, renaming; dedicated exit lanes, branch parking bans, semi-roundabouts, roundabout rules where a high-priority route meets a ring; far turns from side roads; "may not enter a blocked junction" (not possible, 3.5); the policies of 3.14 for these bundles. Opening the panel by clicking a road with the tool box open is not done: the default tool keeps its clicks.

### 3.13 Clear Traffic and Toggle Despawn `[V]`

TM:PE:

- **Clear Traffic:** a toolbar button with a confirmation dialog. Removes every active vehicle (road vehicles, bicycles, trains, trams, metros, monorails, cable cars, aircraft, ships, even meteors and tornadoes) and resets traffic statistics (flows, average lane speeds). Leaves parked cars, pedestrians, workers and animals. Vehicles then respawn gradually.
- A despawn button on each vehicle's and citizen's info panel removes just that one.
- **Toggle Despawn:** a toolbar button showing the current state. When despawning is off, stuck vehicles are no longer removed. Right-click the button (or use Gameplay settings) for a filter of vehicle types that may still despawn, e.g. jammed trains; the filter needs despawning to be off first.
- **Maintenance:** "Reset stuck cims and vehicles" gives stuck ones a direct path that ignores every rule, as a gentler alternative. A Despawn group removes chosen categories at once (categories overlap; road vehicles include service and some transit); in-game only. "Remove parked vehicles".

CS2: `Game.Simulation.StuckMovingObjectSystem`, `Game.Vehicles.Blocker`, `TrafficBottleneckSystem` `[V]`.

- [ ] Clear Traffic: add `Deleted` to moving vehicle entities, with the same exclusions; confirm how trailers, passengers and cargo must be handled `[?]`. Confirmation dialog. Reset whatever traffic statistics TLM keeps.
  - Built 2026-12-11 as a Maintenance button (`Systems/City/CityMaintenanceSystem.cs`), not tested in-game. No toolbar button, no "toggle despawn", no per-vehicle button.
  - **How the game removes vehicles**, `[V]`: it tags them `Deleted`. Its own debug tool does exactly that for every `Vehicle` (`Debug/DebugSystem.cs:3415-3421`), and the vehicle AI systems do it through `VehicleUtils.DeleteVehicle`, which tags every part of a vehicle with a layout (`Vehicles/VehicleUtils.cs:937-950`). `Vehicles.ReferencesSystem` then handles every `Vehicle` with `Deleted` (query at `Vehicles/ReferencesSystem.cs:954-962`): out of the owner's `OwnedVehicle` list (492), the keeper's car or bicycle cleared (537, 543), out of the route's, the guest's and the lanes' lists (from 559). A passenger whose vehicle is gone is removed as a creature by `ResidentAISystem.TickInVehicle` (`Simulation/ResidentAISystem.cs:1132-1136`); the citizen is untouched and travels again.
  - **What is included**: every `Vehicle` without `ParkedCar` or `ParkedTrain`, so also trains, trams, metros, ships, aircraft and vehicles waiting in a building; `ReferencesSystem` has a branch for each lane kind. A carriage or trailer goes with the part that leads it (`Controller`), through `VehicleUtils.DeleteVehicle`. TLM keeps no traffic statistics to reset.
- [ ] Despawn toggle: read `StuckMovingObjectSystem` to see whether it can be gated, and gated per vehicle type for the filter.
- [ ] Per-vehicle despawn button on the vehicle info panel.
- [ ] Maintenance actions: despawn by category, reset stuck, remove parked.
  - Built 2026-12-11, not tested in-game: **remove parked vehicles**, the same way: `Vehicle` + `ParkedCar` + `PersonalCar`, which is citizens' parked cars and bicycles. Parked service and transport vehicles in their buildings are left alone: whether every service building replaces a deleted parked vehicle was not read `[?]`. Despawn by category and reset stuck are open.

### 3.14 Policies (city-wide defaults) `[V]`

TM:PE options, each a default that the tools override per place (see 3.0). Stored per city.

**At junctions**

- Buses may ignore lane arrows (on by default for new cities). Never lane connectors.
- Vehicles may enter blocked junctions.
- Vehicles may do U-turns at junctions.
- Vehicles may turn at red lights (near side); also apply to far-side turns between one-way streets (stop, then go when clear).
- Vehicles going straight on may change lanes at junctions.
- Vehicles follow priority rules at junctions with timed traffic lights.
- Automatically add traffic lights if applicable.
- Dedicated turning lanes.

**On roads**

- Vehicle restrictions aggression (low, medium, high, strict).
- Ban private cars and trucks on bus lanes.
- At a segment-to-segment transition only the smaller segment gets a crossing (normally both do; equal sizes keep both).

**On highways**

- Highway-specific lane merging and splitting rules (3.17).
- Heavy vehicles prefer outer lanes on highways (3.17).

**In case of emergency**

- Evacuation buses may ignore traffic rules.

**High priority roads** (used by the 3.12 applicator)

- Allow pedestrian crossings on the main road.
- Allow far turns from/into the main road (not recommended).
- Allow yielding side traffic to enter a blocked main road (ignored when stop signs are used).
- Use stop signs instead of yield when entering the main road.

**Roundabouts** (used by the 3.12 applicator; also when a high-priority route meets a roundabout)

- Pedestrians shall not cross to the centre.
- Pedestrians shall not cross the approach roads.
- Stay in lane inside the roundabout.
- Stay in lane on the approaches.
- Allocate dedicated exit lanes.
- Add priority signs at roundabout junctions.
- Yielding vehicles keep clear of a blocked roundabout.
- Realistic speed limits from curvature.
- Parking ban inside the roundabout.
- Parking bans on the branches.

- [ ] Add as a "Policies" options tab. Each one is only enabled once its feature exists.
  - Built 2026-12-11, not tested in-game: not on the options page (that page is global) but as the first tab of the **City settings** window, opened from a button in the tool box (`mods/city-window.tsx`, `TLMUISystem.City.cs`, binding `GetCityWindow`, triggers `SetCityPolicy`, `SetCityFeature`, `RunCityMaintenance`). The tab draws whatever `CityPolicies.All` holds, grouped, each with label, description and a switch, a row of choices or a number stepper. No policy is registered yet, so the tab says so.
  - **How to add a policy** (all in `Systems/City/CityPolicies.cs`, plus its text):
    1. a value in `enum PolicyId`, the next free number (it is the saved slot: never renumber, never reuse);
    2. one line in the static constructor of `CityPolicies`: `Switch(PolicyId.X, "key", PolicyGroup.Junctions, defaultOn: true);` or `Choice(PolicyId.X, "key", group, defaultIndex, "a", "b", ...);` or `Number(PolicyId.X, "key", group, defaultValue, min, max, step);`
    3. in the UI's `i18n/strings.ts`: `"policy.key.label"` and `"policy.key.description"` (and `"policy.key.choice.a"` per option of a choice).
    Read it with `CitySettingsSystem.Get(PolicyId.X)` / `IsSet(PolicyId.X)` on the main thread, or `m_City.Get(PolicyId.X)` in a job (see 3.0, per-city settings). A city saved before the policy existed gets its default.
  - 2026-12-12, the first seven policies, all under "At junctions", none tested in-game: slot 0 `dedicatedTurningLanes` (3.3), 1 `prioritySignsAtLights` (3.4), 2 `uTurns` (choice: game / never / always), 3 `laneChange`, 4 `turnOnRedNear`, 5 `turnOnRedFar` (3.5), 6 `autoTrafficLights` (3.6, the only one that is on by default). The store and the tab worked as described; nothing in them was changed.
  - **What makes a policy take effect**: `Systems/Lanes/PolicyRebuildSystem.cs` (Modification1) watches `CitySettingsSystem.Version` like `CityFeatureSystem` does and has the junctions a changed policy can affect built again, a hundred per frame (four thousand looked at): every junction for the three lane policies (also when the Junction Restrictions switch is flipped while a U-turn or lane-change policy is set, since the feature switch only rebuilds junctions that carry rules), junctions with signs and lights for `prioritySignsAtLights`, and the traffic-light sets described in 3.6. Turn on red needs no rebuild. Values that arrive with a load rebuild nothing. A policy stores nothing on the junctions except `autoTrafficLights`, whose flags and marks are removed again when it is switched back on.
  - The junction policies count where the game itself sees an intersection (`CompositionFlags.General.Intersection` on the node's compositions, no roundabout, no level crossing): `TlmIsJunction` in the job, `JunctionRuleUtils.IsJunction` for the tool. A policy that also changed every bend and every change of road type would add lanes at thousands of nodes.
- [ ] Store per city (3.0), not in the global settings file.
  - Built 2026-12-11: see 3.0, per-city settings.
  - 2026-12-12, slot 7 `busLanes` under "On roads" (3.10). The highway policies of 3.17 were not registered: not possible, see there. The default speed per road type (3.9) is not a policy slot but its own buffer on the same city entity.
- [ ] Evaluate overlap with vanilla district policies before adding any of these.

### 3.15 Gameplay options `[V]`

TM:PE:

- **Reckless drivers percentage** (0% = off): that share of newly spawned vehicles ignores the rules in the 3.0 table.
- **Individual driving styles:** each citizen gets a fixed random seed that sets speed relative to the limit and lane-changing habits. Speed ranges: heavy vehicles -10%..0%, reckless +10%..+60%, everyone else -20%..+30%. Applied after road-condition effects, never below 10 km/h. Top speed is the lower of the road limit and the vehicle's own maximum.
- **Road condition has a bigger impact on speed:** wet maintained roads -25% (max 100 km/h), dry unmaintained -25% (max 80), wet unmaintained -43.75% (max 80); snow caps at 20 or 40 km/h depending on the studded-tyres policy. Roads only.
- **Disable despawning** and its vehicle-type filter (3.13).
- **Advanced Vehicle AI** (path-finding time): prefers roads with better measured speed; spreads vehicles across lanes with a random favourite lane at every third junction; charges for lane changes (1.1 to 1.5 each, 2 before junctions, 2 for multi-lane changes) and for traffic (factor 4); adds randomness (20% interval) to stop every vehicle fleeing the same jam and creating the next. Measurements keep the mean speed of up to 10 vehicles per lane.
- **Dynamic Lane Selection** slider (needs Advanced AI): while driving, at every node offering two or more usable lanes, re-pick the lane from near-real-time lane speeds. Looks five segments ahead and guarantees a return to the planned route within four. Weighs "selfish" speed gain against "altruistic" flow; only safe changes unless the gain is large; 50% of vehicles take the last forced change two segments early, 33% one early, 17% at the last chance. Heavy trucks excluded; emergency vehicles use the game's own more aggressive logic. The docs advise a mid-range setting.
- **Parking AI** ("more realistic parking"): no pocket cars. Citizens walk to their parked car, drive, search for a free space near the destination (up to 10 tries, then the car despawns and the citizen teleports), and walk the rest. Residents plan with parking in mind; tourists drive to the door and then search. A space must be free, near enough, and reachable on foot. New cars spawn on free spaces near home. Distances: car considered too far from home at 256, drive-or-walk threshold 512, maximum walking distance raised from 1000 to 2500 m. Adds parking-demand and public-transport-demand measures (3.18).
- **Prevent unnecessary transfers:** a path-finding cost (0 to 100) each time a citizen switches public transport lines.
- Performance: Dynamic Lane Selection and Parking AI are the expensive ones.

- [ ] Most of these fix CS1's simple traffic AI. CS2 already has lane selection (`CarLaneSelectIterator`) and a parking search `[V]` names, and personal cars that must be parked `[?]`. Mark each as "not needed in CS2" or "worth building" after reading the vanilla code. Expect Parking AI, Advanced AI, Dynamic Lane Selection and transfer penalties to be dropped as already present.
- [ ] Candidates that may still add something in CS2: reckless drivers, individual driving styles, stronger road-condition effects, despawn control.

### 3.16 General, Overlays, Maintenance, Keybinds `[V]`

TM:PE tabs not covered above:

- **General:** language; mph or km/h; road-sign theme (affects Speed Limits, Priority Signs and Parking Restrictions icons, never the props in the world); lock button position; lock toolbar position; use Unified UI; UI scale; window opacity; overlay opacity; tutorial messages; simulation accuracy (CPU given to vehicles approaching junctions with timed lights, junction restrictions or priority signs); apply AI changes right away; scan for known incompatible mods at startup, ignore disabled mods, and warn on an unexpected conflict.
- **Overlays:** the seven persistent overlays (3.0); developer overlays showing node, segment and lane ids; path-find statistics.
- **Maintenance:** reset stuck cims and vehicles; remove all existing traffic lights; reset speed limits (debug builds); the seven feature switches (3.0); despawn by category; reload and reset the global config file.
- **Keybinds:** see 3.1.
- Most settings can only be changed from the in-game pause menu, because they belong to the city. There is no "defaults for new cities" yet; the docs say players ask for it.

- [ ] General: language follows the game; speed unit; sign theme; lock tool box; UI scale; window opacity; overlay opacity; tutorial hints.
- [ ] Compatibility check at load with a clear message (ties in with 2.6).
  - Built 2026-12-11: see 2.6.
- [ ] Overlays: one switch per tool; a developer overlay with entity ids for nodes, edges and lanes (useful for our own debugging).
- [ ] Maintenance: feature switches; remove all traffic lights; reset stuck vehicles; despawn by category; reset all TLM data on the map (with confirmation); export and import TLM data.
  - Built 2026-12-11, not tested in-game, in the Maintenance tab of the City settings window (`Systems/City/CityMaintenanceSystem.cs`, Modification1): clear traffic and remove parked vehicles (3.13), reset all traffic rules, reset all markings, export, import. Each button needs a second click; one log line and one line in the window say how many things were touched. "Remove all traffic lights" stays on the options page.
  - **Reset all traffic rules**: per junction `LaneConnectorUtils.Reset`, `LaneArrowUtils.Reset`, `PrioritySignUtils.Reset`, `JunctionRuleUtils.Reset`, `TrafficLightUtils.ResetToDefault` (new); per road `SpeedLimitUtils.SetEdge(null)`, `ParkingRestrictionUtils.Clear` (new), `VehicleRestrictionUtils.Clear` (new), `CrosswalkUtils.Reset` on the ends with a crossing change. 100 junctions or roads per frame. Crossing and traffic light flags set with the game's own road tools go too: they are the same `Upgraded` flags and nothing tells them apart.
  - **Reset all markings**: the marking panel's per-junction reset, now `TLMUISystem.ResetMarkings(em, node)`, on every node with lines, areas or a "hide the game's markings" override; 100 per frame.
  - **Export / import** (`Systems/City/TrafficRulesFile.cs`): a versioned text file, `<user data>/ModsData/TrafficLanesMarkings/TrafficRules/<city name>.traffic-rules.txt`. The user data folder is `EnvPath.kUserDataPath` `[V]` (the game writes its own exports there, `Debug/DebugSystem.cs:3229`; the type is in `Colossal.PSI.Common.dll`, now referenced by the project); the `ModsData/<mod>` folder under it is the convention other mods use, not something the game defines `[?]`. A junction is its position, a road the positions of its two ends, the middle of its curve and its road type's name (`PrefabSystem.GetPrefabName`, `Prefabs/PrefabSystem.cs:984`), a lane its index plus `LaneConnectorUtils.Signature`. Import matches junctions within 0.5 m and the middle of a road within 1 m, start and end in the same order, then writes each rule through the tools' own utilities, 100 rules per frame; what does not match is skipped and counted. It adds to what the city has; it does not clear first. Crossings and traffic lights are in the file, markings are not.
  - Open: reset stuck vehicles, despawn by category; choosing the file (today one per city name, so a renamed city does not find its export).
- [ ] TLM extra the TM:PE docs list as wanted: defaults applied to every new city.

### 3.17 Routing changes that are always on or city-wide `[V]`

TM:PE changes how lanes connect through nodes even when no tool is used (legacy Vehicle Routing and Junction and Transition Routing pages). These are calculated once when the network or a setting changes, then reused.

- **Five lane transition schemes**, chosen per direction from the lane counts: one-to-one (equal counts); innermost lane splits (more outgoing, not divisible: match one-to-one, the innermost incoming lane feeds the rest); symmetric split (outgoing divisible by incoming: each incoming lane feeds an equal share); innermost lanes merge (fewer outgoing: match from the outside in, the spare inner lanes all feed the innermost outgoing lane); crisscross merge (highway transitions only: zig-zag when one count is odd and the other even, otherwise centre lanes go straight and edge lanes merge inward).
- **Highway junction rules** (policy): vehicles change one lane at a time (emergency vehicles exempt) and keep their lane when entering or leaving the highway. Lane arrows are locked on affected junctions; Lane Connectors override them. Not applied to existing traffic at once. Works best with lane parity and ramp speed gradients.
- **Heavy vehicles prefer outer lanes on highways** (policy): a path-finding penalty of up to 0.5 on inner lanes, on a random one in three segments; best with three or more lanes.
- **Path-finding cost order** in TM:PE: vehicle-restriction penalty; vanilla ban policies; bus-lane cost or reward; heavy-vehicle inner-lane cost; (Advanced AI) random lane preference, traffic cost, lane-change cost times the number of lanes changed; times segment length; divided by speed limit.

- [ ] Read how CS2's `LaneSystem` already distributes lanes through a node before copying any scheme; CS2 may do most of this. Record the differences.
  - 2026-12-12, `[V]`: the game has its own highway rules in the junction code. Roads flagged `RoadFlags.UseHighwayRules` (`Prefabs/RoadFlags.cs:12`) get `CarLaneFlags.Highway` on their lanes (`Net/LaneSystem.cs:3521, 3941, 4248, 7129`); between two such roads the junction skips the crossing connections (`:6514-6517`) and a merge or split that is unsafe counts as forbidden in the path cost (`Pathfind/PathUtils.cs:945-950`). Per-junction lane routing beyond that is what Lane Connectors and Stay In Lane already do.
- [ ] Highway rules and the heavy-vehicle rule: decide after 2.5 and after reading CS2's path-finding costs (`PathfindCarData`, `PathfindCosts` `[?]`).
  - **Both not possible**, 2026-12-12, nothing built. The lane a car drives in among its group is chosen by `CarLaneSelectIterator` for `CarNavigationSystem` `[V]`: the only per-lane costs are the lane objects on it, a reservation's priority and `GetLaneDriveCost` (`Simulation/CarLaneSelectIterator.cs:368-375`), which knows the lane's flags against the vehicle's forbidden and preferred flag masks and nothing else; the masks come from `Car.m_Flags` alone (`PublicOnly` for the public-transport flags, `Vehicles/VehicleUtils.cs:679-694`), so there is no size class, no "heavy", no lane position in the choice, and the path-finder cannot prefer a lane inside a group because a group is one path edge. "Heavy vehicles prefer outer lanes" therefore needs a cost inside `CarLaneSelectIterator`, which `CarNavigationSystem` owns. "One lane at a time" fails the same way: a lane change may target any lane of the group, the cost rising with the index distance (`:430-501`); the only lever the lane system has is `SlaveLaneFlags.AllowChange`, whose absence makes every change five times dearer for every vehicle (`:388`), which is neither rule. No policy registered.

### 3.18 Info view additions `[V]`

TM:PE with Parking AI on:

- Traffic info view colours buildings where drivers struggled to find parking (parking-space demand).
- Public Transport info view colours buildings that are hard to reach by transit, with a switch between incoming demand (hard to get to) and outgoing demand (hard to leave from).
- Clicking a road in the Traffic Routes view opens Adjust Roads.

- [ ] Check what CS2's own info views already show for parking and transit access before adding anything. Low priority.

### 3.19 Build order

- [ ] Shared junction framework from 3.0 and 3.1 (selection, icon layer, overlay levels, hints panel, per-city settings), built together with Toggle Traffic Lights (3.6) as its first user. That tool needs no lane-generation changes.
- [ ] Lane-generation spike (2.5) and lane identity (2.4). Everything in 3.2 to 3.5, 3.8 and 3.17 depends on them.
- [ ] Junction Restrictions parts that vanilla flags already express (crossings, whole-approach turn bans), then Lane Connectors, then Lane Arrows on top of it, then Priority Signs.
  - Crossings: built and checked in-game 2026-12-11. Whole-approach turn bans were moved to Lane Arrows (3.3), where TM:PE has them. Lane Connectors: built and checked in-game 2026-12-11 (reported working, then committed). Lane Arrows with dedicated turning lanes: built and checked in-game 2026-12-11. Priority Signs: built and checked in-game 2026-12-11. Rest of Junction Restrictions (U-turn, lane change, turn on red): built 2026-12-11, in-game check pending; entering a blocked junction turned out not to be possible (3.5). Speed Limits: built and checked in-game 2026-12-11. Parking Restrictions: built and checked in-game 2026-12-11. Vehicle Restrictions: built 2026-12-11, in-game check pending. The segment tools are done; next: Manual and Timed Traffic Lights.
- [ ] Segment tools: Speed Limits, Parking Restrictions, Vehicle Restrictions (independent of 2.5; can run in parallel).
- [ ] Timed and Manual Traffic Lights.
- [ ] Adjust Roads and the bulk applicators, last, because they call every other tool.
- [ ] Policies, Overlays and Maintenance tabs grow with each tool.

---

## 4. Crosswalk hiding

Reference: *Hide TM:PE Crosswalks: Renewed* hides the painted crosswalk wherever TM:PE bans pedestrians from crossing (and where Network Skins removes it). It has no settings of its own. `[V]`

CS2: the zebra paint is produced by the secondary-lane pass this mod already owns. In `src/TownRoadLane/Systems/Emission/CustomSecondaryLaneSystem.cs` the `SecondaryNetLaneFlags.Crossing` branch starts at line 490, `AddCrossingLane` is at line 1014, and the crossing lanes are emitted from line 863. `[V]`

- [ ] **Functional ban (TM:PE behaviour):** the junction-restriction toggle in 3.5 writes `Side.RemoveCrosswalk` for that segment end. Confirm that vanilla then drops both the pedestrian lane and the paint with no extra work. `[?]` The toggle is built (3.5, 2026-12-11); this confirmation is the in-game check still owed.
  - 2026-12-12 (markings package), read in the decompile, no code needed: with `RemoveCrosswalk` the node composition loses `General.Crosswalk`, and the game still builds the crossing lane but flags it `PedestrianLaneFlags.Unsafe` (`Net/LaneSystem.cs:8704-8711`); the secondary lane pass then gives that lane `RequireSafe`, which drops every marking hosted only on safe lanes (`Net/SecondaryLaneSystem.cs:666`). That is the same path the game's own "remove crosswalk" road upgrade takes, so the paint goes as it does there `[V]`. Whether the zebra prefab is hosted with `m_RequireSafe` is asset data `[?]`; the in-game check above settles it.
- [ ] **Paint only (pedestrians still cross):** add a `Crosswalk` bit to `MarkingCategory` in `src/TownRoadLane/Components/MarkingOverride.cs`. The enum is saved as a `uint` and its per-category bits are reserved, so no save format change. `[V]` Honour it in the `Crossing` branch. Today the system only checks `HideAll` (line 381), so per-category checks are new.
  - 2026-12-12: built per approach instead of as a `MarkingCategory` bit (see the next box). `MarkingApproach` (`Components/MarkingNodeSettings.cs`, flag `HideCrosswalkPaint`) in a buffer on the node, keyed by the road; `CustomSecondaryLaneSystem` leaves the node's crosswalk lanes (`PedestrianLaneFlags.Crosswalk`) of that road out of its lane corners, so no marking is hosted on them; the pedestrian lane itself is untouched. The crossing is matched to a road by where it is (the nearest node-side cap to the lane's middle), because a crossing split at a median has pieces whose path nodes belong to the node (`Net/LaneSystem.cs:8346-8360`). The check is `UpdateLanesJob.TlmHideCrosswalk` in `CustomSecondaryLaneSystem.Tlm.cs`. Not tested in-game.
- [ ] Per segment end, not just per node: `MarkingOverride` on an edge has no start/end distinction. Add one (two masks, or a small buffer on the node keyed by edge).
  - 2026-12-12: the buffer on the node keyed by edge (`MarkingApproach`, above).
- [ ] UI: a crosswalk toggle per approach in the junction overlay, and a "hide crosswalk paint" switch in the markings panel next to the existing "hide vanilla markings" (`ToggleVanillaMarkings` trigger, `Systems/UI/TownRoadLaneUISystem.cs:86`).
  - 2026-12-12: the switch is in the marking panel, one row per road under "Roads at this junction" next to the vanilla toggle (`ToggleApproachCrosswalk`, `TLMUISystem.MarkingRules.cs`); hovering a row draws that road's edge at the junction. Not in the junction overlay.
- [ ] Global option: "hide crosswalk paint wherever crossing is banned" (on by default).
  - 2026-12-12: not needed: a removed crossing loses its paint in the game itself (first box). The new global option "Paint markings from traffic rules" does not govern the per-road paint switch, which is a setting the player makes by hand, like "hide the game's markings".
- [ ] Custom crosswalk styles replace the hidden paint (section 5.3).

---

## 5. Intersection Marking Tool feature set

Reference: <https://github.com/MacSergey/NodeMarkup> and its wiki. IMT is visual only, like this mod's editor. `[V]`

### 5.1 What exists today vs IMT

| IMT feature `[V]` | This mod today `[V]` | Gap |
|---|---|---|
| Points on each segment end, derived from lanes | Anchor dots on lane boundaries, carriageway edge, plus a setback row 8 m back (`Geometry/MarkingEndpointExtractor.cs`) | Point offsets |
| Lines between two points | Yes (`MarkingLine`), with curvature | Parametric style |
| Line styles: Solid, Dashed, Double Solid, Double Dashed, Double Dashed Asym, Solid and Dashed, Shark Teeth, Zig Zag, Text, Pavement (3D), Prop, Tree, Network, Decal | 14 fixed styles (`Components/MarkingStyle.cs`): white solid, three dashed lengths, double solid, G87 white and yellow, curb, vanilla yellow solid/dashed/double/solid+dashed | Shark teeth, zig zag, text, asymmetric double, object lines, colour and size control |
| Stop lines: Solid, Dashed, Double Solid, Double Dashed, Solid and Dashed, Shark Teeth, Pavement | None as a type | New |
| Crosswalks: Existent, Zebra, Double Zebra, Parallel Solid Lines, Parallel Dashed Lines, Ladder, Solid, Chess Board, Decal | None | New |
| Fillers 2D: Stripe, Grid, Solid, Chevron, Asphalt, Decal | Area fills: concrete, junction box, white stripes (two densities), yellow stripes, green bike, red bus, asphalt | Chevron, grid, angle/step/colour control |
| Fillers 3D: Pavement, Grass, Gravel, Ruined, Cliff, Custom Texture | Flat surfaces: grass (two), sand, pavement, tiles (three) | Raised (curbed) islands |
| Rules: split a line at crossings, each part its own style | Yes: `MarkingSegment` per crossing, own style and visibility (`Systems/Topology/MarkingTopologySystem.cs`) | Explicit from/to editing |
| Fillers from a contour of lines | Polygon by clicking anchors, line crossings and kerb corners; edges follow this mod's lines (`MarkingNodeToolSystem.Area.cs`, `MarkingAreaTopologySystem.cs`) | Follow vanilla lines too |
| Segment (road) markings, not just nodes (`SegmentMarking`) | Nodes only | New |
| Templates per style, default per style, presets for whole intersections, asset-linked presets | Pinned favourite styles only | New |
| Copy and paste a marking, with entrance and point reordering (`Tools/Order/`) | None | New |
| Drag points (`DragPointMode`) | None | With point offsets |
| Works with Move It | Lines follow; area fills may not (README) | Fix |
| Colour on every item | None | See 5.2 |
| Delete all at node / on the whole map | Node reset exists (`ResetNode` trigger) | Whole map |

IMT shortcuts to mirror where they fit `[V]`: `Ctrl+L` open; after picking the first point, `Shift+Click` solid, `Ctrl+Click` double dashed, `Ctrl+Shift+Click` double solid; hold `Alt` or press `Ctrl+Shift+F` for filler mode; `Shift` + an oblong point starts a crosswalk; `Ctrl+Shift+D` deletes everything at the intersection; `Ctrl+drag` or the scroll wheel changes a point's offset.

Not confirmed from the pages read, check the IMT source before promising them: mirror on paste, "create edge lines", whole-city export and import. `[?]`

### 5.2 Rendering feasibility — do this spike before the rest of section 5

Lines and fills are emitted as ordinary vanilla entities (secondary sublanes and `Game.Areas.Area`) using prefabs cloned at startup, because the vanilla decal shaders need per-instance data only the game's batch renderer supplies (`Mod.cs` comments). `[V]` That is why styles are a fixed list and have no colour, width or dash settings.

- [ ] Find a way to vary colour, width, dash and gap per line. Candidates: (a) a clone prefab per distinct parameter set, created on demand and cached by hash. The crash noted in `Setting.cs` came from *refreshing* existing clones in a live world; creating *new* ones may be safe and must be tested. (b) Per-instance colour through the game's mesh colour components `[?]`. (c) Fixed palettes large enough to cover real use.
- [ ] Same question for fills: stripe angle, step and colour.
- [ ] Outcome decides whether IMT's "everything is adjustable" model is reachable or TLM keeps curated style lists.
- **Answer, 2026-12-12 (markings package), from the decompile: no free values. TLM keeps a fixed set of clones made at start-up.**
  - What the renderer reads per lane instance is fixed by `Rendering/LaneProperty.cs`: curve matrix, curve params, curve scale, info-view colour, deterioration, outline, LOD fade, flow, hanging distances and three colour masks `[V]`.
  - **Width:** the decal box is the mesh's bounds (`Rendering/BatchDataSystem.cs:1140-1141`, `size = MathUtils.Size(meshData.m_Bounds)`). The only per-entity term is `CurveScale`, which comes from `NodeLane.m_WidthOffset` (`BatchDataHelpers.cs:642-646`, `BatchDataSystem.cs:1213-1221`). For a decal it only widens the box it is drawn in (`BatchDataHelpers.cs:548-554`); whether the decal shader also scales the paint by `colossal_CurveScale` is in the shader, not in `Game.dll` `[?]`. Vanilla secondary lanes are spawned with the plain lane archetype, without `NodeLane` (`Net/SecondaryLaneSystem.cs:1399`, `m_LaneArchetype`; archetypes in `Prefabs/NetLanePrefab.cs:41-74`), so nothing the game draws uses it on markings. Not usable without seeing it.
  - **Dash and gap:** the mesh's length and its tiling count (`BatchDataSystem.cs:1172, 1187`, `GetTileCount(curve, size.z, meshData.m_TilingCount, ...)`). Prefab data, not per entity.
  - **Colour:** the colour masks come from the entity's `MeshColor` buffer (`BatchDataSystem.cs:1307-1328`), which a lane only has when one of its meshes carries `ColorProperties` (`Prefabs/NetLaneGeometryPrefab.cs:41-55`); `MeshColorSystem` would fill it from a per-entity `CustomMeshColor` (`Rendering/MeshColorSystem.cs:491-496`). Whether the game's marking meshes carry `ColorProperties`, and whether the decal shader reads the masks, is asset data `[?]`; that the game ships white and yellow as separate meshes ("White Solid Line Mesh", "Yellow Solid Line Mesh") suggests the colour is in the texture.
  - **Fills:** a fill is a `SurfacePrefab` area drawn with the material of its `RenderedArea` (`Prefabs/RenderedArea.cs:29-79`); stripe angle, step and colour are in that material. No per-entity values.
  - **Mid-session prefabs:** not used. The fixed set is made in `EdgeLineCloneSystem` at `PrefabUpdate`, like every style before.
  - **What was built on this:** line styles are a choice among prepared clones: the existing fourteen plus thick white, G87 blue solid and dashed (the meshes the edge-line and parking options already use), and clones of the game's own stop line and yield line. Stripe angle and spacing are free values after all, by painting a fill with lines instead of a textured surface (5.3, fill styles).

### 5.3 Tasks

- [ ] **Stop lines.** Allow a line between two points on the same segment end, with its own style list. Auto-placement comes in section 6.
  - 2026-12-12: as two line styles, `StopLine` (17) and `SharkTeeth` (18) in `Components/MarkingStyle.cs`, drawn like any line between two dots (the dots across an approach give a line across it). Their clones copy the game's own crossing markings, found by hosting, not by name: the marking hosted with `m_RequireStop` resp. `m_RequireYield` in `SecondaryLane.m_CrossingLanes` (`Prefabs/SecondaryLaneInfo2.cs`), per theme by `ThemeObject`, preferring one that crosses 'Car Drive Lane 3' (`EdgeLineCloneSystem.FindCrossingSources`; the log names the pick). Without a source the style draws as Solid. Not tested in-game.
- [ ] **Crosswalks.** New item type between two points on one segment end, with a width: Zebra, Double Zebra, Ladder, Parallel Solid, Parallel Dashed, Solid, Chess Board. New component beside `MarkingLine`, new emission system beside `MarkingSegmentEmissionSystem`. Lines crossing it are cut (IMT does this).
- [ ] **More line styles.** Shark teeth (yield line), zig zag, asymmetric double dashed. Each new style follows the three-step recipe in `Components/MarkingStyle.cs` (enum value, prefab clones in `EdgeLineCloneSystem`, UI entries).
  - 2026-12-12: shark teeth (above), thick white (14), G87 blue solid (15) and dashed (16). Zig zag and asymmetric double dashed: the game has no such mesh, and 5.2 rules out making one; not built.
- [ ] **Text and symbols** (speed numbers, bus, bike, arrows) as decals along a line or at a point.
  - 2026-12-12, read, not built: the game's lane arrows and lane text are static object prefabs (`LaneDirectionObject`, `TrafficSignData` with `BusOnly`/`TaxiOnly`), placed as `Secondary` sub-objects of the edge from its composition objects and chosen per lane by `SecondaryObjectSystem` (`Objects/SecondaryObjectSystem.cs:2742-2900, 3363-3373`). Reusing them means TLM creating object entities, a path no marking style uses today, and one whose result cannot be checked without the game. Left for a package that can test in-game.
- [ ] **Object lines.** Props, trees or a network (bollards, fences) placed along a line.
  - 2026-12-12, read, not built: an object can be owned by a junction (`Owner`; `SubObjectSystem` deletes the sub-objects of a deleted owner, `Objects/SubObjectSystem.cs:398-422`), but `SecondaryObjectSystem` manages only the owner's objects flagged `Secondary` (`SecondaryObjectSystem.cs:723, 1164-1195`), so TLM's objects would need their own spawn-and-diff pass, as the lines have. The game itself creates objects through creation definitions and the tool pipeline, not directly. Same reason as text and symbols: not built blind.
- [ ] **Point offsets.** Per-point sideways offset, saved; `Ctrl+drag`, scroll wheel, numeric field. Extend the endpoint identity in `MarkingEndpointExtractor`.
  - 2026-12-12: built without touching the identity. `MarkingPointOffset` (edge, gap, metres) in a buffer on the node; `MarkingEndpointExtractor.Extract` moves the dot along the cross-section through it (`MarkingEndpoint.lateral`), so lines, fills, hit tests, overlay and popovers follow. Ctrl + wheel on a hovered dot (0.1 m, with Shift 0.5 m, ±5 m), with the game's camera zoom held by an input barrier meanwhile (`InputManager.CreateActionBarrier`, `Input/InputManager.cs:2130`; `InputBarrier.blocked`, `Input/InputBarrier.cs:27`); a number field for the dot picked as a line's start. Ctrl+drag not built. Not tested in-game.
- [ ] **Fill styles.** Chevron and grid; angle, step and colour if 5.2 allows.
  - 2026-12-12: stripes, grid and chevron, painted with lines. `MarkingArea` version 2 adds `fillKind`, `fillAngleDeg`, `fillSpacingM`, `fillLineStyle` (version 1 reads as a surface). `Geometry/MarkingFillGeometry.cs` clips parallel lines to the area's outline; `MarkingFillEmissionSystem` paints each piece with the line clones, exactly as a hand-drawn line. Angle is against the outline's longest edge, spacing 0.5-10 m, colour by the line style. Limits: the first 14 areas of a junction, 113 stripes per area (PathNode slots, `MarkingSublanes`). Not tested in-game.
- [ ] **Raised fills.** Curbed islands (pavement, grass, gravel) with height and curb size.
  - 2026-12-12: not possible with the areas TLM emits. A fill is a `SurfacePrefab` area, drawn as a decal of its `RenderedArea` material (`Prefabs/SurfacePrefab.cs:9-25`, `Prefabs/RenderedArea.cs:42`, decal layers); it has no height. The game's raised medians and islands are road mesh pieces with heights (`Prefabs/NetPieceData.cs:9-11`, `m_HeightRange`, `m_SurfaceHeights`). A raised island needs a new mesh. The flat pavement, grass and sand fills stay.
- [ ] **Fill edges follow vanilla lines**, not only this mod's lines (current limitation in the README).
  - 2026-12-12, not built: on a junction with hand-drawn lines the game draws no junction markings at all (`CustomSecondaryLaneSystem.cs:403-406`), so there is nothing of the game's to follow there; on others its markings are secondary lanes rebuilt as new entities with every junction rebuild, with no identity a saved vertex could refer to. Following the junction's traffic lanes' edges instead (curve offset by half the lane width) would work from the game's data and is the way to do it.
- [ ] **Fills survive Move It** and road reshaping.
- [ ] **Segment markings.** Run the editor along a road between two nodes (lane lines, bus-lane fills, parking boxes).
  - 2026-12-12, not built in the markings package: it needs an extractor for cross-sections along an edge, an edge-owned emission (the secondary lane pass deletes and the emission respawns, as at nodes), a tool mode, saving on the edge, and the carry-over in `SegmentRuleSystem`. Left whole rather than half; the slot ranges in `MarkingSublanes` apply per owner, so an edge would have the same room as a node.
  - 2026-12-12, road markings package, plan (Phase 0), from the code before any was written. Line numbers in `Net/` are the decompile (`decomp/Game/Game/Net/`).
    - **Who owns what the editor emits at a junction.** Hand-drawn lines (`MarkingSegmentEmissionSystem`), stripe fills (`MarkingFillEmissionSystem`) and automatic items (`AutoMarkingSystem`) are `SecondaryLane` sublanes with `Owner` = the node and PathNodes of the node in TLM's slot ranges (`MarkingSublanes`: 16384+, 18432+, 32768+; the game numbers its own from 0, three per lane, `SecondaryLaneSystem.cs:1319`). Fills are `Game.Areas.Area` entities tagged `TLMAreaLink`. Nothing keeps the game from deleting the sublanes, and nothing has to: `SecondaryLaneReferencesSystem` puts every owned secondary lane into the owner's `SubLane` buffer (`SecondaryLaneReferencesSystem.cs:86-144`); when the owner is `Updated`, the secondary lane pass collects all of them (`FillOldLaneBuffer`, `SecondaryLaneSystem.cs:945`) and tags every one it did not make again `Deleted` (`RemoveUnusedOldLanes`, line 958, called at 839), TLM's included; the emission systems see their tagged count change and spawn them again the next frame. A deleted owner takes its secondary lanes with it (`DeleteLanes`, line 294). The invariants, in the emission comments: never tag the owner `Updated` from a spawn (runaway loop), keep to the slot ranges, exclude `Temp` and `Deleted`, links are not saved (the first rebuild after a load clears the untagged copies). **An edge can own them the same way**: it has a `SubLane` buffer, the reference system does not care what the owner is, and the same `UpdateLanes` runs on edges, so when the game rebuilds an edge's lanes our sublanes go and are spawned again; when the edge is split it is deleted, its sublanes with it, and the data has to move to the pieces (below).
    - **Where the game paints each line along an edge.** In `UpdateLanes` every edge sublane whose prefab hosts `SecondaryNetLane` entries (not master, not secondary) gives two lane corners: its right side and its left side in its own direction (`SecondaryLaneSystem.cs:395, 409`; `MathUtils.Right(v) = (v.y, -v.x)`, `Colossal.Mathematics`). Each corner is paired with the corner of the neighbouring lane on the same boundary, or stands alone at an outer edge, and the hosted markings whose flags fit are made by `CreateSecondaryLane(owner, leftLane, rightLane, prefab, ...)` after the label `IL_17bf` (line 808). Markings across a lane (stop lines, parking ticks) are a separate branch (from line 440). **One line is one lane boundary**: the lane's composition index (low byte of `Lane.m_MiddleNode`, `LaneSystem.cs:4161-4163`), the corner's side, and the lane's direction (`LaneFlags.Invert` in its `NetCompositionLane`, which inverts the curve, `LaneSystem.cs:4220-4222`) give the boundary's lateral position in the composition: `m_Position.x` ± half the lane width, x from the composition's centre, positive towards the edge's right (`EdgeGeometry` `m_Right`; lanes sit at `t = x / width + 0.5` between `m_Left` and `m_Right`, `LaneSystem.cs:4145`). That position is the saved identity of a line. **The existing switch**: `MarkingOverride` with `HideAll` on the owner, or a node with drawn lines, jumps over all generation to `RemoveUnusedOldLanes` (`CustomSecondaryLaneSystem.cs:399-407`). It already works on edges; only the panel never set it there. **One line of one edge**: a check at `IL_17bf` that looks up the edge's setting for that boundary and either skips the marking (hidden) or swaps its prefab for the style clone before `CreateSecondaryLane`, which then reads the clone's own `SecondaryLaneData` (line 1024). A boundary with two hosted markings gets the swapped style once.
    - **Anchor dots.** At a junction `MarkingEndpointExtractor.ExtractForEdge` takes the composition's road lanes (not secondary, utility or master), merges copies at the same x, sorts them, and places a dot on every boundary of touching lanes, two on a median, by lateral fraction on the node-side cap chord; identity `(edge, gapIndex)`, with 1000+ for parking bay edges and 2000+ for the setback row 8 m back; offsets in `MarkingPointOffset` by the same key. **On an edge** a dot is named by `(edge, gapIndex, row)`: gapIndex by the same lateral rule, so the road's dots line up with the junction's; row 0 at the start end where the junction's outer row sits, then one row every 8 m along the centre line, the last at the end end. Packed into the existing `int` gap field of `MarkingLine` (`row * stride + gap`), so lines and area vertices keep their layout; valid through save and load (entity + numbers from the composition), dropped with the lane signature.
    - **Existing upkeep.** `SegmentRuleSystem.CarryOver` copies edge data to the pieces of a split edge (same prefab, on the old curve) with a `sameWay` flag, and `DropStale` removes per-lane data of `Updated` edges whose `LaneConnectorUtils.Signature` changed (`SpeedLimitUtils.RemoveStale`). `RouteUtils.CollectStretch` walks the stretch between the two nearest junctions (ending where the road type changes); `RouteUtils.Build` orders it into a chain with its nodes, which tells which pieces run the other way.
    - **Order of work.** Phase 1 (the game's lines on a road: per-line hidden or restyled, whole-road hide, Shift for the stretch, carried over a split, dropped with the signature), then Phase 2 (dots, lines and fills on a road through the same topology and emission, generalised from "node" to "node or edge"), then Phase 3. Each phase builds on its own.
  - 2026-12-12, road markings package, built (all three phases), builds, not tested in-game.
    - **The game's lines on a road (Phase 1).** `MarkingEdgeLine` (`Components/MarkingEdgeLine.cs`, version 1): a buffer on the edge, one entry per line not left to the game: lateral position (composition metres, positive to the edge's right), mode `Hidden` / `Restyled`, a `MarkingStyle`, the `LaneConnectorUtils.Signature` it was made for. Applied in the secondary lane pass at `IL_17bf` (`UpdateLanesJob.TlmEdgeLine`, `CustomSecondaryLaneSystem.Tlm.cs`): the boundary of the two lane corners is worked out from the composition as in the plan above and compared with both corners; hidden skips the marking, restyled swaps its prefab for the style's clone of the city's theme (`TlmLineStyles`, filled each update from `EdgeLineCloneSystem.GetCloneEntity`), once per corner pair, falling back to Solid, and to the game's own while no clone is baked. An edge without the buffer returns at the first test. The whole-road switch is the existing `MarkingOverride` with `HideAll`, which the pass already honoured on edges. Panel rows: `Geometry/MarkingEdgeLineExtractor.cs` lists the boundaries of every composition lane whose prefab hosts markings, marks those the edge's secondary lanes run along (pieces across the road, shorter than 1 m or tagged by TLM are left out), adds the saved ones, sorts left to right. Writes in `Systems/Emission/MarkingEdgeLines.cs`; each tags the edge `Updated`.
    - **Drawing on a road (Phase 2).** No second copy of the junction code: the edge takes the node's place as the owner of `MarkingLine`, `MarkingSegment`, `MarkingArea` and the rest. The six owner queries (`MarkingTopologySystem` ×2, `MarkingSegmentEmissionSystem`, `MarkingAreaTopologySystem` ×2, `MarkingAreaEmissionSystem`, `MarkingFillEmissionSystem`) take `Node` or `Edge`; `MarkingEndpointExtractor.Extract` gives an edge owner its own dots (`ExtractAlongEdge`): the start cap's gaps and lateral fractions by the junction rule, rows at 0 m (start cap), every 8 m along the centre line, and the end cap as row 999; `gapIndex = row × 10000 + gap`, so `MarkingLine`, `MarkingAreaVertex` and `MarkingPointOffset` keep their layout. The secondary lane pass keeps the game's markings on an edge with drawn lines (the existing "no vanilla markings" rule is for nodes only). Sublanes and fill areas are owned by the edge (`Owner`, PathNodes of the edge in the same slot ranges); the edge's own rebuilds delete them and emission spawns them again, as at a node. Tool (`MarkingNodeToolSystem.Road.cs`): a click on a road selects it (from a junction only further than 20 m from its centre, or on a road not touching it); `_selectedNode` then holds the edge, so the junction's state machine, hit tests, area mode and dot nudge work unchanged. A line on a road starts straight unless both dots' tangents run along it (then the adaptive arc follows the bend). Overlay: road outlines, the hovered panel row, the stretch with Shift, and on a road only the dots within 40 m of the cursor. Panel: the junction panel with a road section in place of the junction's (`RoadSection`, `TLMUISystem.MarkingRoads.cs`).
    - **Upkeep (Phase 3).** Split: `SegmentRuleSystem.CarryOver` calls `MarkingEdgeLines.CarryOver`, which moves the line settings (mirrored for a piece that runs the other way, kept only where the piece has the boundary) and, through `MarkingRoadDrawing.CarryOver`, the drawn lines, their parts, fills and dot offsets: a dot goes to the piece's nearest row (≤ 4.5 m along) on the same boundary if it lies on the piece; **a line or fill across the cut is dropped** (choice: snapping it to the cut would make a line the player did not draw). Lane change: `MarkingRoadSettings` (version 1, the signature the drawing was made on, recorded on the first drawing) and `SegmentRuleSystem.DropStale` → `MarkingEdgeLines.RemoveStaleDrawn` clears the drawing with one Info line; line settings of another signature go the same way. Stretch: `MarkingEdgeLines.ForEachInStretch` (`RouteUtils.CollectStretch`, roads of the same prefab and signature; `RouteEdge.flipped` says which run the other way); `MarkingRoadDrawing.MapForStretch` maps end rows to end rows (swapped for a reversed road), inner rows by distance from the same end, boundaries by lateral fraction (mirrored). Shift on a road line choice, on the click that finishes or removes a line, and on the click that closes a fill. A fill whose vertex sits on a line crossing needs both lines on the other road. Automatic layer: `AutoMarkingSystem.Compute` adds the visible parts of the connected roads' drawn lines to the hand-drawn set, so an automatic item under a road line is not painted; a road's changed lines requeue its two junctions.
    - **Open.** "Reset all markings" (City settings, `CityMaintenanceSystem`, outside this package) queries nodes only and leaves roads. A split piece's area pieces start visible (per-piece visibility is not carried). Slot limits are per owner: 64 lines × 32 parts on one road, 14 striped fills. `Owner` = edge on fill areas follows the node case; whether any game system treats net-owned areas differently is `[?]`.
- [ ] **Templates.** Save a style with its parameters, set a default per item type, modifier keys draw with the default.
- [ ] **Presets and copy/paste.** Copy a whole junction's markings and paste onto another, with a step to match up approaches (rotate, mirror). Save as a named preset.
- [ ] **Export and import** all markings of a city to a file.
- [ ] **Delete all markings on the map**, in Maintenance, with confirmation.
- [ ] **Panel tabs** like IMT: Lines, Crosswalks, Fillers, Points, Templates, Presets.

---

## 6. What only a combined mod can do

The upstream README states that markings and traffic rules "don't sync automatically". With both in one mod they can.

- [ ] Stop line painted where an approach has a Stop sign or a traffic light.
  - 2026-12-12, `Systems/Emission/AutoMarkingSystem.cs`, not tested in-game. The game paints its own stop and yield lines from the lane flags: an edge lane gets the junction lanes' `Stop`, `Yield`, `TrafficLights` (`Net/LaneOverlapSystem.cs:179, 296-325`), and the secondary lane pass draws a crossing marking hosted with `RequireStop` when the lane has `Stop`, `TrafficLights` or `LevelCrossing`, one with `RequireYield` when it has `Yield` (`Net/SecondaryLaneSystem.cs:440-455, 545-575`). Priority Signs sets those flags through the lanes, so the game already paints for the player's signs. **TLM adds only what the game leaves out:** an incoming lane that carries the flag but whose lane prefab hosts no such crossing marking at all (any theme). It places it as the game does: the node-side cap moved by the marking prefab's `SecondaryLaneData.m_PositionOffset`, from the lane's right corner to its left, neighbouring pieces within 1 m joined (`AddCrossingLane`). Not added: level crossings, and lanes the game strips of `Yield` because they cross nothing (`LaneOverlapSystem.cs:313-316`). Which lane types the game leaves out is asset data `[?]`: possibly none.
- [ ] Shark teeth painted where an approach has Yield.
  - 2026-12-12: with the stop line, above.
- [ ] Lane arrows on the road match lane connectors and lane arrows.
  - 2026-12-12, read, nothing built: they do, with exceptions. The painted arrows are edge composition objects with `LaneDirectionData`; `SecondaryObjectSystem` picks each one's variant from the closest edge lane's `CarLane` turn flags (`Objects/SecondaryObjectSystem.cs:2742, 2845-2890, 3363-3373`), and those flags are the junction lanes' own, copied onto the edge lane (`Net/LaneOverlapSystem.cs:296-325`). The junction lanes are the ones `CustomLaneSystem` builds from connectors and arrows, so the arrows follow. Not in these cases: a lane whose only way out is a merge or split the game builds `Unsafe`, since unsafe junction lanes are not counted (`LaneOverlapSystem.cs:813-816`); turns of a master lane on a slave edge lane (`LaneOverlapSystem.cs:309-312`); an approach without turning lanes, where no arrow is shown unless a turn is forbidden (`SecondaryObjectSystem.cs:2852-2857`); a combination without its own arrow prefab gets the closest one (score at `SecondaryObjectSystem.cs:3366-3372`); roads whose composition has no arrow objects get none.
- [ ] Crosswalk paint removed where crossing is banned (section 4).
  - 2026-12-12: the game does it (section 4, first box); "hide the paint only" is built (section 4).
- [ ] Solid line before the junction where lane changing is banned (the setback anchor row already exists for this).
  - 2026-12-12, `AutoMarkingSystem.AddApproachLines`, not tested in-game. "Not allowed" is read as an exception to a city that allows it: the Lane changing policy is on, the approach stores `NoLaneChange`, Junction Restrictions is switched on, and the node is a junction (`JunctionRuleUtils.IsJunction`). The game's own default (no lane change inside a junction, policy off) paints nothing, so a city without the policy looks as before. The line runs from the setback dot to the dot at the junction on every divider between two incoming lanes that touch.
- [ ] Parking lines removed where parking is banned.
  - 2026-12-12: per lane in the secondary lane pass, no prefab touched. `UpdateLanesJob.TlmSkipParking` (`CustomSecondaryLaneSystem.Tlm.cs`) leaves out the four parallel parking clones (`ParkingLineCloneSystem.GetCloneEntities`) on a parking lane whose side (`ParkingLaneFlags.RightSide`, as `ParkingBanSystem.SideOf`) is banned in `ParkingBan`; both the line (lane corner pairs) and the end ticks (crossing branch). `AutoMarkingSystem.WatchParkingBans` has the road rebuilt when a ban changes, so the lines go and come back at once. Stands aside with the option off or Parking Restrictions switched off for the city. Not tested in-game.
- [ ] Speed limit numbers painted on request.
  - 2026-12-12: not built (needs text decals, 5.3).
- [ ] One switch per junction: "auto markings from traffic rules" vs "manual". Manual edits always win.
  - 2026-12-12, road markings package: lines drawn on a road (5.3, segment markings) count as hand-drawn for the junctions at its two ends, so an automatic item in the same place is not painted. Not tested in-game.
  - 2026-12-12: `MarkingNodeSettings.autoMode` on the node (no component: automatic). After a load, nodes with hand-drawn lines or fills and no setting become manual once (`AutoMarkingSystem.MigrateHandDrawnJunctions`); the tool stores automatic when it first draws on a node, so that never meets newer work. Manual paints none of the automatic items; a hand-drawn line passing within 0.75 m of an automatic item's ends and middle wins over it. Global option "Paint markings from traffic rules" (`TLMSetting.AutoMarkingsEnabled`). Not tested in-game.

---

## 7. Suggested order

| Step | Contents | Why here |
|---|---|---|
| M0 | Section 1 (rebrand), commit the `MathF` fix | Everything else builds on the new names |
| M1 | Section 2 (decompile, tool framework, toolbar, lane identity, conflict detection) | Shared by all tools |
| M2 | Section 4 (crosswalks), 3.6 (toggle lights), 3.11 (parking), 3.9 (speed limits), flag-based parts of 3.5 | Small, mostly vanilla flags, low risk |
| M3 | 2.5 spike, then 3.2 (lane connectors), 3.3 (lane arrows), 3.4 (priority signs), rest of 3.5 | The hard dependency for most traffic features |
| M4 | 5.2 spike, then stop lines, crosswalk styles, point offsets, templates, copy/paste | Biggest visible gain on the markings side |
| M5 | 3.8 and 3.7 (timed and manual lights) | Largest single feature |
| M6 | 3.12 (bulk applicators), 3.10 (vehicle restrictions), 3.13, 3.14, section 6 | Need the earlier tools |
| M7 | Rest of section 5 (segment markings, object lines, raised fills, export/import), 3.15, 3.16 | Polish and long tail |

---

## 8. Game bugs TLM works around

Bugs in the game's own code that TLM guards against. Each entry says what the game does wrong, how it was found, what TLM does about it, and how to tell when the game has fixed it so the guard can go.

### 8.1 Car put on a destroyed lane when its route arrives (crash)

**Status:** guard built 2026-12-11 (`Systems/Lanes/StalePathGuardSystem.cs`), in-game check pending. Corrected the same day: it was registered with `UpdateAt`, which put it after every game system of the phase, `CarNavigationSystem` included (0.2, system order), so it only caught a stale route when the car's turn came a frame or more later. It is now registered with `UpdateBefore<StalePathGuardSystem, CarNavigationSystem>`. The crash cannot be produced on demand; the guard logs every time it steps in.

**The bug**, `[V]` against the 1.7.0f1 decompile, `Game.Simulation.CarNavigationSystem.UpdateNavigationJob`:

- `UpdateNavigationLanes`, lines 671-685. A car whose current lane is missing or obsolete looks for the nearest lane (`TryFindCurrentLane`, 100 m). If it finds none and its route has just been delivered (`PathFlags.Updated`), the game puts it on the route's first element: `currentLane = new CarCurrentLane(pathElement, carLaneFlags)` (line 683). **There is no check that `pathElement.m_Target` still exists.**
- `UpdateNavigationTarget`, line 1598, runs next for the same car: `m_PrefabRefData[currentLane.m_Lane]`. On a destroyed entity this is a read through a null archetype pointer: access violation, the game closes with no error dialog.
- Everywhere else the game does check: the current lane at the start of each update (`CurrentLaneCache`, `CarNavigationHelpers.cs:65`), route elements when they become upcoming lanes (line 837), upcoming lanes before the car moves onto them (lines 1119 and 1884). Line 683 is the one hole.
- Why the element can be dead: routes are computed in the background. A lane that existed when the route was worked out can be deleted and destroyed (end-of-frame cleanup, `CleanUpSystem`) before the car consumes the route.

**Who can hit it:** anyone. Any road edit that rebuilds lanes while routes are being computed opens the window: bulldozing, upgrading, building into a junction. It needs a car with no lane within reach at that moment, which is uncommon, so in an unmodded game it shows up as a rare, unexplained crash while editing busy roads `[?]` (inferred from the code, not measured).

**How TLM is involved:** TLM does not cause it, but it widens the window. Every change to a junction's lane rules (connectors, arrows, U-turn, lane change) rebuilds lanes there, so lane entities are destroyed and recreated far more often than in normal play. The crash on 2026-12-11 came after an afternoon of toggling rules on one junction and then building a road that sent a wave of re-routing traffic through it.

**The irony:** the guard is not specific to TLM's lanes. It covers the game's hole for every cause, so a city running TLM is protected from this crash even when the trigger is a plain bulldoze that has nothing to do with TLM. The mod that makes the bug likelier is also the fix for it.

**The guard:** `StalePathGuardSystem`, `GameSimulation`, ordered before `CarNavigationSystem`. A Burst job looks at every car route marked `Updated`; if its first element (`pathElements[m_ElementIndex].m_Target`) does not exist, the route is cleared, `Updated` is dropped and `Obsolete` is set. The vehicle's own AI then requests a new route (`VehicleUtils.RequireNewPath`), the same thing it does when a road is removed under a route. Cost: one flag test per car per simulation step, and an existence check only for routes delivered that step. Each intervention adds a line to `TrafficLanesMarkings.Mod.log` ("stale route guard: ...").

**How it was found** (worth keeping; the next crash will need the same steps):

- The game leaves no stack trace and Windows logs no error event. The crash reporter does write a minidump: `%LOCALAPPDATA%Low\Colossal Order\Cities Skylines II\.cache\backtrace\crashpad\reports\*.dmp`.
- Parsed with a short Python script (exception record, module list, crashing thread's registers and stack): access violation reading address `0x70` in `lib_burst_generated.dll`, the game's Burst library, on a job worker thread. TLM's own Burst library was loaded but not involved.
- The game ships no symbols for that library, and its exports are only hashes. The function was identified by disassembling the crash site (Python `capstone`, function bounds from the DLL's `.pdata`) and matching its float constants (4/15, 277.77777, 11.111112) to the decompile: `UpdateNavigationTarget`. The faulting call is the shared "get component data" helper taking its slow path with a null archetype, called for `PrefabRef` right after the `currentLane.m_Lane == Entity.Null` test: line 1598.
- The register pointing at the car's `CarCurrentLane` was inside captured stack memory: lane `Entity(248375:19)`, no change lane, curve position `0.536` three times, flags `FixedLane` only, everything else zero. That is exactly, and only, what the constructor at line 683 produces. The version number 19 says that entity slot had been reused many times, as rebuilt junction lanes are.

**Not the cause** (checked, so nobody has to again): TLM never calls `DestroyEntity` (lanes are tagged `Deleted` and destroyed by the game's cleanup, as in vanilla); `CustomLaneSystem` runs in `Modification4` like the system it replaces, ahead of `FixLaneObjectsSystem` in `Modification5`; the car was not standing on a lane that vanished under it, because the game re-checks that at the start of each update.

- [ ] Confirm in-game that the guard's log line appears under heavy re-routing and that no crash follows.
- [ ] Find out why a car can have no lane within 100 m at that moment (spawning, leaving a building, an access restriction filtering every candidate `[?]`).
- [ ] After each game patch, re-read lines 671-685 of `CarNavigationSystem`. If an existence check has been added there, remove the guard.
- [ ] When the mod goes public: report the bug to Colossal Order with the two line references, and mention the guard in the README.

---

## 9. Sources

- TM:PE workshop page: <https://steamcommunity.com/sharedfiles/filedetails/?id=1637663252>
- TM:PE documentation: <https://doc.tmpe.me> (key features, lane connectors, lane arrows, priority signs, junction restrictions, speed limits, vehicle restrictions, parking restrictions, traffic light pages, adjust roads, roundabout policies, policies, gameplay, overlays, maintenance)
- TM:PE source (MIT): <https://github.com/CitiesSkylinesMods/TMPE>
- Hide TM:PE Crosswalks: Renewed: <https://steamcommunity.com/sharedfiles/filedetails/?id=3682758360>, source (MIT) <https://github.com/ary-2k/Hide-Crosswalks-Renewed>
- Intersection Marking Tool: <https://steamcommunity.com/sharedfiles/filedetails/?id=2140418403>, source (MIT) <https://github.com/MacSergey/NodeMarkup>, wiki <https://github.com/MacSergey/NodeMarkup/wiki>
- Upstream of this fork (GPL-3.0): <https://github.com/mxerf/town-road-lane>
- CS2 mods for behaviour reference only (no license): <https://github.com/krzychu124/Traffic>, <https://github.com/slyh/Cities2-TrafficLightsEnhancement>, <https://github.com/ZessonsDE/TrafficToolEssentials>
- Game type, field and enum names: read from `Cities2_Data/Managed/Game.dll` metadata, game version 1.7.0f1
