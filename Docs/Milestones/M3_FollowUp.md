# Milestone 3, Follow-up: the Recorded Issues

The owner's request after the milestone closed (2026-11-09): "fix the issues", meaning the issues passes 1 and 2 had
recorded instead of fixing. Six were open; one more turned up on the way. Decisions D-137 to D-142, FixLog rows 155–162.

## Summary

| ID | Issue (where recorded) | Fix | Verified |
|---|---|---|---|
| R1-10 | The cabin's red release lever launched short of fuel or air without a word (since milestone 1) | The lever asks the helm's second confirmations: the first pull warns, the next within 8 s launches (D-139) | `airedge` |
| R1-4 | A killed process (not a quit) resumed from the last save's fuel and air, the launch's | The save is written every 10 s at sea, the file on a worker thread (D-138) | `chapelquit`, a sixth state |
| R1-5 | Where a diver breathes was the client's claim (its lead-boots flag) | The server works it out from the diver's position, the hull, the airlock's water and the sea (D-137) | EditMode; `coop` |
| P1-4 | The first-person sleeve's dark tears (pre-existing; the third-person body had them too) | The sleeve tucked inside the glove's rubber gauntlet, and the gauntlet's baked occlusion cleared (D-140) | Measured in Blender; the `wrist` shots |
| P2-1 | The strap's ends stood a few millimetres proud at the forearm's flanks | The strap round the round gauntlet, the gauge on the forearm bone centred on its axis (D-141) | The `wrist` bot's strap fit |
| P1-6, R2-5 | Two-machine co-op untested; a remote pilot's release of the helm | Tested on two processes: the editor hosts, the development build joins, on loopback and with a home connection's latency and loss (D-142) | `coop` and `cooplag`, 0 failed |
| New | Every co-op client logged "The port (127.0.0.1) is not a valid unsigned short value!" | The session forces the connection data it parsed itself | The client's log |

## R1-10: the release lever

The helm's hold-C launch warned when the tank couldn't make the round trip (milestone 1) or the banks couldn't cover
the dive (milestone 3), and launched on a second hold. The cabin's red release lever went straight to the undock.

**Fix.** The two warnings moved from the helm onto the vessel (`SubmarineVessel.LaunchCaution`), and both the helm and
the lever ask there. The lever's first pull shows the warning as a subtitle and buzzes; a second pull within 8 s
launches. A warning at either one counts at the other.

**Verified** (`airedge`, the sixth step now launches from the lever): "Air 40 bar, need 97. Pull the lever again to
launch." on the first pull, still clamped; the second pull launched her below the reserve, and the recall's three
blasts sounded once she was out.

## R1-4: a killed process

The save was written on every transaction and on a quit. Under way nothing is bought, so a killed process resumed from
the launch's save: D-134's trip home was charged from a full tank and full banks.

**Fix.**
- While a dive is under way the save is written every 10 seconds (`GameSession`). Ten seconds at sea is 1 m³ of the
  banks and a few litres of fuel.
- The write itself took 8 ms of a frame. Now only the serializing happens on the main thread (0.03 ms); the file is
  written on a worker (8.7 ms there).
- Every save takes a number, and a write never lands over a later one: a background write still on its way can't put
  back an older state than a transaction's save made after it.
- The storage was already atomic (a temporary file, then a replace).

