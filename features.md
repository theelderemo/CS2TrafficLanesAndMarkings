# Traffic, Lanes & Markings — Features

What the mod does today and what is wanted. This is the short, player-facing list; [todo.md](todo.md) holds the research, the technical plan and the build order (numbers in brackets point at its sections).

- **Implemented**: built into the mod and working.
- **Planned**: wanted, not built. Add, reword, reorder or delete items here freely; this is the place to say what the mod should become.
- Updated with every change to the mod: an item moves from Planned to Implemented when it is built.

Last updated: 2026-12-12 (road markings package).

---

## Implemented

### Tool box and interface

- One button in the game's top-left row opens the **tool box**: a floating window with a button per tool. Drag it by the title bar, resize it by the corner; its place and size are remembered.
- **Hints panel** under the tool buttons: what the mouse and keys do in the active tool's current step, plus a short message when a click is refused. The `?` in the title bar hides it.
- A rebindable hotkey per tool, and an "activate" button per tool in the options page for when another mod takes the key.
- Hover and selection rings on junctions; icons on the map that shrink with distance and disappear far from the camera.
- **Overlay opacity** setting for the map icons.
- **Persistent overlays** (options, off by default): keep a tool's changes visible whenever the tool box is open. Available for Junction Restrictions, Lane Connectors, Priority Signs, Speed Limits, Parking Restrictions, Vehicle Restrictions, and manual and timed traffic lights.
- Right-click steps back or closes a tool without reacting to a camera drag; `Esc` does the same.

### Traffic

- **Toggle Traffic Lights** (`Ctrl+Shift+T`)
  - Click a junction to add or remove its traffic lights. Adding lights also clears an all-way stop.
  - Icons on nearby junctions: lights, no lights, locked.
  - Level crossings and roundabouts are refused with a message (game rules).
  - Uses the game's own road-upgrade flags.
  - The tool also remembers its choice on the junction. Lights you removed stay away when a road there is upgraded later; lights you added are left alone by the "automatically add traffic lights" policy. Junctions toggled before this existed behave as before.
  - Junctions of tram tracks alone can be toggled too (the game allows traffic lights there). Train and metro junctions cannot: the game has no signals for them to switch (3.6).
  - Removing a junction's lights also removes its manual setting or timed program.
- **Manual Traffic Lights** (`Ctrl+Shift+N`)
  - Click a junction with traffic lights: it comes under your control with the lights it shows at that moment.
  - Every road shows a light for each way through the junction that exists there (left, ahead, right, U-turn) and one for its pedestrian crossing. Click a light to switch it between red and green.
  - A light that goes from green to red shows amber and then all-red first, exactly as the game changes its own lights.
  - The junction stays as you set it when the tool closes, and is saved with the city. The **AUTO** icon in its middle, or `Delete`, gives it back to the game.
  - Not on level crossings and moveable bridges, nor on a junction with a timed program.
