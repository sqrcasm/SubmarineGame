# Milestone 1 stabilization

The September 6 results in `Verification.md` and `Verification/` are historical. This pass uses separate reports and source hashes so a recorded build cannot be mistaken for verification of later changes.

## Changes

- Airlock transfer checks the full destination capsule immediately before changing the crew reference frame. Terrain and exposed crew can obstruct the exit. A blocked outgoing cycle keeps the diver in the sealed chamber, drains, returns them to a checked dry-deck position, names the obstruction, and releases the reservation. The cabin-side fallback also checks clearance. If every cabin landing is obstructed by future geometry, the chamber stays sealed and retries; manual chamber movement is still outside this milestone.
- Vessel motion explicitly checks server-owned ocean-frame crew capsules against an envelope covering the authored hull. Translation and yaw rotation use a bounded surface-travel margin between samples. Obstruction stops both translation and rotation, clears vessel velocity, and notifies the pilot. Motion away from the diver remains possible. Cabin and airlock crew do not participate in this test, so passengers do not block their vessel. This is a conservative stop response, not diver damage or physical pushing.
- The original cargo proof now distinguishes distant interaction rejection and checks the actual hatch transforms and enabled colliders on each cycle. A separate fixture puts a nearby case behind solid observation glass and verifies both the blocked sightline and unchanged cargo state after E.
- Development-only fixtures place the vessel and crew for reproducible edge cases. They are authority-only local methods, have no RPC, and are excluded from non-Development players. The tested movement, piloting, pickup, and airlock operations use the same controls and action requests as gameplay. Shutdown calls deliberately reproduce connection loss.
- Continuous LateUpdate samples measure cabin-relative displayed crew positions while each pilot translates, turns, and changes depth. Graphics-enabled runs identify the actual graphics backend in the report. These measurements inspect presentation transforms; they are not a human judgement of visual smoothness.
- Disconnect checks cover a client carrying cargo in the ocean and a separate client carrying cargo inside a cycling airlock. The remaining host must reclaim the case through E and use the airlock again.

## Repeat

Before the expedition implementation, the stabilized Windows build passed: offline stabilization (33.56 s), graphics-enabled host/client stabilization (70.55 / 69.55 s), and separate airlock-disconnect recovery (7.29 / 6.29 s). Continuous cabin sampling recorded 403–407 samples per maneuver with maximum local presentation error below 0.000006 m. Minimum sampled capsule-axis distance to the hull was 0.3258 m for translation and 0.3697 m for rotation, above the 0.3 m capsule radius. The five stabilization player logs had no warning/error/exception matches. These intermediate reports and the tested runtime DLL/source hashes are retained in `Verification/Stabilization-2026-09-07/`; the technical baseline reports in that folder precede the final hull-envelope refinement. Final integrated-build reruns are recorded in `CurrentVerification.md`.

Build with **Submarine > Build Windows technical player**, then run:

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Run-TechnicalProof.ps1 -Mode offline
powershell -ExecutionPolicy Bypass -File Tools/Run-TechnicalProof.ps1 -Mode lan
powershell -ExecutionPolicy Bypass -File Tools/Run-TechnicalProof.ps1 -Mode offline -Suite stabilization
powershell -ExecutionPolicy Bypass -File Tools/Run-TechnicalProof.ps1 -Mode lan -Suite stabilization -Rendered
powershell -ExecutionPolicy Bypass -File Tools/Run-TechnicalProof.ps1 -Mode lan -Suite airlock-disconnect
```

Run network suites sequentially: they share loopback UDP 7791. Reports are in `Logs/TechnicalDive/<suite>/` (with `-rendered` for graphics-enabled runs). Test reports coordinate monotonic checkpoints using shared file access; gameplay state still travels through NGO. Both peers must pass.

## Limits

This is a small authored greybox. No claim is made for separate-computer LAN, internet/Relay, injected latency/loss/jitter, four active humans, subjective two-human playtesting, long-running soak tests, or performance on target hardware. Capsule collision uses a conservative yaw-only vessel envelope; pitching, rolling, physical pushing and character-to-character movement collision are deferred. Unity's installed inference package can emit shader warnings on an uncached build; a cached clean build does not establish that those vendor warnings are fixed.
