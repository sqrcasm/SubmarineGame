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