- **Timed Traffic Lights** (`Ctrl+Shift+G`)
  - Click a junction with traffic lights; a window opens with its program.
  - **Presets** fill in a program in one click: *Opposite roads* (opposite roads go ahead together with the turn to the kerb side, then their turns across the road get a protected step), *One road at a time* (split phasing), or an empty two-step program. *Add pedestrian step* adds a step where every crossing is green and all vehicles wait (scramble), to either.
  - **Steps**: add, remove, move up and down, rename; each has a minimum and a maximum time in seconds. The step chosen in the window is shown on the junction, and its lights are switched by clicking them on the map.
  - **Start** and **Stop**; **Test** runs the program only while the junction is selected; **Skip** ends the current step now. Between steps the game's own amber and all-red phases run.
  - **Adaptive timing**: after its minimum a step ends as soon as more vehicles wait on red than flow on green (counted on the last 60 m of each road into the junction, and inside it), and never later than its maximum. The window shows both numbers. A step with the same minimum and maximum always runs its full time.
  - Times are game time: the program keeps pace with traffic at every game speed and stands still while the game is paused.
  - **Groups**: *Add junctions*, then click other junctions with lights; they switch together on one timeline. A junction without a program joins with every light red; one with a timed program needs as many steps. Steps added, removed or moved are changed at every junction of the group; the lights are each junction's own. *Leave group* keeps the junction's program, stopped. When the leading junction loses its lights or is bulldozed, the next one leads.
  - **Copy, Paste, Rotate**: copy a program and paste it on a junction with as many roads, road by road clockwise; the rotate buttons move every road's lights to the next road round.
  - `Delete` or *Remove* takes the program away. Removing the junction's lights does the same. A road removed from the junction drops its lights (one line in the log); a road added is red in every step until you set it.
  - Markers on junctions under manual control (amber) and with a program (blue stopped, green running), also as a persistent overlay (options, Overlays).
  - Saved with the city; survives a rebuild of the junction's lanes (another tool changing a rule there) and an upgrade of its roads. Switching a light never rebuilds lanes.
  - Feature switch in City settings: off, every junction runs the game's own cycle; programs and manual settings are kept.
  - The light props at the junction follow the program, but they have one vehicle light per road: a road with a green turn and a red ahead shows green on its pole.
- **Remove all traffic lights** (options, Maintenance): one button with a confirmation; level crossings keep their signals.
- **Junction Restrictions** (`Ctrl+Shift+J`)
  - Select a junction; a row of icons appears across every road entering it, one per rule that applies there.
  - **Pedestrian crossing** per approach: remove the one the game built, or add one where it built none.
  - **U-turn** per approach: ban the one the game built, or allow one where it built none. Offered on two-way roads.
  - **Lane change while going straight on**: lets traffic move one lane sideways inside the junction. Off unless you switch it on.
  - **Turn on red**: at junctions with traffic lights, turning traffic may go on red when the way is clear. Near side (right, in right-hand traffic) on any approach with a road that side; far side only from a one-way road into a one-way road.
  - Icon rims show the state: grey = the game's own, red = banned by you, green = allowed by you.
  - With a city policy set (see City settings), grey means "the policy decides" and is drawn lit where the policy switches the rule on. A click on an untouched rule stores the opposite for that road, so you can ban it here under an "on" policy and allow it here under an "off" one; a second click takes your change back.
  - `Delete` resets the selected junction. What you changed stays marked on other junctions.
- **Lane Connectors** (`Ctrl+Shift+C`)
  - Select a junction, click an incoming lane, then click the outgoing lanes it may lead to.
  - A lane with connectors leads only where they go; a lane without keeps the game's connections.
  - Every existing connection is drawn: yours in the lane's color, the game's thin and grey.
  - Red marks a lane nothing leads into or out of, and a connector the game could not build.
  - **Stay In Lane** (`Ctrl+S`): every lane straight ahead only; press again to cycle both directions, one, the other, none. Junctions of up to four roads.
  - `Delete` removes the junction's connectors.
  - Works on junctions, bends and points where the road changes. Car lanes only; not on roundabouts.
  - Saved with the city. Connectors of a road that is bulldozed or changes its lanes are dropped.
- **Lane Arrows** (`Ctrl+Shift+A`)
  - Select a junction; each incoming lane shows a button for every direction a road leaves in: left, ahead, right.
  - Click a button to allow or ban that direction for the lane. A lane keeps at least one direction.
  - Button colors: blue = set by you, pale = the game's, hollow = off, orange rim = the lane has lane connectors (those decide, and the lane is locked here).
  - A direction no lane allows is closed to that approach. A U-turn needs the arrow on its side and is never added.
  - `Delete` removes the junction's arrows.
  - Arrows are kept when another road of the junction changes; they are dropped only when the lane's own road is bulldozed or changes its lanes.
  - Where your arrows leave no lane turning left (or right) although a road leaves that way, the game puts up its own "no left turn" ("no right turn") sign at that approach. Existing junctions get it the next time they are rebuilt.
