# Milestone 4: The Congregation

Running log for milestone 4 of [`GameplayLoop.md`](../GameplayLoop.md) §14: the Sunken Chapel's monster, whose one
rule is "moves only when no lamp is on it. Your lamp is your gaze; flares buy time" (§7). Written as the work happened,
newest entries at the bottom of each section. Branch `feature/congregation`, from `feature/air-banks@de83cf4`.
Decisions are D-143 onward in [`DecisionLog.md`](../Playtest/DecisionLog.md); the improvement passes' fixes are
FixLog rows 163 onward.

**Scope.** As for milestone 3 there was no separate brief: the owner's request was "move onto the next thing to do",
so the scope comes from the documents:
- GameplayLoop §14, row 4: **done when** it moves only outside lamp cones, flares hold it, and a PlayMode test covers it;
- §7, the ruin and its monster's rule ("Built on: the team's `GazeMonster` (look-to-freeze), with the look replaced by
  lamp cones");
- §9, the supply locker: the Flare Bundle ($35, "holds the Congregation and marks rooms and routes"), defined since
  the playtest pass but never stocked (CR-22);
- milestone 2's chapel, built for this: long sightlines down the nave, blind corners at the screen, the vestry door, the
  passage and the crypt stair, and hooded stone figures "where no one would put a statue" (M2 log §10).

In scope:
- **The Congregation:** a few of the chapel's own stone figures alive on each dive, moving only while no helmet lamp and
  no flare lights them, coming for the nearest diver inside the chapel, taking one they reach.
- **Flares:** stocked at the supply locker, carried in a pouch on each diver's belt, struck and tossed in the water,
  burning for a minute and holding the figures in their light.
- **Multiplayer:** the server decides; every crewmate's lamp counts, and every peer sees the rule hold.
- **A PlayMode test** (§14), and a bot scenario on real input, as every milestone has had.

Out of scope, and why:
- **The Stir** (milestone 5). §6.2 has the Stir wake ruin monsters at "Uneasy" and speed them at "Stirred". Until it
  exists the Congregation wakes when a diver first comes into the chapel (D-144).
- **Lamp cells** (§9: "Spare Lamp Cells, hand-lamp power, which is life in the chapel"). The air banks are already the
  dive's clock; the lamp running down waits for the Stir, which is what makes going dark matter (D-148).
- **Death, bodies and fees** (milestone 7). A take is milestone 3's blackout (D-146).
- **Two real machines** (milestone 6). Co-op is tested on two processes, as milestone 3's follow-up set up.

## 1. Starting point

- **Git.** The owner's request came with milestone 3's follow-up uncommitted on `feature/air-banks`. It was committed
  there in four groups and `feature/congregation` branched from it. Later the same day the owner had every finished
  commit renamed to one sentence with its description deleted, and the finished work (the playtest pass and milestones
  1–3) merged into `main` and pushed (§3).
- **Working tree.** The owner's uncommitted files are as before: the four TextMesh Pro font assets, `PlayerBuilder.cs`,
  and untracked `Art/VideoSource/`, `DemoVideo.cs` and three `_Recovery` scenes. Left alone: never staged, discarded or
  folded in.
- **Editor.** Unity 6000.5.9f1 open on the project, so everything runs through the `AgentBridge`.
- **What exists.**
  - The team's `GazeMonster` freezes while the *camera* sees it: single-player, no networking, one camera found with
    `Camera.main`. `RoamMonster` (patrol and chase on a NavMesh) and two spawners. None of it is in the game's scene.
  - The chapel has eight hooded stone figures (five standing, three kneeling): seven inside, one on the path.
  - The helmet lamp is a spot light (14 m, 62°) on the camera's pivot. It lights in the water on every peer, but only
    the owner turns it with the view: on everyone else's screen a crewmate's beam stayed level.
  - The supply locker sells the hull patch kit only. The flare bundle, spare lamp cells and rations are defined with
    `NotStocked`.
  - `com.unity.ai.navigation` is installed; the scene has no NavMesh.
  - Milestone 3's blackout (`ServerBlackout`) is the only way a diver goes down, with the station's tow when the whole
    crew is.