**Verified** (`chapelquit`'s sixth state): 41 s under way, then the session closed with no closing save, as a kill
leaves it. The save written 7 s before held 116.00 m³ of air; the boat held 115.32 at the kill. The resume read the
save: 106.67 m³, which is 116.00 less the trip's 9.33, and the tank 199.3 L less the trip's 66. No fee, "Sailed home".

## R1-5: where a diver breathes

The server classed each diver by the owner's replicated lead-boots flag and its parenting, so a modified client could
claim the station's air at the ruin and never touch its bottle.

**Fix.** The server works it out itself, with the owner's own tests (D-137):
- the boat in the cradle: the station's air;
- aboard (parented to the boat and inside her hull or doorways): the boat's air, unless the flooded airlock covers the
  chest; parented but nowhere in her hull is a claim the server doesn't take;
- anywhere else: the sea where the chest is under water outside the station's swim column, the station's air where it
  isn't.

The rule is `AirModel.Source`, with an EditMode test. The position is still the owner's, as all movement is.

**Verified** on two processes (`coop`): a remote diver on the chapel's quay with the banks empty was on the bottle. Its
client then dropped the lead-boots flag ("claiming to be dry") for 3 s: the server kept it on the bottle, which fell
from 58.0 to 55.0 s. Under the old rule it would have refilled.

## P1-4: the sleeve's dark tears

**Cause.** The glove has a rubber gauntlet: a cone from 64 mm across its flared top, 13 cm up the forearm, to 50 mm at
the wrist, with a rolled rim. The generator meant it to go over the sleeve's end. But the suit's inflation and folds
left the sleeve at the cone's own radius over its whole span (the median within 3 mm), half inside and half out.
- On the left forearm, 309 vertices of the sleeve and the glove stood within 2 mm of the cone or outside it, up to
  15.6 mm out (294 on the right, up to 18.0 mm).
- So the rubber showed through the canvas in dark ragged patches, and the sleeve showed through the rubber. The
  third-person body had the same patches.

**Fix** (`build_diver_hd.tuck_into_gauntlets`, D-140). The function runs on the saved, baked diver as a new `tuck`
stage, and in the full build after the bake.
- Every sleeve vertex inside a cuff's span is drawn in under the cone, 4 mm inside it (up to 26 mm).
- The sleeve's overhang past the narrow end is folded back inside it.
- The glove's wrist is drawn in 3 mm inside the cone (up to 7 mm).
- Both then ride the forearm bone alone, as the cuff does, so no pose pushes them back out. The glove hands over to its
  own weights at the narrow end.
- It runs on every exported mesh (the three LODs, the first-person arms with their lining). Only the cuffs' vertices
  get new weights.

After it, no vertex stands within 2 mm of the cone or outside it, on any mesh. The triangle counts are unchanged.

**The bake.** Once bare, the rubber showed light ragged patches of the same shapes. The atlas was baked with the sleeve
over most of each cone, and its ambient occlusion (folded into the base colour and into the mask's AO channel) was dark
under the sleeve and light where the rubber poked through. `clear_gauntlet_ao` works on the cuffs' own texels only
(214,318 of them, 280 faces):
- it takes the baked occlusion out of the base colour and puts one even value back, the cuff's own most open rubber;
- it sets the AO channel to match;
- the rubber's grain, normals and roughness are untouched.

**Verified.** Blender stills of the forearm before and after, and the game's shots
([`M3_Screenshots/followup`](M3_Screenshots/followup)):
- `02b`, first person: the canvas goes in under the rolled rim, and the rubber is even;
- `02c` to `02e`: the gauntlet on the body as everyone else sees it.

## P2-1: the strap

Pass 1 fitted the strap as a 55.5 mm circle round the oval sleeve, so its ends stood proud at the forearm's flanks.
Under the band the forearm is now the gauntlet's round cone, so a band can fit all round.

**Fix** (D-141).
- **On the forearm bone.** The gauge rides the forearm bone, centred on the cone's axis. On the hand, the strap swung
  off the cone whenever the wrist bent.
- **The axis.** The axis and the wrist joint are read from a skinned mesh's bind poses, in the forearm's own frame. The
  elbow-to-wrist line runs a degree off the cone, which put the strap's middle 0.9 mm off it.
- **The strap.** 56 mm at its middle, 50 mm back from the wrist (the cone's 55 mm there, plus 1). It tapers with the
  cone, and the case tilts to sit flush (`build_wrist_gauge.py`; 962 triangles, as before).
- **The dial.** On the forearm it no longer turns with the hand's half of the forearm's twist. At 0° it faced 46° off the
  eye in the reading pose; on the hand it had faced 26°. It now sits 20° round the forearm from the back of the wrist:
  24° off the eye, with the case still on the back of the wrist for everyone else.

**Verified** (the `wrist` bot, in the reading pose). The strap-fit report now samples the surface across every triangle
under the band, since the cone has vertices only at its two rims.
- The first-person arms: the strap clears the gauntlet all round, 0.8 to 0.9 mm (model units), the closest 0.77.
- The body's LOD0 and LOD1 measure the same on the forearm. LOD2, the far one, has a decimated cone, 1–3 mm off the
  band, seen only at a distance.

## P1-6 and R2-5: co-op on two processes

The milestone's co-op paths had been checked only by reading: a remote diver's blackout seen by the server (R1-1), a
remote pilot's release of the helm (R2-5), the server's classing (R1-5), the tow counting only the crew at sea, the
recall subtitle's reach, and the sender checks.

**The test** (`coop`, D-142):
- The editor hosts and runs the bot.
- It starts the development build in `Builds/Win64` with `-client -ip 127.0.0.1 -port N -coopclient`, which joins over
  loopback as the second diver.
- `CoopClient` logs what that machine sees: its toasts, and its own diver as its owner knows it.
- The host moves the remote diver through DiverController's debug requests (development builds only). The owner carries
  them out with the game's own movement and requests.

**Result: 0 failed, 0 errors.**
- **Sender checks.** The remote diver's request to release the clamps from the station is refused, and so is its
  request to lift the anchor from the quay.
- **R1-5.** On the quay at empty the server keeps the remote diver on the bottle while its client claims to be dry.
- **The recall's reach.** The subtitle reaches the remote diver in the water.
- **R1-1.**
  - Alive in the flooded airlock's doorway, the remote diver holds the hatch open, and the host's anchor waits at
    Sealing.
  - Drowned there, the server knows it within 0.4 s, the body doesn't hold the hatch, and the hatch shuts and the
    anchor comes up in 3.8 s.
  - The remote machine shows the diver down, told "Your bottle's dry".
  - Home, the remote diver wakes in the station 3 s after docking and is told so.
- **R2-5 and the tow.**
  - The remote diver takes the helm over the network, 1.2 m from it.
  - With the host home in the station, the remote pilot's stale cabin runs out, and the server lets go of the helm.
  - On the remote machine the pilot is down and out of the seat. The banks' word reached the pilot aboard, not the host
    at home.
  - The whole crew at sea is down, so the station's tow brings her in (fee $127). The pilot wakes in the station.

**What it found:** the new item in the summary. Every co-op client logged "The port (127.0.0.1) is not a valid unsigned
short value!". Netcode's transport reads `-ip`'s value as the port when it starts, unless the connection data was
forced. The client still connected, on the address the session had already set. The session now forces the data it
parsed itself, and the error is gone from the client's log.

**With latency** (`cooplag`). Loopback alone has no latency, so the same scenario also runs through `LatencyRelay`, a UDP
relay in the bot that holds every datagram 40 ms each way, with 10 ms of jitter, and drops 2% of them, as a home
connection does. The client joins the relay's port.
- The round trip was 77 ms at the start and 91 ms at the end; the relay forwarded 2,731 datagrams and dropped 62.
- **0 failed, 0 errors**: every check above held.

**Not covered:** two real machines, and players. Milestone 6's done-when stands: a real two-machine session that
completes a dive with a tender.

## Performance

A development build captured on the same views as the milestone's final capture (PerfReport, "Milestone 3,
follow-up"):
- SetPass calls and draws match in every view (within one), and triangles are within 0.4k. The times are inside the
  machine's spread.
- 272 B/frame on Low in the dock view (267 at the milestone's end): Unity's `EventSystem` and the dash page, nothing
  from project code.
- The save at sea isn't in the capture's views. Its cost is measured in `chapelquit`: 0.03 ms on the main thread every
  10 s under way.

## Re-verification

- **Compile:** 0 errors (the two warnings predate the milestone).
- **EditMode: 103/103 + 5 explicit** (`run_012210_676`), with the new `Source_IsWorkedOutFromWhereTheDiverIs_…` test.
- **PlayMode: 16/16** (`run_012325_464`, 2,990 s).
- **All 16 bots, 0 failed, 0 errors**, each first time on the final code: `cooplag`, `coop`, station, edge, ui, views,
  hero, doors, diver, helm, chapel, chapeledge, `chapelquit` (six states), air, `airedge` and `wrist`. The runs on the
  way are in M3_AirBanks.md §6.
- The owner's save was restored after every run, same SHA-1.

**Still recorded:**
- the position each diver reports is its owner's, as all movement is (milestone 6's checks on client claims);
- two real machines and players (milestone 6); the relay stands in for the network between them;
- LOD2's decimated cuff is 1–3 mm off the strap, seen only at a distance.
