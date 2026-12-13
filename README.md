# Traffic, Lanes & Markings (TLM)

Did you enjoy taping together 30 fragile micro mods just to get your cims to drive in a straight line? Did you love it when "LittleTimmy's Stop Sign Mod" conflicted with "xX_TrafficLight_Xx" and nuked your 200 hour save? PATHETIC. The amateur hour is OVER. The era of duct tape modding is DEAD.

Welcome to the singularity. I have bent the game's code over my knee, and TLM is the result. 

This mod does not play well with other mods that touch any of the same logic, such as, but not limited to:

* Town Road Lane (or any of its spin offs)

This list will update as more conflicts are detected. The mod scans for conflicting mods upon load, and will notify you of a conflict. 

Burn your other traffic mods. You only need this one. (see roadmap at the bottom)

> **Bonus fix included.** While building TLM I ran into the crash where you immediatly crash to desktop with no error message or logs, and managed to trace it through decomps and other bs, found the bug itself lives in the base vanilla game itself and can hit any city, with or without mods. It is most likely the reason for the last three or so years, we have had random crashes, losing hours of unsaved cities. TLM kind of patches it, by adding, in a way, putting a safety net around the vanilla code itself. You get that fix just by having the mod installed.

<img src="src/TrafficLanesMarkings/Properties/Thumbnail.jpg" alt="Traffic, Lanes &amp; Markings logo" width="320">

[Screenshots Coming]

Click the TLM button in the top left row of the game to open the tool box. Every tool has its own button, its own hotkey, and a hints.

**Junctions:**
- **Toggle Traffic Lights on or off.** 
- **Manual Traffic Lights.**   
  - Take over a junction and switch every light by hand.
- **Timed Traffic Lights.** 
  - Build a light program step by step, or start from a preset. 
  - Steps end early when nobody is waiting. 
  - Link several junctions so they switch together
-  **Restrictions.** 
  - Per road: pedestrian crossing, U turns, changing lanes inside junction, and turn on red.
- **Lane Connectors** 
- **Lane Arrows.** 
- **Priority Signs.** 
  - Priority, yield or stop for each road. Can assign a whole street with same template.

**Roads**
- **Speed Limits.** 
  - Set a limit on a road, a single lane, the stretch between two junctions, a whole named street, or every road of one type in the city.
  - Works in km/h or mph
  - Tracks and underground changes work. 
  - Speed limit signs and markings auto update.
- **Parking Restrictions.** 
  - Ban roadside parking on either side of a road. 
- **Vehicle Restrictions.** 
  - Keep cars, taxis, buses, trucks, service vehicles or emergency vehicles off a road, per direction.
- **Adjust Roads.** 
  - Pick a route and apply a whole set of rules in one click:
    - side roads yield or stop;
    - a high priority road with no crossings over it;
    - roundabout rules for a ring of one way roads, with a speed limit that fits its size;
    - clear every rule along the route.

**Whole city**

A City settings window, saved with each city:

- **Policies**
  - add traffic lights automatically, or never
  -turning lanes at every junction
  - U turns, lane changing and turn on red
  - priority signs that also count at traffic lights
  - private cars and trucks kept off bus lanes.
- Switch a tool off for a city. 
  - Its rules stop applying, nothing is deleted, and switching it back on restores everything.
- **Maintenance**
  - clear all traffic
  - remove parked vehicles
  - reset all traffic rules
  - reset all markings
  - export or import traffic rules.

**Markings**
- **Editor** Click a junction and draw:
  - lines between anchor dots in different styles
  - Nudgeable anchors, so a line is exactly where you want it
  - area fills (stripes, chevrons, grass, pavement, etc)
  - hide game's vanilla markings toggle
  - hide crosswalk paint toggle and still allow pedestrians to cross
- **Markings along a road** Click a road instead of a junction:
  - hide any of the game's lines, or repaint it in another style
  - one line at a time, or the whole road at once
  - anchor dots every 8 m down the road, on every lane line and both kerbs
  - draw lines and fills on them, same as at junctions
  - hold Shift to repeat a change along the stretch to the next junctions
  - markings stay with the road when a new junction cuts it
  - reset a road in one click
- **Automatic markings.** 
  - Ordinary city roads get proper edge lines and parking lines. 
  - In North American cities, one way and divided roads also get the yellow line along the left edge.
