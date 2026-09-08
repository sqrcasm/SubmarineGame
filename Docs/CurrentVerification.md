# Current stabilization and basic-expedition verification

Verified September 7, 2026, in Unity 6000.5.9f1 on Windows x64. Retained evidence is in [`Verification/Current-2026-09-07/`](Verification/Current-2026-09-07/). The earlier results in `Verification.md` are historical and should not be described as current build verification.

## Build and source identity

The tested Development player build succeeded in 10.00 seconds with **0 errors and 485 warnings** from the installed Unity inference shaders. A subsequent scene-only correction made the new dispatch sign face the cabin; that final build succeeded in **7.70 seconds, 0 errors, 485 warnings**. These vendor shader warnings remain unresolved. Earlier cached builds with zero warnings do not prove they were fixed.

`tested-source-and-build-hashes.json` records the runtime sources, runtime DLL, scene, crew prefab, prefab registry and proof launcher used for the gameplay runs. `final-source-and-build-hashes.json` records the delivered state. Comparison confirmed that **every runtime source and the built `Submarine.Technical.dll` are unchanged**. Only the scene hash changed for the visually inspected sign rotation. The final scene is saved, Unity is outside Play Mode, and it is not compiling. Build results are stored separately as `tested-build-result.txt` and `final-build-result.txt`.

## Actual runs

All **11 player reports passed**:

| Scenario | Offline | Host | Client | Rendering |
|---|---:|---:|---:|---|
| Original technical recovery, strengthened hatch/range assertions | 39.35 s | 45.96 s | 45.01 s | Headless |
| Focused stabilization | 33.54 s | 71.18 s | 70.34 s | Offline headless; host/client Direct3D12 |
| Client disconnect inside airlock while carrying cargo | — | 7.39 s | 6.39 s | Headless |
| Complete basic expedition | 60.67 s | 62.13 s | 61.20 s | Offline Direct3D12; host/client headless |

Every host/client scenario uses two separate real Unity processes over loopback UDP 7791. `player-log-scan.txt` records no matches for warning, error or exception in all 11 completed player logs. This log result concerns player execution, not the build's shader warnings.

### Airlock obstruction and recovery

At exactly `(18, -12, 17.6)`, yaw 0, the existing environment hull overlap test passed while the outgoing capsule overlapped **Keel outpost pier**. The proof invoked the inner panel through E, observed no ocean-frame transfer during the blocked cycle, observed draining, then checked a clear cabin landing, released reservation, closed outer hatch and reopened inner hatch. The local actor's notice named the pier. That actor then piloted forward, retried E at the panel, exited successfully and returned inside. Both peers checked the blocked-exit result in the network run.

Normal-cycle checks inspected hatch local positions and enabled colliders at a sample during cycling and after frame transfer. They also checked the reserved crew ID, incremented frame-transition counter and cleared velocity. They do not claim continuous hatch collision sampling throughout every frame of a cycle.

### Vessel and exposed diver

The host commanded forward translation and yaw rotation in separate fixtures near a stationary client diver. Both peers continuously sampled the authoritative capsule-axis distance to the hull envelope: minimum **0.3258 m** in translation and **0.3697 m** in rotation, above the **0.3 m capsule radius**. The fixtures asserted nonzero approach, limited total accepted motion, no diver displacement, and successful retreat. The envelope includes the authored hull's aft deck, side and ceiling edges. Cabin and airlock passengers are excluded from this collision response.

### Stronger interaction, presentation and disconnect proofs

- The baseline checks an out-of-range case. A separate within-range case behind the solid observation port verifies that the first ray hit is glass and that E leaves cargo unclaimed.
- Both host and client piloted translation, yaw and depth changes. Each peer recorded **405–406 LateUpdate presentation samples per maneuver**, with maximum cabin-relative position drift below **0.000006 m**. The original proof separately retained client walking while the host pilots. These are transform measurements with Direct3D12 active, not human judgements of smoothness or a performance benchmark.
- A client disconnected carrying cargo in the ocean. Separately, a client disconnected carrying it in a draining airlock. The host checked cargo ownership removal, reservation release, ready state and dry hatch positions, then reclaimed the case through E and used the airlock. No additional runtime disconnect fix was necessary: the existing cleanup passed these new checks.
- The original two-actor contention, drop/reclaim/storage and host-departure/client-menu checks passed again.

### Basic expedition

The offline actor piloted and dived. In the network run the host piloted and the client dived. Through gameplay controls and E interactions, both runs accepted the contract, traveled over 24 m from Keel, exited, swam to the authored wreck, picked up the case, returned through the airlock, stored it, piloted home and delivered it. No position fixtures or direct cargo/contract setters were used in these expedition runs.

Assertions rejected empty delivery and delivery away from Keel, confirmed connected crew were aboard at return, and confirmed repeated dispatch requests consumed one case and paid exactly **100 shared session credits**. Afterward, attempting to retrieve the delivered case left it delivered with the balance unchanged. This does not verify persistent saving; credits are intentionally session-only.

## Editor inspection and limits

The saved scene contained **307 components and 12 required scene/prefab references, none missing**. An actual Game View inspection checked the menu, offline start, objective, navigation HUD, credits and corrected sign. The main Console returned zero errors/warnings during the offline menu-start smoke check; Unity AI's `NoSubscription` entries were informational. The menu needs a sufficiently tall Game View to show all settings; the small docked editor view can clip its lower text. Maximize the Game tab for inspection. This UI inspection was not a full human expedition playtest.

Not established: separate-computer LAN; internet or Relay joining; injected latency, jitter or packet loss; four active humans; long-running soak behavior; subjective control feel; target-hardware performance; persistent rewards; or the horror vertical slice. Client movement remains host-simulated without prediction. Vessel collision is conservative and yaw-only, with a stop response rather than pushing/damage. Character-to-character movement collision, manual airlock locomotion and physical pier boarding remain deferred. The implemented underway-join rejection was not separately exercised by a third-player test.

During development, failed proof attempts exposed Windows report-sharing issues in the test harness. Shared file access and retryable monotonic checkpoints corrected that harness issue. The retained reports above are the completed passing runs. `git diff --check` passed; Git also emitted ordinary line-ending conversion notices.
