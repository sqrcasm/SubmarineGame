# Basic expedition: Keel recovery

Open `Assets/Submarine/Scenes/TechnicalDive.unity` in Unity 6000.5.9f1 and press Play, or run `Builds/TechnicalDive/TechnicalDive.exe`. The included scene, prefab and references are configured. Normal sessions now launch the basic expedition; the original technical sandbox remains available to the automated engineering proofs.

1. Choose **Start offline solo**, or host/join a LAN session. Assemble the crew before accepting the contract. You start aboard TERN at Keel's mooring, at depth 12 m; walking aboard from the pier is not implemented.
2. Find the green **Keel dispatch terminal** on the forward left cabin wall. Look at it and press **E** to accept the Lantern wreck recovery contract. The HUD shows the objective, destination distance/bearing/depth, your heading, and shared credits.
3. Use **E** at the dark helm console. **W/S** moves forward/reverse, **A/D** turns, **Space/Ctrl** changes depth. Travel toward the wreck. A clear approach is approximately `(0, -12, 25)`: stop short of the wreck and leave space around the aft hatch. **H** stops propulsion; **E** releases the helm.
4. Use the aft blue panel to cycle out. If the exit is obstructed, the airlock drains and returns you safely inside with an explanation. Reposition and retry. Swim around the hull toward the lit yellow survey case on the wreck's forward upper surface, approximately `(-12, -18.5, 36)`. Use **E** to carry it; **G** drops it.
5. Return via the blue exterior panel, then use **E** at the yellow cabin cargo rack to store the case. Bring every connected diver aboard.
6. Pilot back to Keel's mooring: within 6 m horizontally of `(0, -12, 0)`, within 2 m of its depth, and stopped. Use dispatch again to deliver the stored case and receive **100 shared crew credits**. Repeated delivery requests cannot pay again; the delivered case cannot be retrieved.

**Esc** opens the menu and pauses offline play. LAN simulation continues with the menu open. Sensitivity and FOV are adjustable. Choose **Leave and return to menu** to reset and replay. Credits are session-only; restarting does not preserve them.

## Authority and scope

The same authoritative simulation handles offline and host/client play. Clients request dispatch interactions through the existing owner-authorized action RPC; the server checks the interaction ray, dock position, vessel speed, airlock/crew readiness, cargo state and contract state. It consumes the case and marks the contract complete before another request can pay. Contract state and credits replicate to the crew. New connections are rejected while a contract is underway; the prototype has no reconnect/resume mechanism for an underway expedition. The remaining crew can recover a disconnected client's cargo.

This is one contract, one existing wreck, one tangible case and one reward. No monsters, survival resources, damage, repair, campaign save, upgrades, large-world expansion, or internet lobby/Relay integration were added. The mooring is a positional delivery check, not physical docking. Existing simple geometry and placeholder art remain.

## Repeat the expedition proofs

```powershell
powershell -ExecutionPolicy Bypass -File Tools/Run-TechnicalProof.ps1 -Mode offline -Suite expedition -Rendered
powershell -ExecutionPolicy Bypass -File Tools/Run-TechnicalProof.ps1 -Mode lan -Suite expedition
```

The offline actor pilots and dives. In the two-process loopback run, the host pilots and the client dives; both request delivery repeatedly. No position fixtures or direct cargo/contract setters are used in the expedition proof. It checks acceptance, actual travel, both airlock transfers, swimming to the wreck, case pickup and storage, rejection of empty delivery and delivery away from Keel, return with crew aboard, exactly one 100-credit payment, and refusal to retrieve a delivered case.

See `CurrentVerification.md` for retained final-build results, source hashes and limitations. These scripted runs do not establish internet joining, tolerance of latency/loss/jitter, human control feel, or performance.