- **Paint follows traffic rules.**
  - A stop line where a lane has to stop and shark teeth where it has to give way.
  - A solid line before a junction between lanes that may not change lane inside it.
  - No parking lines on a side where you banned parking.
  - The arrows painted on the road follow your lane arrows and lane connectors.
  - Each junction can be set to automatic or manual. Junctions you already painted by hand start as manual, and your own lines always win.

## Other important stuff
- **Built for game version 1.7.0f1.** 
- **Zero Silent Conflicts:** TLM scans on load and warns you if another mod replaces the same game systems. If you run it alongside another mod sharing the same mod options, **TLM will flat-out refuse to run and tell you exactly why** instead of letting two mods quietly chew your save file into confetti.
- **Vanilla Parity:** Any junction without custom Lane Connectors is built identically to vanilla. Standard traffic light toggles use the game's own flags and leave no extra junk behind.
- **Patch-Day Eject** Did a surprise game update obliterate the lane system while you're mid build? Flip the Use Vanilla Lane System setting to hand lane construction right back to vanilla (turning Lane Connectors off) so your city keeps running until a hotfix lands.
- **A vehicle ban is absolute.** A banned vehicle cannot reach buildings that are only on that road. Ban trucks on a shopping street and its shops get no deliveries.
- **Found a bug?** Attach `Logs/TrafficLanesMarkings.Mod.log` to your report.

## Requirements

The marking styles come from the G87 packs, which install automatically:

* [G87] Road Markings
* [G87] Road Markings: Stripes and Chevrons
* [G87] Vanilla Curb

Optional: "G87 Vanilla Asphalt Pavement" for the asphalt patch fill.

## Credits

These mods either inspired, or helped shape TLM:

* [Town Road Lane](https://github.com/mxerf/town-road-lane) 2.5.0 by **mxerf**
* **G87** for the marking packs the styles are built on.
* **Traffic Manager: President Edition** and **Intersection Marking Tool**.
* **TrafficToolEssentials** (ZessonsDE)
* ***RoadBuilder** (JadHajjar)

## Roadmap

This is a quick rundown of work to do and whats coming. For a full list, see features.

* **Traffic lights**
  * Separate signals for bus and tram lanes.
  * Pedestrian lights that follow the vehicle lights by themselves.
  * More ways for a step to end early, with a sensitivity setting.
  * Merging junction groups, and protecting timed junctions from losing their lights by accident.
* **Lanes and junctions**
  * Lane Connectors for tram, train and metro tracks.
  * An underground view in every tool.
  * Emergency vehicles on a call ignoring lane connectors.
  * A notice when rules are dropped because a road changed.
* **Roads and routes**
  * **Roundabout Builder**: drag a size on any junction and get a finished roundabout, with lanes, lane connectors, yield signs and a painted centre apron.
  * Dragging the ends of a route in Adjust Roads.
  * More high priority road and roundabout rules: exit lanes, half rings, no parking on the roads leading in.
  * Citywide policies for high priority roads and roundabouts.
* **Highways**
  * Vehicles moving over for their exit a few junctions early.
  * Overhead sign gantries built from your road names and lanes.
* **Network editing**
  * Add, remove, merge and split nodes.
  * Line up nodes straight or in a circle, and even out slopes.
  * Smooth curves, loops, connections and parallel roads.
  * Reshaping junctions and road ends, including sloped junctions.
  * Locking or unlocking roads, including those that belong to buildings, and flipping asymmetric roads.
* **Road dressing**, without a new road asset
  * Streetlight model, side and spacing.
  * Swapping, moving or removing bridge pillars.
  * Guardrails, sound barriers and fences per side.
  * Hiding overhead tram and train wires.
* **Marking editor**
  * Crosswalk styles: zebra, ladder, chess board and more.
  * Text and symbols: speed numbers, BUS, bicycle, arrows.
  * Bollards, props and trees along a line.
  * Dragging anchor dots with the mouse, and fills that survive Move It.
  * Templates, whole junction presets, copy and paste, export and import.
  * Painted arrows for merging lanes and added U turns.
* **City tools**
  * Toggle Despawn, despawn by vehicle type, reset stuck vehicles.
  * Export and import to a file you choose, and into another city.
  * Defaults for every new city.
  * Reckless drivers and driving styles.
  * Parking and transit info views.
* **Interface**
  * A hotkey for the tool box, and tooltips that show your key bindings.
  * Locking the tool box, interface scale, window transparency.
  * A short guide the first time you open each tool.

* Copyright (C) 2026 Christopher Dickinson. All rights reserved.