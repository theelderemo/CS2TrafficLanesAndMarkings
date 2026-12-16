# Traffic, Lanes & Markings (TLM)

Did you enjoy taping together 30 fragile micro mods just to get your cims to drive in a straight line? Did you love it when "LittleTimmy's Stop Sign Mod" conflicted with "xX_TrafficLight_Xx" and nuked your 200 hour save? PATHETIC. The amateur hour is OVER. The era of duct tape modding is DEAD.

Welcome to the singularity. I have bent the game's code over my knee, and TLM is the result. 

This mod does not play well with other mods that touch any of the same logic, such as, but not limited to:

* Town Road Lane (or any of its spin offs)

This list will update as more conflicts are detected. The mod scans for conflicting mods upon load, and will notify you of a conflict. 

Burn your other traffic mods. You only need this one. (see roadmap at the bottom)

> **Bonus fix included.** While building TLM I ran into the crash where you immediately crash to desktop with no error message or logs. The bug lives in the base vanilla game itself and can hit any city, with or without mods. It is most likely the reason that for the last three or so years we have had random crashes, losing hours of unsaved cities. TLM puts a safety net around it. You get that fix just by having the mod installed.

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
  - turning lanes at every junction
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
  - export or import traffic rules
  - export or import markings.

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
- **Copy and paste** A junction's or a road's markings onto another:
  - Ctrl+C and Ctrl+V, or the buttons in the panel
  - lands the way round that fits best, then rotate or flip it
  - asks before it replaces anything you drew
- **Presets** Save a junction's or a road's markings under a name and use them in any city.
- **Templates** Save a line's or a fill's settings under a name and draw with them again.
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
- **Zero Silent Conflicts:** TLM scans on load and warns you if another mod replaces the same parts of the game. If you run it alongside another mod sharing the same mod options, **TLM will flat-out refuse to run and tell you exactly why** instead of letting two mods quietly chew your save file into confetti.
- **Next to Traffic:** it runs, as a markings mod. Only one mod can build the game's lanes, so TLM leaves that to Traffic for the session and tells you so at startup.
  - Still works: the marking editor and every marking feature, traffic lights (toggle, manual, timed), parking restrictions, vehicle restrictions, pedestrian crossings, City settings, and the crash guard.
  - Off: Lane Connectors, Lane Arrows, Priority Signs, Speed Limits, and the U turn, lane changing and turn on red rules and policies. Use Traffic for those.
- **Next to Traffic Lights Enhancement:** markings and the lane tools work. For traffic lights pick one mod: TLM's manual and timed lights are untested with it, and turn on red may do nothing. To leave the lights to it, switch Timed Traffic Lights off in City settings.
- **Vanilla Parity:** Any junction without custom Lane Connectors is built identically to vanilla. Standard traffic light toggles work like the game's own traffic light option and leave no extra junk behind.
- **Patch-Day Eject** Did a surprise game update obliterate the lane system while you're mid build? Flip the emergency setting (how to is in [features](features.md), under Compatibility and safety) to hand lane building right back to vanilla (turning the lane tools off) so your city keeps running until a hotfix lands.
- **A vehicle ban is absolute.** A banned vehicle cannot reach buildings that are only on that road. Ban trucks on a shopping street and its shops get no deliveries.
- **Found a bug?** Attach `Logs/TrafficLanesMarkings.Mod.log` to your report.

## Requirements

The marking styles come from the G87 packs, which install automatically:

* [G87] Road Markings
* [G87] Road Markings: Stripes and Chevrons
* [G87] Old Vanilla Curb

Optional: "G87 Vanilla Asphalt Pavement" for the asphalt patch fill.

## Credits

These mods either inspired, or helped shape TLM:

* [Town Road Lane](https://github.com/mxerf/town-road-lane) 2.5.0 by **mxerf**
* **G87** for the marking packs the styles are built on.
* **Traffic Manager: President Edition** and **Intersection Marking Tool**.
* **TrafficToolEssentials** (ZessonsDE)
* **RoadBuilder** (JadHajjar)

## Roadmap

This is a quick rundown of whats coming, roughly in the order it will be worked on. For the full list, see [features](features.md).

1. **Interface**: a short guide the first time you open each tool, an icon size setting for the map icons, a hotkey for the tool box, tooltips and hints that show your own key bindings, locking the tool box, interface scale, window transparency, and a persistent overlay switch for every tool.
2. **Crosswalk styles**: zebra, double zebra, ladder, parallel lines, solid and chess board.
3. **Highway driving**: less lane swapping on highways, vehicles moving over for their exit a few junctions early, and highway lane rules.
4. **Middle turn lanes**: a centre lane shared by both directions for turning.
5. **Underground view** in every tool.
6. **Lane Connectors for tracks**: tram, train and metro.
7. **Traffic lights**: pedestrian lights that follow the vehicle lights by themselves, separate signals for bus and tram lanes, more ways for a step to end early, merging junction groups, lights you control on level crossings, and a separate light per turn on the signal posts.
8. **City tools**: Toggle Despawn, despawn by vehicle type, reset stuck vehicles, a notice when rules are dropped because a road changed, export and import to a file you choose and into another city, defaults for every new city.
9. **Roundabout Builder**: drag a size on any junction and get a finished roundabout, with lanes, lane connectors, yield signs and a painted centre apron.
10. **Routes and roundabouts**: exit lanes, half rings, no parking on the roads leading in, dragging the ends of a route in Adjust Roads, citywide policies for high priority roads and roundabouts.
11. **Marking editor, round two**: dragging anchor dots with the mouse, fills that survive Move It, painted arrows for merging lanes and added U turns, colour and width per line, text and symbols (speed numbers, BUS, bicycle, arrows), bollards, props and trees along a line, raised islands, and automatic marking options that apply without a restart.
12. **Network editing**: add and remove nodes, intersect crossing roads, parallel roads, smooth curves, loops and connections.
13. **More network editing**: line up nodes straight or in a circle, even out slopes, merge and split nodes, flip asymmetric roads, unlock roads including those that belong to buildings.
14. **Junction shaping**: reshaping junctions and road ends, including sloped junctions.
15. **Driving behaviour**: heavy vehicles keeping to the outer lanes, emergency vehicles on a call ignoring lane connectors, reckless drivers and driving styles, a "discouraged" option for vehicle restrictions, and restrictions for bicycles.
16. **Road dressing**, without a new road asset: streetlight model, side and spacing, swapping, moving or removing bridge pillars, guardrails, sound barriers and fences per side, hiding overhead tram and train wires.
17. **Later**: parking and transit info views, signals at train and metro junctions, overhead sign gantries built from your road names and lanes.

* Copyright (C) 2026 Christopher Dickinson. All rights reserved.