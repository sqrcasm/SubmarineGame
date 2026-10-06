# Decision Log

Every decision this unattended run made on the owner's behalf: what was decided, why, and what the fallback was.
Newest at the bottom.

## Phase A: critique

| # | Date | Decision | Why | Alternatives / fallback |
|---|---|---|---|---|
| D-01 | 2026-10-05 | **Branch `fix/playtest-pass` off `feature/starting-scene@fc7cfaa`.** The line-ending-only change to `ProjectSettings/Packages/com.unity.services.vivox/Settings.json` stays unstaged, as the previous session left it. | The pre-fix state is already committed, so everything stays revertible. | — |
| D-02 | 2026-10-05 | **Play through a scripted, input-driven bot instead of computer use.** | Computer-use tools aren't available in this session, and the owner declined desktop control on 2026-10-05 (memory). The bot presses real keys and moves a virtual mouse through the Input System, so it hits the same code a player does, unlike the old tests, which teleported and called `Interact()`. | The editor's `AgentBridge` drives play mode while the editor stays open (the owner opened it). |
| D-03 | 2026-10-05 | **The owner's save was moved aside**, not deleted, so the playtests start as a new player would: `%LOCALAPPDATA%Low/DefaultCompany/SubmarineGame/saves/expedition.json` → `expedition.json.user_backup_before_playtest`, plus a copy in the session scratchpad. The bot runs delete the fresh save before each scenario. | The bot's actions (purchases, undocks) would otherwise overwrite the owner's money and fuel, and the brief asks to play like a new player. | Restore at the end by renaming the backup back (noted in the final summary). |
| D-04 | 2026-10-05 | **"Unity MCP" is unavailable** (`unity-mcp` never connected). Use the in-repo `AgentBridge` plus batch tools. | The previous session found the same thing; the bridge works with the editor open. | — |
| D-05 | 2026-10-05 | **Blender MCP isn't in this session's tool list.** All Blender work runs as headless generator scripts (`blender -b --factory-startup -P`), never touching the owner's open Blender instance. | Reproducible, diffable, and doesn't disturb the open session. | — |
| D-06 | 2026-10-05 | **Figma:** the official Figma MCP is authenticated as handle "Xavier" with a *View* seat on a Starter team. File creation is tried in Pass C; if it is refused, the HTML mockup fallback is used. | The brief prefers Figma and allows the fallback. | Needs-attention item if Figma can't be written. |
| D-07 | 2026-10-05 | **Downloads allowed by the brief:** CC0 PBR textures (Poly Haven and ambientCG public APIs, no login), OFL fonts (the google/fonts GitHub repository), CC0 animation libraries only if downloadable without a login. Nothing is installed or executed from the internet; only data files (images, fonts, FBX/GLB) are fetched. | The brief explicitly asks for CC0 PBR sources and OFL fonts and forbids logins and purchases. | Procedural generation stays the fallback for anything gated. |
| D-08 | 2026-10-05 | **Severity scale:** BLOCKER = the core loop can't be completed. MAJOR = clearly broken or far below the bar. MINOR = noticeable. POLISH = small. | Matches the brief's scale. | — |
| D-09 | 2026-10-05 | **Hardware:** the only machine is an RTX 4070 SUPER desktop. Laptop numbers are *estimates* (Iris Xe ≈ 11×, GTX 1650 ≈ 6× the measured GPU ms, from `PerfReport.md`) and are labelled as such. | No target laptop is available. | Needs-attention item: run `-perfcapture` on real laptops. |
| D-10 | 2026-10-05 | **The previous session's style guide ("Brass & Abyss", semi-realistic steampunk) is superseded** by the brief's realistic AAA target. The originals stay: the Orthoceras and SCAPH source files are untouched, and replaced generated assets are archived in `Assets/Legacy/`. | The brief overrides the old style guide. | — |