- **Dedicated turning lanes** (in Lane Arrows)
  - `Ctrl+D` gives every approach of the selected junction separate lanes for turning and for going straight on; `Alt`+click a lane's button does one approach.
  - Press again for the next layout; after the last, back to the game's arrows.
  - As a city policy, for every junction at once (see City settings).
- **Priority Signs** (`Ctrl+Shift+P`)
  - Select a junction; an icon appears on every road entering it.
  - Click an icon to cycle: no sign, priority, yield, stop.
  - A yield or stop sign gives the roads still without a sign the priority sign.
  - Grey icons show the game's own rule where you have set nothing (none, yield or stop); coloured icons are your signs.
  - The game puts up the matching sign posts and stop lines itself.
  - `Delete` removes the junction's signs. Your signs stay marked on other junctions.
  - Not on junctions with traffic lights or level crossings (signals decide there), nor on roundabouts. Adding traffic lights to a junction removes its signs.
  - **Along a road.** `Shift`+click a sign icon: that road gets priority and every side road yields, at each junction along the street the road belongs to (the street as the game names it). `Shift`+`Ctrl`+click: stop signs on the side roads. Rings show the junctions while `Shift` is held. Junctions with traffic lights are skipped, and so are the two ends of the street.
  - In a North American city the icons show the yield sign as it looks there (red triangle, white centre) and priority as a through-road pictogram, since there is no priority diamond. Icons only; the sign posts are the game's.
- **Speed Limits** (`Ctrl+Shift+L`)
  - A small window opens with the tool: pick a speed, then click a road, a track or its icon on the map to set that limit. The window can be dragged.
  - Every road and track near the camera shows its speed: grey = the road's own, red = set by you.
  - **Road or lane**: the Road / Lane buttons choose whether a click sets every lane or one lane. Hold `Ctrl` to switch for a moment. In lane mode the road under the cursor shows one icon per lane; click the lane itself or its icon.
  - **Shift+click** applies to the whole stretch between two junctions. Rings show the stretch while `Shift` is held.
  - **Shift+Alt+click** applies to the whole named street, the street as the game names it, in road and lane mode. Rings show it while the keys are held.
  - **Road type**, the third mode button: click a road to make that speed the city's default for every road of its type that has no limit of its own. **Road's own** in this mode removes the default again. Green icons show the roads that follow a type default; the roads change over the next seconds, a hundred per frame. Saved with the city; the type is stored by its name, so it survives a change of your mod list.
  - **No limit**: vehicles run at their own top speed (meant for high-speed rail).
  - **Road's own** removes your limit.
  - **km/h or mph**, switched in the window or in the options. Speeds on offer: 10–140 km/h in tens, 5–90 mph in fives.
  - The numbers are the ones on the game's speed signs: a road shown as 40 gets the 40 sign.
  - The icons and the window take the look of the city's signs: round in a European city, upright in a North American one, whatever the unit. In a North American city with mph the speeds on offer are the numbers on its sign posts (25, 30, 35, 45, 55, 65, 70, which stand for the game's 30, 40, 50, 60, 80, 100, 120 signs) plus 40, 50 and 60 as plain conversions, so what you pick is what the sign post shows. Elsewhere mph is a plain conversion.
  - Keys: `=` and `-` step the speed, `/` picks no limit, `Delete` picks the road's own speed.
  - Works on roads and on train, tram and metro tracks. A tram track inside a road follows the road.
  - **Underground**: the game's elevation keys (Page Down / Page Up by default) or the Underground button in the window switch to the underground view; the icons and clicks then reach tunnels and metro tracks instead of the surface.
  - The window remembers where you dragged it.
  - Vehicles already on their way over a road whose limit you changed are sent for a new route from where they are.
  - The game does the rest from the limit: its speed signs where the speed changes, route planning (slower roads are less attractive), and district speed policies on top.
  - Saved with the city. A limit survives the road being cut by a new junction and being upgraded to another road type; limits on single lanes are dropped when an upgrade changes the lanes.
