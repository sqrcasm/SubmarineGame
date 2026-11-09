# Milestone 4, Pass 1 Critique

The first review of the Congregation, after the first version. There was no separate brief for this milestone
(M4_Congregation.md, "Scope"), so the edge cases come from the scope and the rule: the lamp's cone from every crewmate,
flares from the pouch, the walking mesh's edges (the porch, the stair, the doorways), the take and the tow, quit and
reload, and co-op through the latency relay. Then the feel, the look, performance, the economy and the code.

**Four sources of evidence:**
- **My own read** of what the milestone changed and of the first version's shots.
- **An independent reviewer**, given the scope, the decisions D-143 to D-148 and the milestone's code, asked for
  failing scenarios with a file:line each. It made no edits. Its findings are marked †, and I checked each one against
  the code before accepting it.
- **The bots:** `congregation` on real input, and the `coop` and `cooplag` scenarios with their new Congregation part
  (a remote crewmate's lamp, flare and take, seen from both machines).
- **Measurements:** the rood screen's collider against its mesh, the per-frame cost of the light test, and the balance
  simulation with a time cost and a take rate.

Severity follows D-08.

## Summary

| ID | Area | Severity | Issue | Fixed |
|---|---|---|---|---|
| R1-1 † | Rule | **MAJOR** | The rood screen collides as solid boxes 3.1 m high where it is open tracery above a 1.15 m dado: a figure in the chancel walks in a beam that visibly lights it through the screen. A reaching figure's hands, 0.65–0.87 m in front of it, are never sampled | Pass 1 |
| R1-2 † | Flares | **MAJOR** | Flares in a pouch are lost outside the save: a crewmate who leaves takes theirs with their player (and draws four more on rejoining); the host's closing save may run after the crewmates' pouches despawned; a top-up commits the stores before the pouch's new count | Pass 1 |
| R1-3 † | Rule | **MAJOR** | An unlit figure can shove a held one: a held agent stays in the crowd's avoidance, so one pushing through a doorway behind it slides it in the beam | Pass 1 |
| P1-1 | Design | **MAJOR** | The figures wake the moment a diver steps into the porch. §6.2 has ruin monsters start moving at Uneasy, which time on site alone reaches after 25 / (2 × threat × aggression) minutes: 6.3 at the chapel on Diver, 10.4 on Salvager, 3.9 on Abyssal. The difficulty's aggression does nothing to them | Pass 1 |
| R1-4 † | Rule | MINOR | A flare's hold doesn't match its light: it stops holding a second before it goes out (still 45 % bright) and at 6 m where its light reaches 8 | Pass 1 |
| R1-5 † | Rule | MINOR | The rule and the drawn beam disagree for a few frames: peers test a crewmate's beam with the raw pitch but draw it with the eased one; the host reads its own pitch a frame late; the server reads a remote diver's yaw from the interpolated body but the pitch raw | Pass 1 |
| R1-6 † | Trust | MINOR | The replicated pitch is trusted unclamped: a modified client can point its rule-beam behind it | Pass 1 |
| R1-7 † | Flares | MINOR | The pouch refills anywhere while the boat is docked (the station's air is everyone's then), and in a stale cabin: not "dry in good air" (D-145) | Pass 1 |
| R1-8 † | Tests | MINOR | Bot checks that can't fail: "it stands over the diver" (solo, nobody is left for it to want), "on the move it stands" (the truss figure already stands), the watcher (it re-checks the server's own decision), the client's HELDMOVE (read before the figure re-pins its drawing) | Pass 1 |
| P1-2 | Feel | MINOR | The take's only warning is the grinding: a figure 3 m off took the diver 2.7 s after they turned away | Pass 1 |
| P1-3 | Performance | MINOR | Every peer runs the light test for every figure every frame (up to 21 line casts per diver), statues included | Pass 1 |
| P1-4 | Look | MINOR | Close up the hood's face is a flat black box standing proud: it reads as a screen | Pass 1 |
| P1-5 | UI | MINOR | The pouch's count is only said after a strike; a diver locking out can't tell how many they carry | Pass 1 |
| P1-6 | Economy | MINOR | No numbers on what the Congregation costs a dive | Pass 1 |
| P1-7 | Look | POLISH | The flare's light reads warm yellow-orange, not a marine flare's red; shot 03's diver hides the flare | Pass 1 |
| R1-9 † | Polish | POLISH | The grind plays on intent (blocked, or parked at the stopping distance); flares land on the pews' collision boxes above the seat; spent flares refresh every frame; the figure's collider moves without a Rigidbody; a spot that fails to go live isn't replaced; a top-up at sea saves on the main thread; "(1 FLARES)" | Pass 1 |

