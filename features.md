# Traffic, Lanes & Markings — Features

Everything TLM does today, in detail, and what is planned. The [README](README.md) has the short version.

## Implemented

### Tool box and interface

- One button in the game's top-left row opens the tool box: a floating window with a button per tool. Drag it by the title bar, resize it by the corner; its place and size are remembered.
- A lock button next to the `?` in the title bar keeps the tool box where it is: it cannot be moved or resized, and the resize corner is hidden, until you unlock it. The lock is remembered between sessions.
- Hints panel under the tool buttons: what the mouse and keys do in the active tool's current step, plus a short message when a click is refused. The `?` in the title bar hides it.
- A rebindable hotkey per tool, and an "activate" button per tool in the options page for when another mod takes the key. `Ctrl+Shift+B` opens and closes the tool box itself, like the button; that key can be changed in the options too.
- Hover and selection rings on junctions; icons on the map that shrink with distance and disappear far from the camera.
- Overlay opacity setting for the map icons.
- Icon size setting for the map icons, from 50 to 150 percent. Bigger icons are easier to click, smaller ones cover less of the road. The clickable area grows and shrinks with the icon, rows of icons spread out or close up with it, and the change shows at once.
- Persistent overlays (options, off by default): keep a tool's changes visible whenever the tool box is open. Available for Junction Restrictions, Lane Connectors, Priority Signs, Speed Limits, Parking Restrictions, Vehicle Restrictions, and manual and timed traffic lights.
- Right-click steps back or closes a tool without reacting to a camera drag; `Esc` does the same.

### Traffic

- Toggle Traffic Lights (`Ctrl+Shift+T`)
  - Click a junction to add or remove its traffic lights. Adding lights also clears an all-way stop.
  - Icons on nearby junctions: lights, no lights, locked.
  - Level crossings keep their signals and roundabouts have none; a click on either is refused with a message.
  - Works the same way as the game's own traffic light option on the road tools.
  - The tool also remembers its choice on the junction. Lights you removed stay away when a road there is upgraded later; lights you added are left alone by the "automatically add traffic lights" policy. Junctions toggled with an earlier version behave as before.
  - Junctions of tram tracks alone can be toggled too. Train and metro junctions cannot yet (planned).
  - Removing a junction's lights also removes its manual setting or timed program.
- Manual Traffic Lights (`Ctrl+Shift+N`)
  - Click a junction with traffic lights: it comes under your control with the lights it shows at that moment.
  - Every road shows a light for each way through the junction that exists there (left, ahead, right, U-turn) and one for its pedestrian crossing. Click a light to switch it between red and green.
  - A light that goes from green to red shows amber and then all-red first, exactly as the game changes its own lights.
  - The junction stays as you set it when the tool closes, and is saved with the city. The AUTO icon in its middle, or `Delete`, gives it back to the game.
  - Not on moveable bridges, nor on a junction with a timed program. Not on level crossings yet (planned).
