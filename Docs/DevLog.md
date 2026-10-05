# Dev Log: Starting Scene / Rest Station

Running log of what was done, what was decided, and why. Newest entries at the bottom of each phase.

## 2026-10-05 — Phase 0: Discovery

- Audited project read-only. Report: `Docs/ProjectAudit.md`; style guide: `Docs/StyleGuide.md`.
- Rendered both reference models headlessly in Blender (`Docs/Screenshots/Audit/`) and sampled their
  albedo palettes with k-means, so the style guide is data-driven.
- **License finding:** the Orthoceras sub is CC BY-NC 4.0 (verified on Sketchfab). The ground rules forbid
  NC assets. **Decision:** don't delete or modify it, but build an original drivable submarine in Blender in a
  compatible Victorian/steampunk style. The visual is a single child slot on the prefab, so it can be swapped.
- SCAPH (player) is Tripo-generated. Commercial rights depend on the Tripo plan, so it's flagged for the owner to confirm.
- **Decision:** keep the existing first-person NGO player design. Single-player runs as an auto-started host.
- **Decision:** new code goes in new files. Pure logic lives in a `SubGame.Core` asmdef (testable); scene glue
  stays in Assembly-CSharp beside the existing scripts so it can use `IInteractable`/`Player`.
- Branch `feature/starting-scene` created from `Xavier@74e5cdd`. The pre-existing `vivox/Settings.json` working-copy
  change is line endings only; left uncommitted.

## 2026-10-05 — Phase 1: Tooling

- **Blender:** the MCP add-on is connected (verified with a read-only scene query: Blender 5.2.0 LTS). Production assets are built
  by **idempotent Python generators run headless** (`blender -b --factory-startup -P <script>`), so every asset is
  reproducible from `Art/BlenderSource/scripts/`. The interactive MCP session is used for spot checks and previews only;
  the user's open Blender scene is never modified.
- **Unity MCP:** `unity-mcp` is configured to Unity's AI relay, but the editor-side AI Assistant package isn't installed in
  this project, so no bridge exists. The only connection file found was a stale one from a Multiplayer Play Mode clone.
  Installing the package wasn't worth it. **Fallback built:** `Assets/Scripts/Tools/Editor/AgentBridge/`, a small
  editor-only, file-based command channel (`Temp/AgentBridge/in|out`). It can refresh, compile, run `SubGame.*` static
  methods, play/stop, run tests, and capture compiler and console messages. It's editor-only, executes only `SubGame.*`
  types, and can be deleted at any time.
- Batch mode is impossible while the editor has the project open. The editor only auto-refreshes when focused, so the
  bridge's *first* compile was triggered with the **Visual Studio integration's UDP "Refresh" message** (port
  56000 + pid%1000 + 2), the same message VS sends on save. No window focus was stolen.
- Verified: the bridge compiles with 0 errors, and commands round-trip in < 1 s while Unity is in the background.

## 2026-10-05 — Core data & economy (SubGame.Core)

- The editor was closed mid-session, so the workflow switched to **Unity batch mode** (`-batchmode -executeMethod`,
  `-runTests`). It's faster and cleaner: ~12 s per no-recompile run, ~50 s with recompile. The AgentBridge stays for
  whenever the editor is open.
- `Assets/Scripts/Core` (asmdef `SubGame.Core`, no Assembly-CSharp dependency) holds:
  - ScriptableObject definitions: `ItemDefinition`, `UpgradeDefinition` (tiers of `StatModifier`s),
    `SubmarineStatsDefinition`, `DifficultyDefinition` (fuel cost, scrap value, monster aggression placeholder,
    hull damage, upgrade cost), `MapDefinition`, `WaterEnvironmentProfile` (depth curves), and `GameConfig` (the root registry).
  - `ExpeditionState`: a plain serializable run state (money, fuel, hull, upgrades, stores, cargo, difficulty, map)
    that's save-ready via `SaveSystem` (atomic JSON writes, version field for migrations).
  - `EconomyService`: every money rule (fuel with partial fills, scrap sale, supplies, upgrades, repairs, difficulty
    lock after launch, map selection), pure C#, run by the server.
  - `SubmarineStats` (base + owned-tier modifiers), `FuelModel`, `HullDamageModel`.
  - Probe interfaces so PlayMode tests in an asmdef can drive scene objects in Assembly-CSharp.
- **Design choice:** upgrade tiers *replace* rather than stack, so each tier row states its full effect.
- **Tests:** 21 EditMode tests (economy, upgrades, fuel, impact damage, save round-trip, volume band crossfade). All pass.