- **Parking Restrictions** (`Ctrl+Shift+K`)
  - Every road side with roadside parking near the camera shows an icon. Click the icon, or that side of the road, to ban parking there; click again to allow it.
  - **Shift+click** does that side along the whole stretch between two junctions. Rings show the stretch while `Shift` is held.
  - Applies at once: cars parked there move to the nearest free space (or are put away until their owner needs them, when there is none in reach); drivers already heading there look elsewhere; nobody is routed there to park.
  - Taxis and other vehicles can still stop at the kerb to let people in and out.
  - Roads without roadside parking have no icons. The persistent overlay shows only the bans.
  - Saved with the city. A ban survives the road being cut by a new junction.
  - Works with either lane system, so the hidden `UseVanillaLaneSystem` switch does not turn it off.
- **Vehicle Restrictions** (`Ctrl+Shift+V`)
  - Point at a road: it shows a row of six vehicle icons for each direction. Click an icon to ban that kind of vehicle there; click again to allow it.
  - The kinds: cars (with motorbikes), taxis, buses, trucks (delivery and work vehicles), services (road maintenance, garbage, post, hearses), emergency (ambulance, fire, police).
  - A row covers the lanes of one direction that lie side by side and are alike. A bus lane, or any lane of another type, has its own row.
  - **Shift+click** does the same along the whole stretch between two junctions.
  - A ban is absolute, not a penalty: the game's route planner will not send a banned vehicle over those lanes at all, so it cannot reach buildings that are only on that road either. There is no "discouraged" middle state: the game's only per-vehicle penalties follow engine, size and speed, not these six kinds (3.10).
  - Vehicles already on their way over lanes you just restricted are sent for a new route from where they are; vehicles elsewhere keep theirs.
  - Bicycles are not affected.
  - A red marker shows every road with restrictions; the persistent overlay shows the markers.
  - Saved with the city. Survives the road being cut by a new junction; dropped when an upgrade changes the road's lanes.
