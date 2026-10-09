# Navigation in the Dark: Research and Design

Owner feedback (2026-10-09): *"The ocean is a little bit too hard to navigate."* The goal is to make it easier to find
the way to a ruin and back without losing the horror: the murk, the dark and the sense of being somewhere people
should not be.

## 1. Why it was hard

Read from the helm captures, the scene and the code (`HelmDisplay`, `SonarScope`, `RuinMarker`):

| # | Problem | Evidence |
|---|---|---|
| N-1 | **The course was printed on the CRT's bottom row.** Looking out of the window, the bottom of the dash CRT is cut off, so the bearing and range were out of sight while driving. | `helm_08_driving_forward.jpg`: the last visible row is the cradle row; the course row is below the frame. |
| N-2 | **No depth guidance.** The ruins sit 101 m (chapel), 240 m (foundry) and 631 m (cathedral) down, and the station plateau is 64 m down. The dash gave only a flat bearing and range, so a pilot reached the right spot on the chart hundreds of metres above the ruin with nothing saying "dive". | Ruin markers at y −61 / −200 / −591 (surface at y 40); arrival needs 30 m in 3D. |
| N-3 | **The course turned for home over the ruin, not at it.** `HelmDisplay` flipped to HOME within 80 m *horizontally* of the marker. Crossing high over a deep ruin (the cathedral is 631 m down) sent the pilot home before they had found anything. | `HelmDisplay.Homeward` (old). |
| N-4 | **The steering cue was a small triangle.** On the heading-up scope, the course bug is a 4.5° triangle outside the ring. Which way to turn, and how far, had to be worked out from it. | `helm_08c_dash_scope.jpg`. |
| N-5 | **Nothing to follow outside.** Lit surfaces fade out beyond about 30 m and emissive lamps carry about 50 m (StyleGuide). Between the station and a ruin there was nothing to see. | Open water is empty apart from rocks and bioluminescence near the station. |
| N-6 | **No warning before terrain.** With the light gone, the first sign of the seabed or a rock wall was the hull impact. | Hull damage on contact (`SubmarineVessel.ImpactRpc`). |

## 2. Research