No BLOCKER. The co-op regression the first version's bots found (the host kept a boarded crewmate at their old spot)
and the crewmate's flare that wasn't tossed are first-version fixes, logged in M4_Congregation.md §4.

## Findings

### R1-1 † The rood screen, and a reacher's hands (MAJOR)

- **Evidence.** `build_chapel.py` `SM_Chapel_RoodScreen`: each standing bay's collider is a box the bay's width, 3.1 m
  high, while the mesh is a 1.15 m dado, posts, mullions and open tracery under a beam. The light test's line casts
  (`CongregationFigure.Clear`) hit the boxes. Three of the six live spots are east of the screen (the apse, the vestry,
  the crypt), so a figure crossing the chancel toward the screen's door is lit through the tracery and walks. Neither the
  lamp nor a flare casts shadows, so the stone is visibly lit. The rule samples only the figure's axis; a reacher's hands
  are up to 0.87 m in front of it.
- **Fix.** The screen collides as what is drawn: the dado (which still stops a diver and the walking mesh), the posts
  and the beam; the tracery is open. The walking mesh re-baked. A reaching figure has a fourth sample, at its hands.

### R1-2 † Pouch flares outside the save (MAJOR)

- **Evidence.** `DiverFlares` lives on the player object; a crewmate who leaves despawns it with the flares the stores
  paid for, and rejoining draws four more. The closing save (`GameSession.OnNetworkDespawn`) counts only spawned
  pouches. `ServerDrawFlares` commits (and saves) before `DiverFlares` writes the pouch's new count.
- **Fix.** A pouch that despawns on the server puts its flares back in the stores; the top-up writes the pouch, then
  commits; at sea the commit's save goes to the worker (R1-9).

### R1-3 † An unlit figure shoves a held one (MAJOR)

- **Evidence.** `CongregationFigure.ServerStop` only stops the agent; held agents stay in the crowd simulation with the
  same avoidance priority as the moving ones, and Unity separates overlapping agents. The bot made one figure live, so
  it could never see it.
- **Fix.** A held figure's agent stops driving the transform (`updatePosition` off, its simulated position pinned to where
  the figure stands) until nothing lights it. A two-figure check in a new edge scenario.

### P1-1 The figures wake too soon (MAJOR)

- **Evidence.** `ChapelCongregation.Update` wakes them when a diver is first inside. §6.2's bands: "Calm (0–25): ambient
  cues only"; "Uneasy (25–50): ruin monsters start moving"; time on site raises the Stir by 2/min × the map's threat × the
  difficulty's aggression. §12: "MonsterAggression becomes the Stir's growth rate." The first version ignores both.
- **Fix.** Until the Stir exists (milestone 5), the figures wake when the time on site alone would make it Uneasy:
  25 / (2 × threat × aggression) minutes after the anchor goes down. The fallen bell in the crypt tolls once, muffled,
  when they wake, heard round the ruin and through the hull. Milestone 5 replaces the clock with the Stir itself.

### R1-4 † A flare's hold and its light (MINOR)

- **Fix.** It holds while it gives any light (from its brightness), out to its light's own range (8 m), as the lamp's
  rule reads the lamp.

### R1-5 † The drawn beam and the rule's beam (MINOR)

- **Fix.** A crewmate's look is replicated whole (yaw and pitch, raw); a figure is held if either the raw beam or the
  beam as drawn on that peer lights it; the owner's pitch is set in Update, before the server's step.

### R1-6 † The pitch is trusted unclamped (MINOR)

- **Fix.** Clamped to the controller's own limits wherever it is read. Positions stay the owner's, as all movement is: a
  known limit, recorded since D-137.

### R1-7 † The pouch refills anywhere (MINOR)

- **Fix.** It fills only with the diver's chest out of the water and the air good: the station's, or the boat's with air
  in the banks; not a stale cabin.

### R1-8 † Checks that can't fail (MINOR)