- Timed Traffic Lights (`Ctrl+Shift+G`)
  - Click a junction with traffic lights; a window opens with its program.
  - Presets fill in a program in one click: *Opposite roads* (opposite roads go ahead together with the turn to the kerb side, then their turns across the road get a protected step), *One road at a time* (split phasing), or an empty two-step program. *Add pedestrian step* adds a step where every crossing is green and all vehicles wait (scramble), to either.
  - Steps: add, remove, move up and down, rename; each has a minimum and a maximum time in seconds. The step chosen in the window is shown on the junction, and its lights are switched by clicking them on the map.
  - Start and Stop; Test runs the program only while the junction is selected; Skip ends the current step now. Between steps the game's own amber and all-red phases run.
  - While a program runs or is in Test, the window follows it: the step that is on now is marked, and the map shows its lights. Click a step to stop following and edit it; Follow goes back to the running step. Following is on again every time you press Start or Test.
  - Removing a step, or the whole program with its button, takes two clicks: after the first, a red line tells you to click again, and nothing is removed if you wait more than a few seconds. A program keeps at least one step and can have up to 16. Removing the step that is on changes over to the next one the normal way: amber, all red, then green.
  - Adaptive timing: after its minimum a step ends as soon as more vehicles wait on red than flow on green (counted on the last 60 m of each road into the junction, and inside it), and never later than its maximum. The window shows both numbers. A step with the same minimum and maximum always runs its full time.
  - Times are game time: the program keeps pace with traffic at every game speed and stands still while the game is paused.
  - Groups: *Add junctions*, then click other junctions with lights; they switch together on one timeline. A junction without a program joins with every light red; one with a timed program needs as many steps. Steps added, removed or moved are changed at every junction of the group; the lights are each junction's own. *Leave group* keeps the junction's program, stopped. When the leading junction loses its lights or is bulldozed, the next one leads.
  - Copy, Paste, Rotate: copy a program and paste it on a junction with as many roads, road by road clockwise; the rotate buttons move every road's lights to the next road round.
  - `Delete` or *Remove* takes the program away, after a second press of either. Removing the junction's lights does the same. A road removed from the junction drops its lights; a road added is red in every step until you set it.
  - Markers on junctions under manual control (amber) and with a program (blue stopped, green running), also as a persistent overlay (options, Overlays).
  - Saved with the city. A program stays when other rules are changed at the junction and when its roads are upgraded.
  - Feature switch in City settings: off, every junction runs the game's own cycle; programs and manual settings are kept.
  - The signal posts at the junction follow the program, but each road has one vehicle light: a road with a green turn and a red ahead shows green on its post.
- Remove all traffic lights (options, Maintenance): one button with a confirmation; level crossings keep their signals.
- Junction Restrictions (`Ctrl+Shift+J`)
  - Select a junction; a row of icons appears across every road entering it, one per rule that applies there.
  - Pedestrian crossing per approach: remove the one the game built, or add one where it built none.
  - U-turn per approach: ban the one the game built, or allow one where it built none. Offered on two-way roads.
  - Lane change while going straight on: lets traffic move one lane sideways inside the junction. Off unless you switch it on.
  - Turn on red: at junctions with traffic lights, turning traffic may go on red when the way is clear. Near side (right, in right-hand traffic) on any approach with a road that side; far side only from a one-way road into a one-way road.
  - Icon rims show the state: grey = the game's own, red = banned by you, green = allowed by you.
  - With a city policy set (see City settings), grey means "the policy decides" and is drawn lit where the policy switches the rule on. A click on an untouched rule stores the opposite for that road, so you can ban it here under an "on" policy and allow it here under an "off" one; a second click takes your change back.
  - `Delete` resets the selected junction. What you changed stays marked on other junctions.
- Lane Connectors (`Ctrl+Shift+C`)
  - Select a junction, click an incoming lane, then click the outgoing lanes it may lead to.
  - A lane with connectors leads only where they go; a lane without keeps the game's connections.
  - Every existing connection is drawn: yours in the lane's colour, the game's thin and grey.
  - Red marks a lane nothing leads into or out of, and a connector that could not be built.
  - Stay In Lane (`Ctrl+S`): every lane straight ahead only; press again to cycle both directions, one, the other, none. Junctions of up to four roads.
  - `Delete` removes the junction's connectors.
  - Works on junctions, bends and points where the road changes. Not on roundabouts. Car lanes only for now; tram, train and metro tracks are planned.
  - Saved with the city. Connectors of a road that is bulldozed or changes its lanes are dropped.
- Lane Arrows (`Ctrl+Shift+A`)
  - Select a junction; each incoming lane shows a button for every direction a road leaves in: left, ahead, right.
  - Click a button to allow or ban that direction for the lane. A lane keeps at least one direction.
  - Button colours: blue = set by you, pale = the game's, hollow = off, orange rim = the lane has lane connectors (those decide, and the lane is locked here).
  - A direction no lane allows is closed to that approach. A U-turn needs the arrow on its side and is never added.
  - `Delete` removes the junction's arrows.
  - Arrows are kept when another road of the junction changes; they are dropped only when the lane's own road is bulldozed or changes its lanes.
  - Where your arrows leave no lane turning left (or right) although a road leaves that way, the game puts up its own "no left turn" ("no right turn") sign at that approach. Existing junctions get it the next time something changes there.