| Source | What it does | What we take |
|---|---|---|
| **Subnautica** (Unknown Worlds): Robert Yang, [*Mapping sea floors of Subnautica*](https://www.blog.radiator.debacle.us/2018/02/mapping-sea-floors-of-subnautica.html) (2018), and player threads such as [this Steam discussion](https://steamcommunity.com/app/264710/discussions/0/1727575977542692087) | No map. Players navigate by compass, placed beacons and memorable landmarks, and they get lost often: getting lost is part of the fear. | Keep the chart off the screen. Give *directional* cues (bearing, beacons) rather than a map. |
| **Barotrauma** (FakeFish/Undertow): [Navigation Terminal](https://barotraumagame.com/wiki/Navigation_Terminal), [Sonar](https://www.barotraumagame.com/wiki/Sonar), [Sonar Beacon](https://www.barotraumagame.com/wiki/Sonar_Beacon) | The sub is navigated from a terminal: active sonar paints the terrain (and is heard by monsters), passive sonar listens, and destinations show as markers on the display. Sonar beacons can be dropped to mark places. | Navigation lives on the boat's instruments. A destination that *answers* on sonar. |
| **Iron Lung** (David Szymanski): [TV Tropes](https://tvtropes.org/pmwiki/pmwiki.php/VideoGame/IronLung), [Bloody Disgusting review](https://bloody-disgusting.com/video-games/3707036/iron-lung-review/) | No window at all. The player steers by coordinates on an incomplete map, a proximity alarm and sound. Dread comes from instruments, not from what you see. | Instruments and sound can carry navigation *and* raise tension. A proximity alarm is frightening, not comforting. |
| **Dredge** (Black Salt Games): [Game Developer, *Turning players' worst fears against them in Dredge*](https://www.gamedeveloper.com/production/leveraging-the-unseen-to-turn-players-worst-fears-against-them-in-dredge) | The fog closes round the boat at night. Lighthouses and harbour lights are the comfort, and what you cannot see is the threat. | A sound or light that means *home* is precious because everything else is unknown. |
| **Cave diving**: TDI, [*Cave diving directional and non-directional markers 101*](https://www.tdisdi.com/tdi-diver-news/cave-diving-directional-and-non-directional-markers-101/), [Cave diving (Wikipedia)](https://www.wikipedia.org/wiki/Cave_diver), DAN, [*Low-visibility diving*](https://dan.org/alert-diver/article/low-visibility-diving/) | In zero visibility a continuous guideline runs from open water to the end of the cave. Line arrows point to the nearest exit, so a diver who touches the line knows which way is out. Some lines carry distance markers. | A **line of lights** from the station to the ruin, with something on it that says which way is home. |
| **Underwater acoustic pingers**: Hydro International, [*Deep-water black-box retrieval*](https://www.hydro-international.com/content/article/deep-water-black-box-retrieval), JW Fisher [low-frequency pinger](https://www.scuba.com/p-jwfslfp/href), RJE [Diver Asset Recovery System](https://bluezonegroup.com.au/product-catalogue/oceanographic-equipment/location-equipment/rje-international-location-equipment/diver-asset-recovery-system-dars/) | Flight recorders and subsea assets carry pingers. Searchers find them with a directional hydrophone: the signal grows as you point at it and as you close in, and low frequencies carry farther. | A **transponder on the ruin** heard on the boat's hydrophone. It comes from the ruin's direction, and it gets faster and louder as you close. |

## 3. Design rules

1. **Diegetic only.** Everything is the boat's own equipment (CRT, hydrophone, sounder) or a thing in the water (old
   lamps). Nothing is screen-space, apart from the opt-in Assist mirror.
2. **Never light the world.** The new lamps are emission only. They are points to steer by, not light to see by. The
   murk stays as thick as before.
3. **Keep the uncertainty.** Some lamps on the line have died and a few flicker. The line to the trench cathedral gives
   out two thirds of the way, and the last 600 m or so are the transponder's alone. The aids say *where*, never *what is
   there*.
4. **Comfort versus dread.** The ruin's transponder is thin, high and wavering, with a long dark tail. The station's
   homing bell is warm bronze. The proximity tick is dry and quickens like a Geiger counter.
5. **Glanceable.** What matters while driving sits where the pilot looks: the CRT's top rows and a steering arc on the
   scope. Sound covers the rest.

## 4. What was built

| Aid | Where | How it reads | Horror note |
|---|---|---|---|
| **Course on the top rows** | Dash CRT, scope page row 2 (`HelmDisplay.ScopePage`) | ` CRS 005  …  0241 M`, or ` HOME 184 …` on the way back. Visible while looking out of the window. | — |
| **Steering arc** | Scope (`SonarScope.DrawSteer`) | A bold, pulsing stretch of the ring from the bow round to the course bug, with chevrons marching the way to turn. Hidden within 5° of the course. | Same amber ink as the rest of the CRT. |
| **Turn mark on the card** | Sonar-off card, course row | `HDG 065 CRS 005 <<`, then `>>`, or `OK` within 5°. | — |
| **Target depth** | Scope row 8, card row 4 | ` TGT DEPTH 101   DIVE 052 M` (or `RISE`, or `DEPTH OK` within 8 m); ` HOME DEPTH 039 …` on the way back. | It tells you how far down the ruin is, which is frightening in itself. |
| **Echo sounder** | Scope bottom row, card row 5 (`SubNavigation.Probe`) | ` BOTTOM 015 M`, plus `AHEAD 018 M` when something solid is within 40 m along the boat's motion. Warn style while the proximity sounder ticks. | — |
| **Proximity sounder** | Dash speaker (`SfxId.EchoTick`) | A dry tick that quickens (0.85 s down to 0.1 s) as the boat closes on the seabed (while sinking, within 8 m) or on anything ahead (within 25 m). Silent near the cradle, where the cradle row guides the approach. | Like Iron Lung's proximity alarm: it helps, and it is unnerving. |
| **Ruin transponder** | Hydrophone (`SfxId.TransponderPing`) | Two thin 2.6 kHz pips, played 30 m out along the ruin's true bearing, so it pans with the boat's heading. Every 7 s at 1.6 km, down to every 1.6 s close in, and louder as you close. The first one is named on the subtitle line. | A dead crew's pinger, still calling. |
| **Homing bell** | Hydrophone (`SfxId.HomingBell`) | Once the ruin is reached, a struck bronze bell from the station's bearing, every 8 s far out to every 2.6 s close in. It starts after the arrival line. | Dredge's lighthouse: the one sound that means home. |
| **Route lights** | Seabed, every 40 m from the departure lane to 30 m short of each ruin (`RouteLights`, `SceneBuilder.BuildRouteLights`) | An 8 m mast of kit pipe with a strobe-beacon head, glowing old-chemical green. A flash runs down the line *toward the station* every 6 s at 40 m/s, so two lamps in view show which way is home, like a cave line's arrows. Only the selected ruin's line burns. | About one lamp in ten is dead (never two in a row) and one in eight flickers. On the trench route almost every lamp past two thirds of the way is dead. Masts lean. |
| **Course turns home only at the ruin** | `SubNavigation.UpdateCourse` | HOME once the boat is inside the marker's 30 m arrival radius (3D). Passing over a deep ruin keeps the course on it and says DIVE. | — |
| **Assist mirror** | Assist HUD (opt-in) | `COURSE 005 << · 0241 M · DIVE 052`. | Off by default. |

The lines: chapel 9 lamps over 361 m (2 dead, 1 flickering); foundry 22 lamps over 888 m (1 dead, 4 flickering);
cathedral 50 lamps over 2,004 m (17 dead, 2 flickering).

## 5. Verification

The `nav` playtest scenario (`PlaytestBot.NavScenario`, also in the PlayMode suite as
`Navigation_CourseSteeringHydrophoneRouteLights_ThroughRealInput`) launches through real input and checks:

- the course on row 2;
- 60° to port reads as `<<` (and `>>`, `OK`);
- the target depth and the echo sounder;
- only the plotted ruin's line burns;
- the flash reaches the next lamp toward the station about 1 s later;
- the transponder interval: 4.1 s at 760 m, 1.6 s at 50 m;
- 40 m over the ruin keeps the course on it and says DIVE;
- reaching the ruin turns the course home and the bell takes over;
- sinking onto the seabed ticks.

Captures are `Docs/Playtest/Screenshots/after/nav_01..06*.jpg`.

## 6. Left out, and why

- **Physical steering lamps** above the CRT (◄ ● ►). The steering arc and card marks do the same job without
  re-exporting the sub model. They are worth adding if pilots still miss the arc.
- **Arrow plates on the masts.** The running flash already gives the direction home, and an arrow plate only reads
  inside headlight range.
- **A map screen.** The references steer moment to moment by instruments, landmarks and sound. Subnautica has no map
  at all, and Iron Lung's is a chart with gaps in it inside the cockpit. A map screen would answer the question the
  dark is meant to ask.
- **Thinning the murk.** It is what the horror rests on; the aids work inside it instead.
