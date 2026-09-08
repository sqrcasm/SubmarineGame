# Historical milestone 1 verification record

Project: SubmarineGame. Editor: Unity 6000.5.9f1. Target: Windows x64. These are recorded September 6, 2026 results for the sources identified by the accompanying historical hashes, not verification of subsequent source edits. New stabilization and expedition runs are recorded separately.

See [`CurrentVerification.md`](CurrentVerification.md) for the stabilization and basic-expedition build, exact checks, source identity and remaining limits.

## Offline Play Mode

Assertion limits in these historical reports: the distant pickup did not independently prove nearby barrier rejection; airlock phase checks did not inspect actual hatches; a post-maneuver presentation sample did not continuously measure cabin stability. Depth changes and client piloting were not covered. Read the descriptions below within those limits.

**Passed** in the actual Unity editor using `Submarine > Verify offline in Play Mode`. The completed run took 39.39 seconds. The retained report is `Verification/offline-editor.txt`.

The run exercised player spawning, rejection of an out-of-range pickup, vessel translation and turning, station keeping, offline pause, absence of a listening network transport, both reserved airlock cycles, atomic frame changes with cleared velocity, external swimming, repeated single-player pickup attempts, cargo drop and re-pickup, and visible cabin storage. The report uses the shared test's wording for competing pickups; this offline run had only one actor. Actual two-actor contention is a separate LAN check.

No Unity Console errors or exceptions were returned after this completed run. Earlier failed passes exposed a lifecycle initialization issue (corrected) and a test waypoint intersecting the recovery platform (corrected). The platform correctly blocked movement.

`Images/TechnicalDive-cabin.png` is an actual Game View capture after the case was stored. It shows placeholder geometry, lighting and the prototype HUD; it is not a final-art target.

## Windows build and host/client verification

**Passed.** The recorded Windows Development build succeeded in 16.26 seconds with **0 errors and 0 warnings**. The initial uncached build reported warnings from the installed inference shaders and three warnings in the new code; the new-code warnings were corrected. Shader warnings can recur in a clean uncached build. That historical build result is retained in `Verification/build-result.txt`.

The standalone offline proof also passed (39.40 seconds), including no listening network transport and the full technical cargo recovery sequence. See `Verification/offline-player.txt`. Its gameplay code matches the final build; the subsequent change only added synchronization between the two test processes.

Two **separate real Unity player processes** connected over loopback UDP 7791 and passed the LAN proof: host 46.21 seconds, client 45.27 seconds. Reports are retained in `Verification/host-player.txt` and `Verification/client-player.txt`.

The host piloted while the client stood still and then walked 0.493 m in cabin coordinates. The client received vessel translation and yaw changes; one post-maneuver sample compared its displayed cabin-relative position with its state. Both peers stayed connected through airlock exit and cargo contention. Independent repeated pickup requests resulted in exactly one carrier and one initial cargo revision. **Client 1 won the pickup**, dropped and recovered the case, cycled back into the vessel and stored it; both peers observed the same stored state, revision and visible rack position. Host shutdown disconnected the client and exposed its session menu.

Earlier LAN proof passes exposed two test-driver issues: the walking assertion was too close to its waypoint tolerance, and the winning client began its drop test before the host finished checking the initial pickup. The final driver uses a wider movement margin and a report-file barrier between assertions. The barrier coordinates the test scripts only; all gameplay movement, interactions and shared state still travel through NGO/Unity Transport. Both reports must pass for the launcher to succeed.

The final standalone offline, host and client logs contained no matches for `Error`, `Exception` or `Warning`. The automated proof is not a substitute for subjective two-human playtesting or a network impairment test.

The saved scene was inspected in Unity: **293 components and 12 required scene/prefab object references, with zero missing**. See `Verification/scene-references.txt`. Source hashes are retained alongside the reports. The PowerShell launcher parsed successfully and `git diff --check` passed.

## Not yet verified

- Separate-computer LAN joining, internet/Relay joining, network loss/latency simulation, and four active human players.
- Subjective control feel with two humans, sustained multiplayer soak testing, or performance on defined target hardware.
- The later expedition, survival, creature, saving and progression milestones; these are not implemented in this scene.

## Relevant implementation reference

The installed NGO package source was inspected to match its serialization, connection approval and RPC APIs. Shared state uses server-written snapshots and owner-authorized input RPCs. See Unity's [NGO RPC reference](https://docs.unity.cn/Packages/com.unity.netcode.gameobjects%402.13/manual/advanced-topics/message-system/rpc.html) and [custom network serialization reference](https://docs.unity.cn/Packages/com.unity.netcode.gameobjects%402.13/manual/advanced-topics/serialization/inetworkserializable.html).