- Dedicated turning lanes (in Lane Arrows)
  - `Ctrl+D` gives every approach of the selected junction separate lanes for turning and for going straight on; `Alt`+click a lane's button does one approach.
  - Press again for the next layout; after the last, back to the game's arrows.
  - As a city policy, for every junction at once (see City settings).
- Priority Signs (`Ctrl+Shift+P`)
  - Select a junction; an icon appears on every road entering it.
  - Click an icon to cycle: no sign, priority, yield, stop.
  - A yield or stop sign gives the roads still without a sign the priority sign.
  - Grey icons show the game's own rule where you have set nothing (none, yield or stop); coloured icons are your signs.
  - The game puts up the matching sign posts and stop lines itself.
  - `Delete` removes the junction's signs. Your signs stay marked on other junctions.
  - Not on junctions with traffic lights or level crossings (signals decide there), nor on roundabouts. Adding traffic lights to a junction removes its signs.
  - Along a road. `Shift`+click a sign icon: that road gets priority and every side road yields, at each junction along the street the road belongs to (the street as the game names it). `Shift`+`Ctrl`+click: stop signs on the side roads. Rings show the junctions while `Shift` is held. Junctions with traffic lights are skipped, and so are the two ends of the street.
  - In a North American city the icons show the yield sign as it looks there (red triangle, white centre) and priority as a through-road pictogram, since there is no priority diamond. Icons only; the sign posts are the game's.
- Speed Limits (`Ctrl+Shift+L`)
  - A small window opens with the tool: pick a speed, then click a road, a track or its icon on the map to set that limit. The window can be dragged, and remembers where you left it.
  - Every road and track near the camera shows its speed: grey = the road's own, red = set by you.
  - Road or lane: the Road / Lane buttons choose whether a click sets every lane or one lane. Hold `Ctrl` to switch for a moment. In lane mode the road under the cursor shows one icon per lane; click the lane itself or its icon.
  - Shift+click applies to the whole stretch between two junctions. Rings show the stretch while `Shift` is held.
  - Shift+Alt+click applies to the whole named street, the street as the game names it, in road and lane mode. Rings show it while the keys are held.
  - Road type, the third mode button: click a road to make that speed the city's default for every road of its type that has no limit of its own. Road's own in this mode removes the default again. Green icons show the roads that follow a type default; the roads change over the next few seconds. Saved with the city, and it survives a change of your mod list.
  - No limit: vehicles run at their own top speed (meant for high-speed rail).
  - Road's own removes your limit.
  - km/h or mph, switched in the window or in the options. Speeds on offer: 10–140 km/h in tens, 5–90 mph in fives.
  - The numbers are the ones on the game's speed signs: a road shown as 40 gets the 40 sign.
  - The icons and the window take the look of the city's signs: round in a European city, upright in a North American one, whatever the unit. In a North American city with mph the speeds on offer are the numbers on its sign posts (25, 30, 35, 45, 55, 65, 70, which stand for the game's 30, 40, 50, 60, 80, 100, 120 signs) plus 40, 50 and 60 as plain conversions, so what you pick is what the sign post shows. Elsewhere mph is a plain conversion.
  - Keys: `=` and `-` step the speed, `/` picks no limit, `Delete` picks the road's own speed.
  - Works on roads and on train, tram and metro tracks. A tram track inside a road follows the road.
  - Underground: the game's elevation keys (Page Down / Page Up by default) or the Underground button in the window switch to the underground view; the icons and clicks then reach tunnels and metro tracks instead of the surface.
  - Vehicles already on their way over a road whose limit you changed are sent for a new route from where they are.
  - The game does the rest from the limit: its speed signs where the speed changes, route planning (slower roads are less attractive), and district speed policies on top.
  - Saved with the city. A limit survives the road being cut by a new junction and being upgraded to another road type; limits on single lanes are dropped when an upgrade changes the lanes.