- **Fix.**
  - The 4 s pause over a taken diver is checked in co-op, with the host inside the chapel while the remote is taken.
  - A kneeler rising is checked with the kneeling figure before the screen.
  - The watcher also tests every crewmate's beam as drawn on this machine, independently of the server's decision.
  - The co-op client measures its figures at the end of the frame, as drawn.

### P1-2 The take's warning (MINOR)

- **Fix.** A figure moving within 7 m of a diver, where nothing on their machine holds it, quickens their breathing (the
  fear loop, through `ThreatDirector`'s dread cue): the warning is in the helmet, nothing on screen.

### P1-3 The light test on every peer (MINOR)

- **Fix.** A peer tests a figure only while it is drawn held or its body moved since the last frame: a statue standing
  still needs nothing hidden.

### P1-4 The face (MINOR)

- **Fix.** The hood's opening is a dark hollow set into it, not a plate on it.

### P1-5 The pouch's count (MINOR)

- **Fix.** Said when the pouch fills ("The pouch takes 4 flares from the stores: 4 in it."), as after a strike.

### P1-6 The economy (MINOR)

- **Fix.** A `BalanceSimulation` sweep: a share of the time on site spent holding figures, and a chance per dive of a take,
  against the targets.

### P1-7 The flare's colour, shot 03 (POLISH)

- **Fix.** A deeper red light, and the shot taken from the side so the diver doesn't hide the flare.

### R1-9 † Polish

- **Fix.** The grind follows the figure's real speed; a flare tossed onto a pew falls to the floor beside it; a spent flare
  stops updating; the figure's collider rides a kinematic Rigidbody; a spot that fails to go live is replaced by another;
  a top-up at sea saves on the worker; "(1 FLARE)".

## Performance

- The faces add about 190 triangles a figure; the rood screen collides with fewer, smaller boxes; the bell is one sound.
- On every peer but the server a still statue is tested four times a second instead of every frame (P1-3).
- The capture (PerfReport, "Milestone 4, pass 1"): frame times within 0.05 ms of the first version in every view, two
  or three fewer draws, SetPass in "Chapel from the quay" back to milestone 3's, up to 1.2k more triangles in the chapel
  views, allocations within a few bytes. No figure is awake in its views: pass 2 measures the server's step.

## Re-verification

- **Compile:** 0 errors (the two warnings predate the milestone).
- **EditMode: 117/117 + 6 explicit** (`run_124411_319`, and on the final code `run_153850_495`), the three new tests
  included. `Report_CongregationCost` (explicit): `run_124529_398`.
- **The sweep, all 18 bot scenarios:** 15 at 0 failed, the new `congregationedge` among them. `congregation` (1),
  `coop` (11) and `cooplag` (12) failed on the bots' own checks: the wake check read the clock just after
  `DebugMakeLive` restarts it, and the co-op part still waited for the first version's wake on entry. Both fixed; the
  co-op part now also checks the toll reaches the remote's machine.
- **The reruns found a co-op bug:** in `cooplag` the host had the crewmate the bot put in the nave 271 m from where they
  stood, frozen mid-slide (Netcode fills the axes an update leaves out from the slide in flight). A crewmate revived in
  the station after a take could be left out at sea the same way. Fixed (`DiverController.SendJumpSoon`, FixLog row
  176). Then `cooplag`, `coop`, `helm` and `congregation`: **0 failed, 0 errors**; the host had the revived crewmate 0.02 m
  from where their machine had them.
- **PlayMode: 17/18** (`run_143709_235`, 3,384 s). The new edge-case test failed after its quit: with persistence off
  the reload is a new expedition, and the scenario checked a resume. Fixed and run alone: passed (`run_153527_398`).
- **Shots** in `M4_Screenshots/pass_1`: the reacher's face reads as a hollow in the hood, and the flare's light is red.
  Shot 01 doesn't show its figure: it is caught by the fallen truss behind the right-hand pews, a dim hood above them
  (pass 2).
- **Perf:** the capture above.
- The owner's save was restored after every run, same SHA-1.

**Open after pass 1:** no BLOCKER or MAJOR. Pass 2's review found that some of this pass's claims were wrong: the look
is not clamped where the drawn beam reads it, two R1-8 checks still can't fail, and the screen and shove checks never
tested R1-1 and R1-3 ([`M4_Pass_2_Critique.md`](M4_Pass_2_Critique.md)).