## 2. Design (first version)

### 2.1 Which figures are the Congregation (D-143)

The chapel's seven interior figures become networked statues. The server spawns one on every spot when the session
starts; at each launch for the chapel it makes `MapDefinition.Congregation` of them live (3, tune), picked at random
among the spots the walking mesh reaches. Nothing tells a live figure from the rest until it moves: the crew learns the
rule from a statue that is closer than it was. The figure on the path outside stays stone.

### 2.2 The rule (D-144)

- **What holds a figure.** A burning helmet lamp whose light reaches its hood, chest or knees with nothing in between:
  wherever the lamp lights at all, its own range and outer cone (14 m, 62° across), read from each diver's lamp; or a
  burning flare within 6 m that sees one of the three. Any crewmate's lamp counts.
- **What a live figure does unlit.** It walks 1.4 m/s (twice and more the lead boots' 0.62 on the bottom) toward the
  nearest diver inside the chapel, on the chapel's walking mesh: it can't be outwalked, but a glance back every few
  seconds holds it. A kneeler rises the first time it moves; within 3 m it reaches out. It changes pose only while
  nothing lights it.
- **The take.** Unlit and within 0.9 m across the floor, it takes the diver (D-146).
- **Inside the chapel** is the walking mesh: the porch, the nave, the chancel and apse, the vestry and passage, the
  cloister's four walks and the crypt, baked from the chapel's own colliders (the quay, the path and the garth are
  off it). A diver outside is nobody's quarry, so the path and the quay are safe; figures never leave the chapel.
- **Waking.** The live figures sleep until a diver first steps into the porch, then stay awake until the boat is home.
- **Who decides.** The server: each frame, before the walking agent's own update, so a figure a light finds this frame
  doesn't move this frame. Every other peer draws a figure still while it sees a light on it itself (the same test on
  its own copy of the divers and flares), so a crewmate never watches stone move in their own beam while their newest
  pitch is still on its way; the drawn figure catches up when nothing lights it.
- **The lamp for the rule.** The server needs each diver's beam: the view's pitch is replicated now (tenths of a degree,
  sent when it moves half a degree), and a crewmate's lamp turns with their eyes on every screen. Whether a lamp burns
  is worked out from the diver's position (chest under water), as D-137 classes breathing.

### 2.3 Flares (D-145)

- A **Flare Bundle** ($35) puts six flares in the boat's stores (`ItemDefinition.UnitsPerPurchase`).
- Each diver's **belt pouch** holds four. It fills from the stores whenever the diver is dry in good air (aboard, or in
  the station), the way the bail-out bottle recharges, so the count is decided at the lockout and carried on the diver.
  The requisition page counts the stores and the pouches together.
- **F** (pad: Y) strikes one in open water and tosses it 2.2 m ahead, short of a wall, down to the floor. It flares up
  in a quarter of a second, burns 60 s with a red, fluttering light and a stream of bubbles, and fails over its last
  five. While it burns it holds every figure within 6 m that it lights. Spent, the black stick stays where it fell until
  the boat is home: it marks a room or a route.
- The save puts the pouches' flares back in the stores (a resumed session starts with empty pouches that fill again).

### 2.4 A take (D-146)

A live figure that takes a diver fills the diver's distress meter: milestone 3's blackout, as if the air had run out.
The diver drops what they carry, the screen goes black ("Stone hands close on your helmet. You black out."), the tow
comes if the whole crew is down, and everyone down wakes in the station when the boat is home. The figure stands over
the diver for 4 s before it moves again. Milestone 7 makes the body cost.

### 2.5 Sound

- **Stone grinding** (a 5 s loop): the figure's base dragged in short shoves at a walking rhythm, grit crunching under
  it. It plays only while a figure moves, so in the dark it says where one is coming from, and it cuts off dead when a
  lamp finds it.