- Parking Restrictions (`Ctrl+Shift+K`)
  - Every road side with roadside parking near the camera shows an icon. Click the icon, or that side of the road, to ban parking there; click again to allow it.
  - Shift+click does that side along the whole stretch between two junctions. Rings show the stretch while `Shift` is held.
  - Applies at once: cars parked there move to the nearest free space (or are put away until their owner needs them, when there is none in reach); drivers already heading there look elsewhere; nobody is routed there to park.
  - Taxis and other vehicles can still stop at the kerb to let people in and out.
  - Roads without roadside parking have no icons. The persistent overlay shows only the bans.
  - Saved with the city. A ban survives the road being cut by a new junction.
  - Keeps working when the lane tools are switched off with the emergency setting (see Compatibility and safety).
- Vehicle Restrictions (`Ctrl+Shift+V`)
  - Point at a road: it shows a row of six vehicle icons for each direction. Click an icon to ban that kind of vehicle there; click again to allow it.
  - The kinds: cars (with motorbikes), taxis, buses, trucks (delivery and work vehicles), services (road maintenance, garbage, post, hearses), emergency (ambulance, fire, police).
  - A row covers the lanes of one direction that lie side by side and are alike. A bus lane, or any lane of another type, has its own row.
  - Shift+click does the same along the whole stretch between two junctions.
  - A ban is absolute, not a penalty: a banned vehicle is never routed over those lanes, so it cannot reach buildings that are only on that road either. A softer "discouraged" setting is planned.
  - Vehicles already on their way over lanes you just restricted are sent for a new route from where they are; vehicles elsewhere keep theirs.
  - Bicycles are not affected yet (planned).
  - A red marker shows every road with restrictions; the persistent overlay shows the markers.
  - Saved with the city. Survives the road being cut by a new junction; dropped when an upgrade changes the road's lanes.