- **Adjust Roads** (`Ctrl+Shift+R`)
  - Click a road: the stretch between its two nearest junctions becomes the route (it also ends where the road type changes). `Shift`+click: the whole street, as the game names it.
  - Click a road at either end of the route to add its stretch there; click the first or last stretch to take it off again. The route is drawn along the roads, its ends get a dot and its junctions a ring; what a click would do is shown under the cursor (green add, red take off, white new route, orange not possible).
  - A window lists the route (street name, length, roads, junctions) and one button per bundle. A bundle's button is lit while everything it sets is in place on the route; a click then removes it again, giving those rules back to the game, also where you had set the same rule by hand.
  - **Side roads yield / Side roads stop** (priority route): priority on the route, yield or stop signs on every side road, at each junction along it.
  - **High-priority road**: side roads yield; no pedestrian crossings over the route (those over side roads stay); no lane changing inside the junctions for traffic on the route; on divided roads, no turns from the route across the other carriageway into a side road.
  - **Roundabout rules**, only for a closed ring of one-way roads all running the same way round: entering roads yield, ring lanes that only go on round the ring stay in lane through each junction (lanes that also lead out keep the game's connections, so every exit stays reachable), no crossings over the ring, no parking on the ring.
  - **Speed limit** for such a ring, from its radius, shown on the button before it is applied, rounded down to a speed the Speed Limits tool offers; only offered when it is slower than the ring's roads already are.
  - **Clear the route** removes every TLM rule on the route's roads and at the junctions along it; **Clear traffic lights** gives their traffic lights back to the game (manual settings and timed programs go). Both ask for a second click.
  - Junctions with traffic lights, level crossings and roundabouts the game built are left out of the signs and the high-priority road. Parts whose tool is switched off for the city are left out. The window says what was changed and what was skipped, and why.
  - Everything one click does is rebuilt in one go. Nothing is stored for the route itself.

### City settings

- A button at the end of the tool box (only while a city is loaded) opens the **City settings** window: three tabs, dragged by its title bar. What is set here belongs to the city and is saved with it; a city saved before this existed loads with everything on.
- **Policies** tab: city-wide rules that the tools override per junction or road. Changing one rebuilds the junctions it affects, a hundred per frame, and leaves nothing behind when it is switched back.
  - **Automatically add traffic lights** (on): off means junctions the game would give lights are built without them, and existing ones lose the lights nobody chose. Lights added with the tool stay; level crossings and moveable bridges keep their signals. A road-tool preview can still show lights that the built junction will not have.
  - **Priority signs count at traffic lights** (off): lets Priority Signs work on junctions with lights, and adding lights no longer removes the signs. The lights still decide who may go; the signs decide who gives way between movements that have green together, such as a turn across oncoming traffic. Nobody halts at a stop sign there.
  - **Dedicated turning lanes** (off): every road entering a junction gets the first turning-lane layout, where it has at least two lanes and two directions. Your own lane arrows and lane connectors win. Not on highways.
  - **U-turns at junctions**: as built / never / always (wherever the road is two-way and its median allows it). Dead ends keep their turnaround.
  - **Lane changing while going straight on** (off).
  - **Turn on red** (off), and **Turn on red, across the road** (off; only from a one-way road into a one-way road).
  - The junction policies apply at real junctions, not where a road only bends or changes type. The last four belong to Junction Restrictions and rest while that tool is switched off.
  - **Private cars and trucks may not use bus lanes** (off, under "On roads"): the game only makes bus lanes cost private traffic extra; with the policy on, cars, delivery and work vehicles are not routed over them at all. Taxis, buses, service and emergency vehicles keep their access. Takes effect over a few seconds; vehicles already on their way finish their trip. Belongs to Vehicle Restrictions and rests while that tool is switched off.
- **Features** tab: one switch each for Junction Restrictions, Lane Connectors, Priority Signs, Speed Limits, Parking Restrictions, Vehicle Restrictions and Timed Traffic Lights, which also covers Manual Traffic Lights.
  - Off: the tool leaves the tool box, its hotkey does nothing, its persistent overlay is hidden, and the game behaves as if its rules were not there. Nothing is deleted.
  - On again: the rules apply as before. Either way the change is immediate: only the junctions and roads that carry that tool's rules are rebuilt.
  - Pedestrian crossings changed with Junction Restrictions stay when that tool is switched off: they are the game's own road flags, not the mod's data.
  - Toggle Traffic Lights, Lane Arrows and Road markings have no switch.
- **Maintenance** tab: each button asks for a second click to confirm, and a line reports what was done.
  - **Clear traffic**: removes every vehicle on the move, including trains, trams, metros, ships and aircraft. Parked vehicles stay; traffic comes back by itself.
  - **Remove parked vehicles**: citizens' parked cars and bicycles. Owners get a new one when they next need it; service vehicles in their buildings stay.
  - **Reset all traffic rules**: removes every lane connector, lane arrow, priority sign, junction restriction, speed limit, parking ban and vehicle restriction, and gives crossings and traffic lights back to the game (also those changed with the game's own road tools, which are stored in the same place). Done a hundred junctions or roads per frame.
  - **Reset all markings**: every line and fill of the marking editor, city-wide.
  - **Export** and **Import** of the traffic rules (not the markings) to a text file per city name in `ModsData/TrafficLanesMarkings/TrafficRules` under the game's user data folder. Import finds each junction and road by position and road type, applies what matches, skips the rest and reports both counts; rules already in the city stay.

### Markings

- **Marking editor** (`Ctrl+M`): click a junction and draw.
  - **Lines** between anchor dots: solid, dashed (short, normal, long), double solid, the vanilla yellow set (solid, dashed, double, solid + dashed), G87 white and yellow, curb line. Adjustable curvature.
  - More line styles: **thick solid**, **G87 blue** (solid and dashed), the game's own **stop line** and **shark teeth** (give way). Draw one between two dots across an approach for a stop or give-way line. Colour, width and dash are a choice among these prepared styles: the game draws lines from fixed meshes and has no per-line colour or width (5.2).
  - Lines split where they cross; each part has its own style and can be hidden.
  - **Anchor dots** on every lane boundary, on the carriageway edge, and in a second row 8 m before the junction.
  - **Move a dot sideways**: Ctrl + mouse wheel on a dot (Shift for bigger steps), or the number field for the dot you picked as a line's start. Lines and fills on it follow; saved with the city.
  - **Area fills** over a polygon you outline: junction box, white or yellow hatching, green bike lane, red bus lane, concrete, grass, sand, pavement, tiles, asphalt patch.
  - **Stripes, grid and chevron** fills, painted with any line style, at an angle (against the area's longest edge) and spacing you set in the area's row.
  - **Hide the game's markings** per junction; reset a junction.
  - **Hide the crosswalk paint** across one road of a junction while people still cross there: the eye button per road under "Roads at this junction"; hovering a row shows the road on the map.
  - **Pin favourite styles** to the top of the style lists.
  - Keys: `Y` next line style, `A` area mode, `U` next fill.
  - *Awaiting in-game test:* **markings along a road**: click a road between two junctions instead of a junction.
    - **The game's lines on it**, listed left to right in the panel: each can stay as the game paints it, be hidden, or be painted in any of the editor's line styles (dashed to solid, white to yellow). Hovering a row shows the line on the road. The "vanilla markings" switch hides all of the game's markings on the road.
    - **Draw on it** as at a junction: rows of dots across the road at both ends and every 8 m in between, on every lane boundary and both carriageway edges, with the sideways nudge; lines between any two dots (along, across, diagonal) with every line style, curvature, splitting where lines cross and per-part visibility; fills of every kind. Only the dots near the cursor are shown. Reset clears the road.
    - **`Shift`**: a choice for one of the game's lines, a line drawn or removed, or a fill closed is repeated on every road up to the next junctions whose lanes are the same, mirrored where a road runs the other way. The panel counts the roads changed and the ones skipped.
    - Kept when the road is cut by a new junction (each piece keeps what lies on it; a line or fill across the cut is dropped); dropped when the road's lanes change (one line in the log). Your lines on a road win over the automatic items of its junctions.
    - Not yet: "Reset all markings" in City settings does not reach roads, only junctions.
- **Automatic markings** (options; changes apply after a restart)
  - Kerb-side **edge line** on city roads with 3 m lanes, with a choice of style.
  - **Yellow left edge line** on one-way and divided roads in North American-theme cities.
  - **Parallel parking** lines with end ticks, each with a choice of style.
- **Markings from traffic rules** (option "Paint markings from traffic rules", on; applies at once)
  - A stop line across a lane that has to stop (stop sign, traffic lights), shark teeth across one that has to give way, where the game paints none itself. The game already paints them on the usual lane types, from the same rules your Priority Signs set; TLM only fills the gaps.
  - A solid line from the second row of dots to the junction between incoming lanes that may not change lane inside it, where the city's lane-changing policy allows it elsewhere.
  - No parallel parking lines on a road side where parking is banned; they come back when the ban is lifted.
  - **Automatic or manual** per junction, in the marking editor. Junctions that already had hand-drawn markings start as manual, so nothing appears on top of your work; your own lines always win over an automatic item in the same place.
  - Painted lane arrows follow lane arrows and lane connectors by themselves (the game picks them from the lanes TLM builds), except for lanes that only merge into a turn.
- Segment-splitting thresholds for the editor (options).

### Compatibility and safety

- Refuses to run next to the original Town Road Lane and says so.
- **Other mods**:
  - If another mod has already switched off a game system the mod replaces, the mod leaves that job to it: the tools that depend on it are off for the session (for the lane-marking system, the whole mod), with a message.
  - Once the first city has loaded it checks again. A replaced game system that another mod switched back on makes the mod stop its own copy, so the two never run together; a system of another mod that looks like a second replacement is reported.
  - A short list of known mods by name: Traffic (lane tools off for the session), Traffic Lights Enhancement (a warning only). The names are not yet confirmed against those mods.
  - Each message is shown once per session.
- Junctions without lane connectors, lane arrows or priority signs are built exactly as the game builds them; roads without a speed limit of yours keep the game's speed.
- **Stale route guard**: protects against a crash in the game's own vehicle code, where a car is handed a route that starts on a lane which has since been rebuilt. Rebuilding junction lanes, which the lane tools do, makes that more likely. Each time it steps in, a line goes to the mod's log.
- Hidden setting `UseVanillaLaneSystem` hands lane building back to the game (switches Lane Connectors, Lane Arrows, Priority Signs and Speed Limits off) if a game patch breaks it.
- Hidden setting `UseVanillaLanesModifiedSystem` does the same for the system that feeds lanes to route planning (switches Vehicle Restrictions off).

---

## Planned

### Lane tools

- **Lane Connectors, remaining** (3.2): track lanes (tram, train, metro) as a second mode; underground view; a notice in the game when connectors are dropped because a road changed; emergency vehicles on a call may ignore connectors.
- **Lane Arrows, remaining** (3.3): a lane that only merges into its turn (two turning lanes into a one-lane road) gets no painted arrow for it, and neither does an added U-turn; the game treats its own merges the same way.
- **Priority Signs, remaining** (3.4): undo a road's signs by repeating the shortcut; high-priority-road and roundabout shortcuts in the Priority Signs tool itself (the rules exist in Adjust Roads).

### Junction Restrictions, remaining (3.5)

- Export and import do not carry a "not here" set against a policy yet.
- **Entering a blocked junction**: not possible for now. The game makes every vehicle wait for room beyond a junction, and that check sits inside its vehicle driving code, which the mod would have to replace as a whole (3.5).

### Traffic lights

- Signals at train and metro junctions: not offered. The game has none there and its road tool refuses them; forcing them would give trains invisible red lights (3.6).
- "Reset all traffic rules" does not reach a remembered "no lights" on a junction that carries nothing else.
- **Timed Traffic Lights, remaining** (3.8): separate lights for reserved lanes (bus, tram); TM:PE's other switch conditions and a sensitivity slider per step; automatic pedestrian lights that follow the vehicles; joining two groups into one; a timed junction protected from Toggle Traffic Lights and "remove all traffic lights" (today removing the lights removes the program); a program pasted while running starts running.

### Segment tools

- **Vehicle Restrictions, remaining** (3.10): three things turned out not to be possible with the game as it is. A single lane among several cannot be restricted: the game's lane-changing code treats the lanes of one direction as one range and a car may change to any lane of it, so a lane split out of the middle would be crossed through its traffic; only an outermost lane could be split off, which is not the feature. A "discouraged" level: none of the game's penalties matches one of the six vehicle kinds. Passenger or cargo trains per track: the route planner cannot tell the two apart on a track.
- **Parking Restrictions, remaining** (3.11): the game has no "no parking" sign post to put up.

### Routes and bulk tools, remaining (3.12)

- Dragging the route's ends and pinning it to a road; renaming the street from the window.
- High-priority road: far-side turns from side roads onto the route, and the same on one-way pairs; side roads that may not enter a blocked main road (not possible, see Junction Restrictions).
- Roundabouts: dedicated exit lanes, parking bans on the branches, half-open rings (semi-roundabouts), and roundabout rules where a high-priority route meets a ring.

### City-wide

- **Policies** (3.14), remaining: high-priority roads and roundabouts, each with the feature it steers.
- **Toggle Despawn**, with a per-vehicle despawn button (3.13).
- Maintenance: reset stuck vehicles, despawn by category (3.13, 3.16).
- With Lane Connectors switched off, the Lane Arrows tool should stop treating lanes with stored connectors as locked.
- Export and import: pick the file, and carry rules to a city with another name.
- Highway lane rules and "heavy vehicles prefer outer lanes" (3.17): not possible. Which lane a vehicle drives in, and how it changes lane, is decided inside the game's vehicle code, which knows nothing of a vehicle's size and which the mod does not replace. The game already has its own highway merging rules at junctions.
- Gameplay options still worth having in CS2, to be decided: reckless drivers, individual driving styles, stronger road-condition effects (3.15).
- Info view additions for parking and transit access, low priority (3.18).

### Interface

- Hotkey for the tool box itself; tool tooltips that show the current key binding (3.1).
- Lock the tool box position; UI scale; window opacity (3.1).
- First-use tutorial text per tool, with an off switch (3.1).
- Underground view toggle in the other tools (3.0); Speed Limits has it.
- One persistent-overlay switch per tool; a developer overlay with entity ids (3.16).
- Confirm the names of other traffic mods (Traffic, Traffic Lights Enhancement, TrafficToolEssentials) for the warning list (2.6).
- Defaults applied to every new city (3.16).

### Markings

- **Crosswalk styles**: zebra, double zebra, ladder, parallel lines, solid, chess board (5.3).
- More line styles: zig zag, asymmetric double dashed. The game has no mesh for them, and new meshes are not possible (5.2).
- Text and symbols on the road: speed numbers, bus, bike, arrows, using the game's own arrow and lane-text decals (5.3). Researched: they are objects the game places on roads, a path that needs testing in the game.
- Props, trees or bollards placed along a line (5.3). Researched as above.
- Dragging a dot with Ctrl (the wheel and the number field exist).
- Raised, kerbed islands: not possible without a new mesh (fills are flat decals; the game's raised medians are road pieces) (5.3).
- Fills that follow the game's own lines (best done along the junction's lanes), and survive Move It (5.3).
- Templates, whole-junction presets, copy and paste, export and import, delete all (5.3).

### Markings that follow traffic rules (6)

- Painted arrows for lanes that only merge into their turn (two turning lanes into a one-lane road) and for added U-turns: the game shows none for its own merges either (6).
- Speed limit numbers painted on request (needs text on the road).

### Network editing

- **Add node**: add a node to an existing segment.
- **Remove node**: remove a node and join its segments.
- **Union nodes**: merge two nodes into one.
- **Split node**: select segments and split them off to a new node.
- **Intersect segments**: make a node where two segments cross.
- **Unlock segment**: unlock a building's segments so they can be changed, or lock segments so they cannot be deleted.
- **Invert segment**: flip a non-symmetrical segment.
- **Arrange in a line**: move nodes so they line up in one smooth line.
- **Arrange in a circle**: move nodes so they line up in a circle.
- **Slope nodes**: change the height of nodes so the slope between them is the same throughout.
- **Create loop**: connect two segments with an even loop (straight, curve, straight).
- **Create connection**: connect any two segments with even curves (curve, straight, curve).
- **Parallel**: create a parallel network beside the selected one.
- **Create curve**: make a smooth curve between two segments.

### Node and segment shape

- Change a node's type and shape.
- Make an intersection sloped.
- Change a segment end's offset, shift, rotation, twist, slope and stretch.
- Align roads with each other.

### Road dressing in the Adjust Roads panel

Click any segment or route and override, without creating a new road asset:

- Streetlight model, side (left, right, both, median, none) and exact spacing in metres.
- Bridge pillar swapper, plus nudging or deleting single pillars by hand.
- Guardrail, sound barrier or fence per side.
- Hide overhead tram and train catenary wires.

### Roundabout Builder

- Click any junction and drag a radius from 12 m to 80 m.
- One click then builds real multi-lane circular road segments, wires turbo-spiral lane connectors, sets yield signs on the entries, bans the inner crosswalks, and paints the brick or chevron centre truck apron.

### Highways

- **Upstream exit commitment / merge lookahead**: a car that needs an exit merges into the exit lane one to three nodes early, instead of waiting until the node where the exit diverges.
- **Auto-populated highway gantries**: click a highway segment before a junction to drop an overhead gantry across the carriageway. Its directional sign panels and downward lane arrows are generated from the live road names and lane connectors, in the sign style and colours of the map's theme (North American or European).