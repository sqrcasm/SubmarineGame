# Milestone 1 engineering sandbox

The normal scene now launches the basic expedition described in `Expedition.md`. The original moving-vessel/cargo sandbox remains available through the opt-in proof driver. Its test case starts behind the submarine; the expedition case starts at the wreck. These are separate scenarios using the same movement, airlock and cargo implementation.

Build with **Submarine > Build Windows technical player**, then run:

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Run-TechnicalProof.ps1 -Mode offline
powershell -ExecutionPolicy Bypass -File Tools/Run-TechnicalProof.ps1 -Mode lan
```

For the original offline proof in the editor, use **Submarine > Verify offline in Play Mode** while outside Play Mode. It opens the configured scene and writes `Logs/TechnicalDive/offline-editor.txt`. Exit Play Mode after completion. The command-line driver activates only with explicit proof flags; its implementation and fixture methods are excluded from non-Development players.

The launcher writes to `Logs/TechnicalDive/technical/`. LAN mode uses two real Unity processes over loopback UDP 7791. Its controls and interactions use the same bounded inputs and owner-authorized action RPCs as keyboard input. Files coordinate proof checkpoints only. Both reports must pass.

The baseline covers distant pickup rejection, host piloting, client standing and walking aboard, airlock frame changes and actual hatch positions, swimming, competing cargo pickup, drop/reclaim, storage and host-disconnect handling. `Stabilization.md` describes the additional nearby-barrier, blocked-exit, both-pilot presentation sampling, stationary-diver collision and client-disconnect cases. `CurrentVerification.md` identifies the current build and retained reports; `Verification.md` preserves historical results and the limits of the original assertions.

The generated scene can be rebuilt with **Submarine > Build or rebuild technical scene**. This replaces that generated scene and its generated assets; save custom scene work under another name first. SampleScene and the original prototype remain available. `Assets/Scripts/Player/Player.cs` was changed during Console stabilization to use the new Input System for cursor controls; the original scripts were not all untouched.

Direct LAN use may require permitting the player through the local firewall. No firewall rules are changed by this work. The retained Relay prototype in SampleScene is not an internet joining solution for this scene. No separate-computer LAN, internet/Relay, latency/loss/jitter, four-human, subjective human playtest or target-hardware performance claim is made.