- Adjust Roads (`Ctrl+Shift+R`)
  - Click a road: the stretch between its two nearest junctions becomes the route (it also ends where the road type changes). `Shift`+click: the whole street, as the game names it.
  - Click a road at either end of the route to add its stretch there; click the first or last stretch to take it off again. The route is drawn along the roads, its ends get a dot and its junctions a ring; what a click would do is shown under the cursor (green add, red take off, white new route, orange not possible).
  - A window lists the route (street name, length, roads, junctions) and one button per bundle. A bundle's button is lit while everything it sets is in place on the route; a click then removes it again, giving those rules back to the game, also where you had set the same rule by hand.
  - Side roads yield / Side roads stop (priority route): priority on the route, yield or stop signs on every side road, at each junction along it.
  - High-priority road: side roads yield; no pedestrian crossings over the route (those over side roads stay); no lane changing inside the junctions for traffic on the route; on divided roads, no turns from the route across the other carriageway into a side road.
  - Roundabout rules, only for a closed ring of one-way roads all running the same way round: entering roads yield, ring lanes that only go on round the ring stay in lane through each junction (lanes that also lead out keep the game's connections, so every exit stays reachable), no crossings over the ring, no parking on the ring.
  - Speed limit for such a ring, from its radius, shown on the button before it is applied, rounded down to a speed the Speed Limits tool offers; only offered when it is slower than the ring's roads already are.
  - Clear the route removes every TLM rule on the route's roads and at the junctions along it; Clear traffic lights gives their traffic lights back to the game (manual settings and timed programs go). Both ask for a second click.
  - Junctions with traffic lights, level crossings and roundabouts the game built are left out of the signs and the high-priority road. Parts whose tool is switched off for the city are left out. The window says what was changed and what was skipped, and why.
  - The route itself is not saved; the rules it applied are.

### City settings

- A button at the end of the tool box (only while a city is loaded) opens the City settings window: three tabs, dragged by its title bar. What is set here belongs to the city and is saved with it; a city saved before this existed loads with everything on.
- Policies tab: city-wide rules that the tools override per junction or road. A change takes a few seconds to spread over a large city, and switching a policy back leaves nothing behind.
  - Automatically add traffic lights (on): off means junctions the game would give lights are built without them, and existing ones lose the lights nobody chose. Lights added with the tool stay; level crossings and moveable bridges keep their signals. A road-tool preview can still show lights that the built junction will not have.
  - Priority signs count at traffic lights (off): lets Priority Signs work on junctions with lights, and adding lights no longer removes the signs. The lights still decide who may go; the signs decide who gives way between movements that have green together, such as a turn across oncoming traffic. Nobody halts at a stop sign there.
  - Dedicated turning lanes (off): every road entering a junction gets the first turning-lane layout, where it has at least two lanes and two directions. Your own lane arrows and lane connectors win. Not on highways.
  - U-turns at junctions: as built / never / always (wherever the road is two-way and its median allows it). Dead ends keep their turnaround.
  - Lane changing while going straight on (off).
  - Turn on red (off), and Turn on red, across the road (off; only from a one-way road into a one-way road).
  - The junction policies apply at real junctions, not where a road only bends or changes type. The last four belong to Junction Restrictions and rest while that tool is switched off.
  - Private cars and trucks may not use bus lanes (off, under "On roads"): the game only discourages private traffic from bus lanes; with the policy on, cars, delivery and work vehicles never use them. Taxis, buses, service and emergency vehicles keep their access. Takes effect over a few seconds; vehicles already on their way finish their trip. Belongs to Vehicle Restrictions and rests while that tool is switched off.
- Features tab: one switch each for Junction Restrictions, Lane Connectors, Priority Signs, Speed Limits, Parking Restrictions, Vehicle Restrictions and Timed Traffic Lights, which also covers Manual Traffic Lights.
  - Off: the tool leaves the tool box, its hotkey does nothing, its persistent overlay is hidden, and the game behaves as if its rules were not there. Nothing is deleted.
  - On again: the rules apply as before. Either way the change is immediate.
  - Pedestrian crossings changed with Junction Restrictions stay when that tool is switched off: they are part of the road, like crossings changed with the game's own road tools.
  - Toggle Traffic Lights, Lane Arrows and Road markings have no switch.
- Maintenance tab: each button asks for a second click to confirm, and a line reports what was done.
  - Clear traffic: removes every vehicle on the move, including trains, trams, metros, ships and aircraft. Parked vehicles stay; traffic comes back by itself.
  - Remove parked vehicles: citizens' parked cars and bicycles. Owners get a new one when they next need it; service vehicles in their buildings stay.
  - Reset all traffic rules: removes every lane connector, lane arrow, priority sign, junction restriction, speed limit, parking ban and vehicle restriction, and gives crossings and traffic lights back to the game, including those changed with the game's own road tools. Takes a few seconds in a large city.
  - Reset all markings: everything made with the marking editor, on junctions and on roads, city-wide: lines, fills, moved dots, hidden or repainted game lines and the hide switches.
  - Export and Import of the traffic rules to a text file per city name in `ModsData/TrafficLanesMarkings/TrafficRules` under the game's user data folder. Import finds each junction and road by position and road type, applies what matches, skips the rest and reports both counts; rules already in the city stay.
  - Export markings and Import markings: the same for the marking editor's work, to a text file per city name in `ModsData/TrafficLanesMarkings/Markings`. Import puts the markings back on every junction and road it finds, the same way round. One that already has markings of yours, a junction that has a different number of roads now, or one where nothing of its markings fits any more, is left alone and counted as skipped.

### Markings

- Marking editor (`Ctrl+M`): click a junction and draw.
  - Lines between anchor dots: solid, dashed (short, normal, long), double solid, the vanilla yellow set (solid, dashed, double, solid + dashed), G87 white and yellow, curb line. Adjustable curvature.
  - More line styles: thick solid, G87 blue (solid and dashed), the game's own stop line and shark teeth (give way). Draw one between two dots across an approach for a stop or give-way line.
  - Colour, width and dash come as a choice among these prepared styles for now; setting them per line is planned.
  - Lines split where they cross; each part has its own style and can be hidden.
  - Anchor dots on every lane boundary, on the carriageway edge, and in a second row 8 m before the junction.
  - Move a dot sideways: Ctrl + mouse wheel on a dot (Shift for bigger steps), or the number field for the dot you picked as a line's start. Lines and fills on it follow; saved with the city.
  - Area fills over a polygon you outline: junction box, white or yellow hatching, green bike lane, red bus lane, concrete, grass, sand, pavement, tiles, asphalt patch.
  - Stripes, grid and chevron fills, painted with any line style, at an angle (against the area's longest edge) and spacing you set in the area's row.
  - Hide the game's markings per junction; reset a junction.
  - Hide the crosswalk paint across one road of a junction while people still cross there: the eye button per road under "Roads at this junction"; hovering a row shows the road on the map. It also works on a crosswalk split by a median. Switch it off, or use Reset all markings, before you remove the mod: otherwise the stripes stay hidden until that road is rebuilt.
  - Pin favourite styles to the top of the style lists.
  - Keys: `Y` next line style, `A` area mode, `U` next fill.
- Markings along a road: in the marking editor, click a road instead of a junction. From a selected junction, click a road further out to switch to it.
  - The panel lists every line the game paints along the road. Leave each as the game paints it, hide it, or repaint it in any line style. Hovering a row shows the line on the map.
  - One switch hides all of the game's markings on the road.
  - Anchor dots every 8 m down the road, on every lane line and both kerbs. Draw lines and fills between them as at a junction. A line along the road follows its bend; a line across it is straight.
  - Hold `Shift` while making a change to repeat it along the stretch to the next junctions: a hidden or repainted line, the whole-road switch, a line you drew, a fill you closed. Roads in the stretch whose lanes do not match are skipped, and the panel says how many roads were changed and how many skipped.
  - Markings stay with the road when a new junction cuts it.
  - Reset a road in one click.
- Copy and paste (in the marking editor, on a junction or a road)
  - Copy (`Ctrl+C`) takes the selected junction's or road's lines, fills and moved dots and its vanilla markings switch. From a junction also each road's crosswalk paint switch; from a road also how each of the game's lines is drawn.
  - Paste (`Ctrl+V`) puts them on another junction or road: road by road clockwise and dot by dot across each road. Anything with no matching dot is skipped, and the panel says what was pasted and what was skipped.
  - The paste lands the way round that fits the most lines and fills. The rotate buttons (Flip on a road) turn it to the next way round that fits, until you change the junction or road by hand.
  - A junction or road that already has markings asks for a second press before they are replaced. One that none of the copy fits is left as it is.
  - On a road of a different length, markings keep their distance from the nearer end of the road; on a shorter road the middle of the copy is left out. When both ways round fit equally, the copy keeps the direction it had on the map.
  - A road's copy that only changes how the game's lines are drawn lands the way round that matches the most of the road's lines. If none match, either way round, nothing is pasted and the road keeps its markings.
  - A junction's copy goes on junctions, a road's copy on roads. The copy is kept until you close the game; both keys can be changed in the options.
- Presets
  - Type a name and press Save as preset: the selected junction's or road's markings are kept under that name. The panel lists junction presets for a junction and road presets for a road.
  - Click a preset to paste it, with everything Paste does: best fit, second press, rotate or flip afterwards.
  - Rename and delete from the preset's row; delete asks for a second click, and so does saving over an existing name.
  - Presets are shared by all your cities. Each is a small text file in `ModsData/TrafficLanesMarkings/MarkingPresets` under the game's user data folder, so you can back them up or pass them on.
- Templates
  - Save a line's style and curvature, or a fill's settings (fill style and kind, and for stripes, grid and chevrons the line style, angle and spacing), under a name.
  - Click a template to draw the next lines or fills with it. Templates are also at the top of every line's and fill's style list, to set one you have already drawn.
  - Rename and delete; delete asks for a second click. Lines and fills made with a template stay as they are.
  - Templates are shared by all your cities, in `ModsData/TrafficLanesMarkings/MarkingTemplates.txt` under the game's user data folder.
- Automatic markings (options; changes apply after a restart)
  - Kerb-side edge line on city roads with 3 m lanes, with a choice of style.
  - Yellow left edge line on one-way and divided roads in North American-theme cities.
  - Parallel parking lines with end ticks, each with a choice of style.
- Markings from traffic rules (option "Paint markings from traffic rules", on; applies at once)
  - A stop line across a lane that has to stop (stop sign, traffic lights), shark teeth across one that has to give way, where the game paints none itself. The game already paints these in most places; TLM fills the gaps.
  - A solid line from the second row of dots to the junction between incoming lanes that may not change lane inside it, where the city's lane-changing policy allows it elsewhere.
  - No parallel parking lines on a road side where parking is banned; they come back when the ban is lifted.
  - Automatic or manual per junction, in the marking editor. Junctions that already had hand-drawn markings start as manual, so nothing appears on top of your work; your own lines always win over an automatic item in the same place.
  - Painted lane arrows follow lane arrows and lane connectors by themselves, except for lanes that only merge into a turn.
- Line splitting (options): how short a split part of a line may be, how close to an anchor dot a crossing may split a line, and how shallow a crossing still counts. For junctions where crossing lines leave too many or too few parts.

### Compatibility and safety

- Refuses to run next to the original Town Road Lane and says so.
- Other mods:
  - If another mod already replaces the same part of the game as TLM, TLM leaves that job to it: the tools that depend on it are off for the session (for road markings, the whole mod), with a message.
  - Once the first city has loaded it checks again, so two mods never do the same job at once. Anything that looks like a second replacement is reported.
  - Next to Traffic, TLM runs as a markings mod. Only one mod can build the game's lanes, so TLM leaves that to Traffic for the session and says so at startup.
    - Still works: the marking editor and every marking feature, Toggle, Manual and Timed Traffic Lights, Parking Restrictions, Vehicle Restrictions, pedestrian crossings in Junction Restrictions, Adjust Roads for the parts whose tools are on, City settings, and the crash guard.
    - Off: Lane Connectors, Lane Arrows, Priority Signs and Speed Limits; the U-turn, lane changing and turn on red rules of Junction Restrictions; and the city policies for turning lanes, U-turns, lane changing and turn on red.
  - Next to Traffic Lights Enhancement, markings and the lane tools work, with a message at startup. For traffic lights use one of the two mods: Manual and Timed Traffic Lights are untested with it, and turn on red may have no effect. To leave the lights to it, switch Timed Traffic Lights off in City settings, Features.
  - Each message is shown once per session.
- Junctions without lane connectors, lane arrows or priority signs are built exactly as the game builds them; roads without a speed limit of yours keep the game's speed.
- Crash guard: protects against a crash in the base game, where a vehicle is given a route that starts on a lane which has since changed. It can hit any city; changing junction rules makes it more likely. The guard runs whenever TLM runs, also when lane building is left to the game or to another mod such as Traffic, and on the loading screen of a new city. Each time it steps in, a line goes to the mod's log.
- Emergency settings, for when a game patch breaks lane building. Both are set in the mod's settings file, `TrafficLanesMarkings.coc`, and need a restart:
  - `"UseVanillaLaneSystem": true` hands lane building back to the game. Lane Connectors, Lane Arrows, Priority Signs and Speed Limits are off until you set it back.
  - `"UseVanillaLanesModifiedSystem": true` does the same for Vehicle Restrictions.

## Planned

Roughly in the order it will be worked on. The aim is one mod for what took a handful of separate mods in the first game; each group names the mod its features are known from.

1. **Crosswalk styles** (Intersection Marking Tool)
   - Zebra, double zebra, ladder, parallel lines, solid, chess board.
2. **Highway driving, part one** (Traffic Manager: President Edition)
   - Less lane swapping on highways.
   - Vehicles move over for their exit a few junctions early.
   - Highway lane rules.
3. **Middle turn lanes**
   - A centre lane shared by both directions for turning.
4. **Underground view in every tool** (Traffic Manager: President Edition)
   - Tunnels and metro in every tool, as Speed Limits has today.
5. **Lane Connectors for tracks** (Traffic Manager: President Edition)
   - Tram, train and metro tracks.
6. **Traffic lights** (Traffic Manager: President Edition)
   - Pedestrian lights that follow the vehicle lights by themselves.
   - Separate signals for bus and tram lanes.
   - More ways for a step to end early, with a sensitivity setting.
   - Merging junction groups, and protecting timed junctions from losing their lights by accident.
   - Manual and timed lights on level crossings.
   - A separate light per turn on the signal posts.
7. **City tools** (Traffic Manager: President Edition)
   - Toggle Despawn, despawn by vehicle type, reset stuck vehicles.
   - A notice when rules are dropped because a road changed.
   - Export and import to a file you choose, and into another city.
   - Defaults applied to every new city.
8. **Roundabout Builder** (Roundabout Builder)
   - Click any junction and drag a radius from 12 m to 80 m.
   - One click builds a real multi-lane roundabout and joins the roads to it.
   - It comes finished: lane connectors that carry each lane round to its exit, yield signs on the entries, no crossings over the ring, and a painted brick or chevron centre apron.
9. **Routes and roundabouts**
   - Roundabouts: dedicated exit lanes, parking bans on the roads leading in, half-open rings, and roundabout rules where a high-priority route meets a ring.
   - Adjust Roads: drag the ends of the route, pin it to a road, rename the street from the window.
   - City-wide policies for high-priority roads and roundabouts.
10. **Marking editor, round two** (Intersection Marking Tool)
    - Drag anchor dots with the mouse; fills that survive Move It.
    - Painted arrows for merging lanes and added U-turns.
    - More line styles, and colour and width per line.
    - Text and symbols on the road: speed numbers, BUS, bicycle, arrows.
    - Props, trees or bollards placed along a line or a road.
    - Raised, kerbed islands.
    - Automatic marking options that apply without a restart.
11. **Network editing: nodes and connections** (Network Multitool)
    - Add a node, remove a node, intersect two roads that cross.
    - Parallel roads.
    - Curves, loops and connections between roads.
12. **Network editing: arranging** (Network Multitool)
    - Even out the slope across nodes; arrange nodes in a line or in a circle.
    - Join two nodes into one; split a node.
    - Flip a road's direction, including asymmetric roads.
    - Unlock roads, including those that belong to buildings.
13. **Junction shaping** (Node Controller)
    - Change a node's type and shape.
    - Per road end: offset, shift, rotation, twist, slope and stretch.
    - Sloped junctions; aligning roads with each other.
14. **Driving behaviour, part two** (Traffic Manager: President Edition)
    - Heavy vehicles prefer the outer lanes.
    - Emergency vehicles on a call ignore lane connectors.
    - Reckless drivers, individual driving styles, stronger effects of road condition.
    - Vehicle Restrictions: a "discouraged" setting between allowed and banned, and restrictions for bicycles.
15. **Road dressing**, on any road or route, without a new road asset (Network Skins)
    - Streetlight model, side (left, right, both, median, none) and exact spacing in metres.
    - Bridge pillars: swap the model, nudge or delete single pillars.
    - Guardrail, sound barrier or fence per side.
    - Hide overhead tram and train wires.
16. **First-run help and interface** (Traffic Manager: President Edition)
    - A short guide the first time you open each tool, with an off switch.
    - Tooltips and hints that show your own key bindings.
    - Interface scale; window transparency.
    - A persistent-overlay switch for every tool.
17. **Later**
    - Info views for parking and transit access.
    - Signals at train and metro junctions.
    - Overhead sign gantries filled in from your road names and lanes.