- **The take**: a deep stone thud, the copper helmet ringing dull, the breath knocked out in bubbles (in the helmet, 2D).
- **The flare**: the striker, the catch and the burn taking hold; then a fizzing roar with a crackle and a bubble
  stream (a 6 s loop, its level following the flare's brightness).

## 3. What was built, file by file

### Git, before the work (the owner's request, 2026-11-09)

- Milestone 3's follow-up was committed on `feature/air-banks` in four groups before branching.
- Then the owner asked to "rename the finished commits to a sentence long and delete the descriptions and then push all
  the finished stuff into main":
  - the 84 commits Claude made since the playtest pass (from the project audit to the milestone 3 follow-up) were
    recreated with one-sentence messages and no descriptions, each with its own tree, author, committer and dates
    (plumbing only, `git commit-tree`, so the working tree and the milestone 4 work in it were never touched); the
    owner's own six early commits were already one line and kept their hashes;
  - one commit updated the 42 places the docs quote old commit hashes (17 files), as after the playtest pass's rewrite;
  - `main` had two teammate commits since the branches left it (PR #11 and "sub and water mechanics cohesion"). The
    finished line merged with it cleanly: one shared edit (both removed the same debug line in `Player.cs`), and nothing
    in the line uses the class `main` deleted. The merge was pushed as a fast-forward of `origin/main` (no force); Git
    LFS uploaded 2,073 objects, 1.4 GB.
  - The old branch tips are kept locally under `refs/backup/2026-11-09/`. The remote `fix/playtest-pass` and
    `feature/starting-scene` still hold the pre-rename versions of the early commits; their content is in `main`.

### Rules and data (`SubGame.Core`)

- **`Core/Ruin/Congregation.cs`** (new):
  - `CongregationRules`: the lamp's cone (`InCone`), a flare's light (`InFlare`), the live figures' roll (`PickLive`,
    a partial Fisher-Yates on the server's seeded random), the poses (`PoseFor`), the three heights light must reach
    (`SampleHeight`) and the take (`CanTake`);
  - `FlareModel`: a flare's brightness over its life, when it holds, and the pouch's top-up from the stores.
- **`GameConfig`**: a Congregation section (the figure's speed, its take reach and reaching pose, the lamp's hold range
  and half-angle, the flare's radius and burn, the pouch) and `EditorSetupCongregation`.
- **`MapDefinition`**: the monster roster's first entry, `Congregation` (the chapel 3, the others 0).
- **`ItemDefinition`**: `UnitsPerPurchase` and `UnitLabel` (the bundle's six flares); `EconomyService.BuySupply`
  puts a purchase's units in the stores and says so.

### Runtime

- **`Ruin/CongregationFigure.cs`** (new): the networked figure. The server's step (held? take? walk), the walking agent
  switched on only for a live figure, the pose and moving flags, and the rule's light test shared by the server and
  every peer's drawing (`LitByAnyone`). On every peer but the server the drawn figure is held still while that peer
  sees a light on it; the grinding plays while it moves where nothing there holds it.
- **`Ruin/ChapelCongregation.cs`** (new): the chapel's director. Adds the walking mesh on every peer; on the server it
  spawns a figure on every spot, rolls the live ones at each launch for the chapel, wakes them when a diver first steps
  inside, steps each live figure toward the nearest diver inside, and puts them all back as stone when the boat is home.
  `DebugAsleep` and `DebugMakeLive` for the bots.
- **`Ruin/FigureSpot.cs`** (new): a spot, its rest pose, and whether it is on the walking mesh.
- **`Ruin/Flare.cs`** (new): a struck flare, networked, placed once where it lands; its burn on the server's clock, the
  light, the glowing end, the bubbles and the burn loop on every peer; the toss drawn from the diver's hand.
- **`Player/DiverFlares.cs`** (new): the pouch (a server-owned count), the strike request (F, pad Y), the server's strike
  and toss, and the top-up from the stores whenever the diver is dry in good air.
- **`Player/DiverController.cs`**: the replicated view pitch and a crewmate's lamp turning with it; `LampRay` and
  `LampLit` for the rule; `ServerTaken` (a blackout worded "Stone hands close on your helmet"); the source of the
  diver's last breath (the pouch fills while it isn't the water).
- **`Player/DiverInput.cs`** and **`make_input_actions.py`**: the Flare action (F; pad Y, free on foot).
- **`Session/GameSession.cs`**: the launch rolls the Congregation and the dock resets it; clearing the sea takes the
  flares; a new ledger empties the pouches; the save puts the pouches' flares back in the stores; `ServerDrawFlares`.
- **`Station/TerminalPages.cs`**: the requisition page counts a pack in its own units, the pouches included
  ("FLARE BUNDLE (6 FLARES)").
- **`Audio/SfxId.cs`**: `StoneTake`, `FlareStrike`.

### Art and sound

- **`build_chapel.py`**: `SM_Chapel_FigureReach`, the figure leaning in from the hips with its hands bared, fingers
  spread and hooked (1,000 triangles, 400 at LOD1; the standing figure is 580).
- **`build_props.py`**: `SM_Flare`, a red waxed-paper tube with a cream band and a black striker cap, its burning end
  its own child `Tip` (252 triangles).
- **`make_audio.py`**, `make_congregation()` on its own seed (every earlier clip byte-identical): `StoneTake` and
  `FlareStrike` (two takes each), `Loop_StoneGrind` (5 s) and `Loop_FlareBurn` (6 s); `loudness.json` measured.

### Builders

- **`CongregationBuilder.cs`** (new):
  - the figure prefab: NetworkObject, the server's NetworkTransform on yaw only, a NavMeshAgent off until live, a 0.3 m
    capsule on the Monster layer that a diver can't walk through, the three poses with the chapel's LODs, the grinding
    loop;
  - the flare prefab: the stick, a red point light just off the burning end, the bubbles, the burn loop;
  - their entries in the network prefab list, and the player's pouch, in place;
  - in the chapel: the seven stone figures inside replaced by spots; the walking mesh baked from the chapel's own
    colliders (the quay, the porch's walls, the path and the guideline left out; 0.3 m agents, 1.75 m tall, 0.3 m steps,
    40° slopes; 388 triangles, `Assets/Data/NavMesh/NM_SunkenChapel.asset`); each spot checked against it; the director;
  - `ReportWalkingMesh`, which rooms a figure reaches from the nave; one menu item, `Upgrade Congregation`, for it all.
- **`ChapelBuilder.cs`**: the seven figures inside left out of the furniture; a full rebuild ends with the
  Congregation's placement.
- **`PrefabBuilder.BuildAll`**: builds the flare and the figure first and gives the rebuilt player its pouch.
- **`DataAssetBuilder`**: the flare bundle stocked (six flares), the Congregation's numbers, the roster.
- **`AudioAssets`**: the two new sounds' mix (the take in the helmet at −12 dB; the strike as foley across a room) and
  `WireRuinLoops`.

### Tests and bots

- **`Tests/EditMode/CongregationTests.cs`** (new, 11 tests): the cone and the flare, the samples, the roll (distinct,
  each spot equally often over 6,000 rolls, seeded), the poses, the take, the flare's burn, the pouch, the bundle, and
  the defaults' sanity.
- **`PlaytestBot.Congregation.cs`** (new): the `congregation` scenario, with a watcher that checks every frame that a
  held figure never moves or changes pose; `FreeShot` is shared with milestone 2's shots.
- **`InputDrivenPlaytests`**: `Congregation_LampAndFlareHoldTheFigures_ATakeAndTheTow_ThroughRealInput`, the PlayMode
  test §14 asks for.
- **`PlaytestBot.cs`**: the scenario, its `subgame.m4tag` shots, and the Congregation asleep in every other scenario
  (D-147).

## 4. Problems hit and how they were solved

- **Compile: `Object.GetInstanceID()` is obsolete** (an error in Unity 6.5). The flare's flutter seeded its noise with
  it; it seeds from the flare's position now.
- **Compile: `Renderer.receiveGI`** is `MeshRenderer`'s. The flare prefab's loop now walks mesh renderers.
- **The walking mesh reached the porch.** Its floor is the nave's floor piece, so leaving the porch's walls out of the
  bake didn't take it off. The porch's outer arch is a cleaner edge for "inside the chapel" than the west door, so it
  stays: the report expects it now (D-144).
- **The kneeler at the garth's well is off the mesh**: the garth is the seabed, not the chapel's floor. Its spot is
  marked as not eligible and it is always stone (D-143); six spots can be live.
- **A flare struck by the host reached a crewmate a tick late.** The server lit it just after spawning it, so a
  crewmate's machine got the spawn first and the lit time a tick later: no toss, no strike. A figure's pose had the
  same race (a kneeler would show standing for a tick). Writing them before the spawn made Netcode warn that a variable
  was written outside a spawned object. They are kept in plain fields until the spawn and written in the server's
  `OnNetworkSpawn`, which runs before the spawn goes out, so the spawn carries them.
- **The edge of the beam.** The first cut held a figure only within 10 m and 26° of a beam, inside the lamp's own 14 m
  and 31°: a figure in the dim edge of a beam could move in plain sight, against the rule as §14 states it ("moves only
  outside lamp cones"). Found reading the first version before any run caught it. The rule reads each diver's lamp now
  (`DiverController.LampReach`), and the two settings that could drift from the lamp are gone from `GameConfig`.
- **The co-op bots failed a milestone 3 check: a remote diver couldn't take the helm.** They had passed in the follow-up.
  Instrumented (the client logging where it has its own diver, the host where it has it, every half second), the
  client had its diver at the helm, boat-local (−1.1, −0.8, 8.3), and the host had it at its station spot in the
  boat's frame, (−5.79, −0.76, 2.90), 7.8 m off, for as long as it watched. A diver who changes parent (boards or
  leaves the boat) and moves in the same frame can stay where the server last had them, in the new parent's frame: the
  move went out before the parent change reached the server, and a diver standing still sends nothing more. It was there
  before this milestone: the follow-up's doorway placement had the client at x −2.2 and the host at −3.0, which the
  follow-up took for depenetration; the check passed because the stale spot still blocked the hatch. Milestone 4's
  timing tipped the helm case over. Every server check that reads where a diver is (the helm's reach, the hatch's
  interlock, where they breathe, D-137) would read the stale spot. **Fix:** a quarter of a second after any parent
  change, the owner sends its whole transform once more as a teleport (`DiverController.ResendTransform`), after the
  parent change on the same channel.
- **A crewmate's flare wasn't tossed or heard on their own machine.** Its age there, by that machine's estimate of the
  server's clock, was −0.04 s at the spawn, and the toss and the strike only played for an age of zero or more. A flare
  whose lit time is known and younger than its toss now plays both, whatever the sign of the estimate.
- **The shell choked on a long heredoc** while writing this log (an unmatched quote somewhere in 90 lines); the log is
  written with the editor tool since.
- **Pass 1, compile: a name used twice.** The bot's wake count (`woke`) clashed with a variable further down the same
  scenario, and later its toll count (`heard`) with the grinding check's. Renamed (`tolls`, `tollsHeard`).
- **Pass 1's sweep: three bot failures, all the bots' own.**
  - The `congregation` scenario's wake check read the time on site right after `DebugMakeLive`, which starts it over:
    "asleep 0 s after the anchor". It reads the clock the anchor started before making its figure live now, and
    `DebugMakeLive` says it restarts the clock.
  - The co-op part (`coop`, `cooplag`) still waited for the first version's wake (a diver stepping inside), so the figure
    never woke and every check after it failed. It wakes them on the clock now (`DebugWakeNow`) and checks the bell's toll
    reached the remote's machine: the figure raises `CongregationFigure.Tolled` on every peer as the toll plays, and the
    client logs it (`BELL`). The solo scenario checks the toll played on the host and that its sound is wired
    (`AudioDirector.CanPlay`).
- **Pass 1's co-op reruns: the host had the remote diver 271 m from where they stood.** `coop` passed; in `cooplag` the
  host had the crewmate the bot had put in the nave at (7.5, −60.7, 146.6), and the first failed `coop` run had the same
  271.9 m. The height was the nave's, the rest 35 % of the way from the station: a slide that stopped. Netcode sends a
  move as the axes that changed, and with interpolation and `SwitchTransformSpaceWhenParented` on (the diver's
  settings) a peer fills the axes an update leaves out from where its own slide has got to
  (`NetworkTransform.ApplyUpdatedState`: `m_PositionInterpolator.GetInterpolatedValue()`), not from the last position it
  was sent. The jump went out as an ordinary move; the capsule settling onto the floor a tick later sent the height
  alone, and the host froze the rest mid-slide, for as long as the crewmate stood still. The bot's teleport isn't the
  game, but the revive is: a crewmate taken (or drowned) outside the boat wakes in the station by the same one jump, and
  the host could keep them out at sea. **Fix:** after any jump (a revive, standing up from the helm, put back on the
  deck, the debug teleports) the owner sends its whole transform as a teleport a quarter of a second later, as the first
  version's fix does after a parent change (`DiverController.SendJumpSoon`). Only the diver's prefab has that pair of
  settings. The co-op part now checks the host has the revived crewmate where their own machine does.
- **A rerun of `coop` stopped a third of the way in: "play mode ended unexpectedly".** The bot runner's own script read
  the editor's state file at the moment the editor was rewriting it, found no `isPlaying`, and stopped the session. The
  script now stops only on an explicit `false`.
- **Pass 1's PlayMode run: the new edge-case test failed 7 checks, all after its quit at sea.** The PlayMode suite runs
  with persistence off, so a reload is a new expedition; the `chapelquit` scenario checks only the reset then, but the
  edge scenario told the shared quit helper the session was saved, and checked the pouch's flares in the stores after
  the reload. It works out whether the session is saved the same way now, and skips what a new expedition can't show.

## 5. Test runs

| When | What | Result | Notes |
|---|---|---|---|
| First version | Compile | **0 errors** | Two warnings, both old (`MonsterSpawner`, `Player.mass`). |
| First version | Builders, in place | **Done** | `ArtPipeline.ImportAll` (125 models), `DataAssetBuilder.Build`, `AudioAssets.RebuildLibrary` (57 sounds), `CongregationBuilder.Upgrade`: 7 stone figures replaced, 7 spots (6 on the walking mesh), mesh 388 triangles, 14 network prefabs. |
| First version | `ReportWalkingMesh` | **13 of 13** after the porch fix | From the nave's west end: the nave's east end 17.0 m, the chancel 22.0, the apse 31.4, the vestry 27.3, the passage 20.0, the cloister's west, south, east and north walks 17.6, 30.1, 37.2 and 24.1, the crypt 29.2 m down the stair, the porch 3.5; the path and the garth off. |
| First version | EditMode | **114/114** passed, 5 explicit | `run_095131_996`, 60 s: the 103 before and 11 `CongregationTests`. |
| First version | Bot `congregation`, run 1 | **0 failed**, 0 errors | 203 s. The lamp held the figure 3 s (0.0 cm); looked away from, it came 5.4 → 3.0 m in 1.6 s, grinding, and rose to reaching; it stopped dead in the beam 2.9 m off; a flare held it 5 s with the diver's back turned; outside on the path it didn't follow; back in, it took the diver 2.7 s after they turned away; the tow, the wake, every figure stone again on its spot, the pouch refilled. The watcher: 0 frames moved and 0 pose changes with a light on a figure. The launch rolled spots 1, 3 and 5. |
| First version | Bot `congregation`, run 2 (with the shots) | **0 failed**, 0 errors | The lit time and pose set before the spawn: Netcode warned 5 times of variables written outside a spawned object, so they moved to the server's `OnNetworkSpawn` (§4). Shots in `M4_Screenshots/first_version`. |
| First version | Bot `congregation`, run 3 | **0 failed**, 0 errors | The values written in the server's `OnNetworkSpawn`: no Netcode warnings. |
| First version | Bots `congregation`, `coop`, `cooplag` (the lamp's own cone; the co-op part) | **0 / 1 / 1 failed** | The `congregation` bot passed with the lamp's full cone. Both co-op scenarios failed a milestone 3 check: the remote diver couldn't take the helm (§4), so their new part never ran. |
| First version | Bot `coop`, instrumented | **1 failed** | The client had its diver at the helm, the host at its station spot for 5 s (§4). |
| First version | Bots `coop`, `cooplag` (the owner resends its transform after a parent change) | **1 / 1 failed** | The host had the remote at the helm within 0.5 s (boat-local −1.05, −0.76, 8.25). The new part: the remote's lamp held the figure 3 s, 8.5 m off (the server reading their replicated pitch); looked away from it came 8.5 → 6.0 m in 2.7 s; caught again it stopped; their flare held it 4 s while they looked away; unlit it took them in 3.5 s and their own machine said so; their machine drew it held while it saw a light on it and never drew it moving while it did, through the relay too (it drew it held 0.3 s before the host's copy stopped: the latency, hidden). The one failure: the flare's age on the remote's machine was −0.04 s (§4). |
| First version | Player build, `-perfcapture` | **Built, captured** | A development build (0 errors, 3 warnings), then the 21 views on three tiers with no errors in the player's log (§6). |
| First version | All 17 bots (the flare toss fixed) | **15 of 17 at 0 failed**, 0 errors | `coop`, `cooplag`, `congregation`, station, edge, ui, views, hero, doors, diver, helm, chapel, chapeledge, chapelquit, air, airedge, wrist. Every older scenario passes with the Congregation in the chapel (asleep, D-147). `coop` and `cooplag` failed one check each, the bot's own: it looked for the text "FLARE tossed=True" where the client logs "FLARE age=-0.04 holds=False tossed=True"; the client had tossed it. The check reads the client's flare line now. |
| Pass 1 | Compile | **0 errors** | After a variable named twice in the bot (§4). |
| Pass 1 | Art, builders, in place | **Done** | `build_chapel.py` (the screen's collider, the faces: the standing figure 772 triangles, the kneeler 956, the reacher 1,192), `make_audio.py` (`BellToll`, two takes, every earlier clip byte-identical), `ArtPipeline.ImportAll`, `DataAssetBuilder.Build`, `AudioAssets.RebuildLibrary`, `CongregationBuilder.Upgrade` (the mesh re-baked, 388 triangles; the bell's point in the crypt). |
| Pass 1 | `ReportWalkingMesh` | **13 of 13** | The open screen changes nothing the figures can reach. |
| Pass 1 | EditMode | **117/117** passed, 6 explicit | `run_124411_319`: the 114 before and three new (the shuffle, the reacher's hands, the wake). `Report_CongregationCost` alone: `run_124529_398` (§7). |
| Pass 1 | All 18 bots | **15 of 18 at 0 failed**, 0 errors | The new `congregationedge` 0 failed. `congregation` failed 1, `coop` 11 and `cooplag` 12, all the bots' own (§4). |
| Pass 1 | Bots `congregation`, `coop`, `cooplag` (the bots fixed) | **0 / 0 / 11 failed** | `cooplag`: the host had the crewmate the bot put in the nave at (7.5, −60.7, 146.6), 271 m from where their machine put them (§4). |
| Pass 1 | Bots `cooplag`, `coop`, `helm`, `congregation` (`SendJumpSoon`, a fresh build) | **0 / — / 0 / 0 failed** | `cooplag`: the crewmate in the nave 0.0 m from where their machine put them; the toll reached their machine, 24.8 m from the bell; revived in the station, 0.02 m from where their machine had them. `coop` was stopped a third of the way in by the runner's script (§4); run again, **0 failed**, the same numbers, and it stood over the taken crewmate 4.0 s before coming for the host. |
| Pass 1 | PlayMode | **17/18** | `run_143709_235`, 3,384 s. The edge-case test failed 7 checks after its quit, with persistence off (§4); fixed and run alone, **passed** (`run_153527_398`, 179 s). |
| Pass 1 | EditMode, on the final code | **117/117** passed, 6 explicit | `run_153850_495`. |
| Pass 1 | Bot `congregation` (the shots) | **0 failed**, 0 errors | Shots in `M4_Screenshots/pass_1`. |
| Pass 1 | Player build, `-perfcapture` | **Built, captured** | The 21 views on three tiers, no errors in the player's log (§6). |

## 6. Performance

The capture's 21 views on Low, Medium and High (PerfReport, "Milestone 4: the Congregation (first version)") against
milestone 3's follow-up: frame times within 0.03 ms everywhere, draws within one, SetPass one more in "Chapel from the
quay", triangles within 0.2k, allocations per frame unchanged. The seven figures draw what the seven stone pieces drew; a
figure's three poses show one at a time. None of the views has a diver in the chapel, so the figures are asleep in them;
the light test's cost with divers inside is pass 1's (P1-3).

**Pass 1** (PerfReport, "Milestone 4, pass 1"): frame times within 0.05 ms of the first version in every view; two or
three fewer draws everywhere; SetPass in "Chapel from the quay" back to milestone 3's; up to 1.2k more triangles in the
chapel views (the faces); allocations within a few bytes. The station views' GPU time read up to 0.09 ms higher on Low,
in views pass 1 doesn't touch: the spread between captures. The capture still has no figure awake; pass 2 measures the
server's step with all of them awake.

## 7. Improvement passes

### Pass 1

The critique is [`M4_Pass_1_Critique.md`](M4_Pass_1_Critique.md): no BLOCKER, four MAJORs (three from the independent
reviewer, †), nine MINORs and two POLISH groups. All fixed in this pass:

- **R1-1 †** The rood screen collides as drawn (dado, posts, beam), so the light test sees through its tracery; a reaching
  figure has a sample at its hands (D-152). The walking mesh re-baked: 388 triangles, every room reached.
- **R1-2 †** A pouch that leaves puts its flares back in the stores; a top-up writes the pouch before it commits (D-153).
- **R1-3 †** A held figure's agent stops driving it (`updatePosition` off, its simulated position pinned), so an unlit one
  can't shove it.
- **P1-1** The wake: the Stir's time on site to Uneasy, and the fallen bell's toll (D-149, a new `BellToll` sound).
- **R1-4 †** A flare holds out to its light's range while it gives any light, in a deeper red (D-150).
- **R1-5, R1-6 †** The look replicated whole and clamped; a figure held if the raw or the drawn beam lights it; the owner's
  pitch set before the server's step (D-151).
- **R1-7 †, P1-5** The pouch fills only dry and breathing freely, and says so (D-153).
- **R1-8 †** The checks that couldn't fail: the 4 s pause in co-op with the host in the porch, a kneeler rising in the new
  edge scenario, the watcher's own drawn-beam test, the co-op client measuring at the end of the frame.
- **P1-2** A figure moving within 7 m of a diver, where nothing on their machine holds it, quickens their breathing
  (`ThreatDirector.Startle`).
- **P1-3** On every peer but the server a still statue is tested four times a second instead of every frame.
- **P1-4** The hood's face is a dark oval set inside a raised rim (each figure about 190 triangles more).
- **P1-6** `BalanceSimulation.Report_CongregationCost` (below).
- **P1-7** Shot 03 from the side, above the pews.
- **R1-9 †** The grind follows the stone's real speed; a flare tossed onto a pew lands on the floor; a spent flare stops
  updating; the figure rides a kinematic Rigidbody; a spot that can't go live is replaced in the roll; a top-up at sea
  saves on the worker; "(1 FLARE)".

New: the `congregationedge` bot scenario (`PlaytestBot.CongregationEdge.cs`) and its PlayMode test; a clean leave for a
co-op crewmate (`DiverController.DebugAct.Leave`) to test R1-2.

**The economy (P1-6).** The figures wake 6.3 minutes into a 12.1-minute chapel dive, so only its second half is taxed. On
`Report_CongregationCost`'s grid (a share of the time after the wake lost to holding figures, 0 to 30 %; a chance per
diver per chapel dive of a take, 0 to 25 %; 2,000 crews a row):
- the intended crew keeps every target: Q1 and Q2 100 %, Q3 with the foundry 100 %, Q4 79–81 %; at the worst corner a chapel
  cycle sells 9 % less (Q1 median $2,422 against $2,653);
- solo crews feel it most: Q1 still 100 % and Q2 98–100 %; the chapel-only Q3, 7 % without the Congregation, falls to
  0–1 % (the target is at most 10 %); with the foundry refit, Q3 holds at 100 % until takes are frequent, and is 84 % at
  the worst corner (takes on the first cycles' chapel dives cost tows and delay the refit).
