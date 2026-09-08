# Submarine development plan

## Existing project

- Unity 6000.5.9f1; Windows; URP 17.5.0; Input System 1.20.0.
- Netcode for GameObjects 2.13.2, Unity Transport, Multiplayer Services/Relay, multiplayer play mode and test framework are installed.
- Existing SampleScene, player prefab, owner-driven player movement, network color/lever interactions, LAN/Relay UI, and a diver FBX are retained.
- Existing package/settings edits predate this milestone. No repository AGENTS.md was found.
- Unity additionally refreshed its network prefab registry, build-time URP settings, input preloads and package-generated settings while importing/building. SampleScene is retained. The original `Assets/Scripts/Player/Player.cs` was edited during Console stabilization: cursor input now uses the new Input System, and the project uses that input backend exclusively. The earlier claim that all original player scripts were untouched was incorrect.
- Keep the installed editor and URP. Keep NGO/Transport for host authority and transport-independent gameplay. No paid assets or new packages are needed for the technical prototype.

## Milestones

1. **Technical proof (implemented and stabilized):** offline simulation, LAN host/client, moving vessel, vessel-local walking, checked airlock transfers, exposed-diver hull protection, atomic cargo ownership and disconnect recovery. Historical results are in `Verification.md`; current evidence is in `CurrentVerification.md` and `Stabilization.md`.
2. **Basic expedition (implemented):** Keel dispatch contract, travel to the existing wreck, dive and recover the mission case, return and receive one 100-credit session reward. See `Expedition.md`. Saving and upgrades remain later work.
3. **Survival:** oxygen, readable depth limits, damage, repairs, compartment flooding, fair solo failure/recovery.
4. **Silt Stalker:** independent diver encounter with warnings, barriers, recovery and disengagement.
5. **Hullbreaker:** independent vessel encounter; then combine threats with solo-friendly timing.
6. **Progression and online:** campaign save, one capability upgrade, session readiness, Relay joining and separate internet verification.
7. **Representative visual target:** original industrial submarine, one authored region, original creature silhouettes, underwater lighting/audio and accessibility settings.

The playable scene is deliberately a greybox. The basic contract loop does not claim the full horror expedition, creatures, internet multiplayer, final art, persistent progression or a measured performance target. Define target hardware before performance acceptance.

## Architecture decision for milestone 1

The authority advances vessel and crew simulation. A crew snapshot includes its reference frame and position together: vessel-local for people aboard, world-space for divers. Rendering resolves local crew poses through the same displayed vessel transform. This avoids independent world-space interpolation making crew slide through a moving cabin. Clients send bounded controls and interaction requests; they do not write world positions or shared cargo state. Offline mode calls the same simulation directly without authentication or a listening transport.

No client movement prediction is included in this first LAN proof. Measure latency and add reconciliation before internet movement is considered finished. Airlock cycling uses a reserved chamber and an explicit timed transfer; manual chamber locomotion and pressure systems belong to later milestones.
