# Asset Upgrade Log

Every asset replaced or refined in the playtest passes, with before and after numbers. The audit that ranks them is
`AssetAudit.md`.

**Originals.** Nothing original is deleted or overwritten:

- replaced assets move to `Assets/Legacy` with `git mv`;
- third-party source files (Orthoceras, SCAPH) stay where they were.

| # | Date | Asset | Before | After | Source and licence | Evidence |
|---|---|---|---|---|---|---|
| 1 | 2026-10-06 | 22 scanned PBR material sets (`Assets/Art/Textures/PBR`) | Procedural noise textures | See [1](#1-pbr-material-library) | Poly Haven and ambientCG, CC0 (`Credits.md`) | `Screenshots/graphics_before_after/*_after.jpg` |
| 2 | 2026-10-06 | Player diver (`Assets/Art/Characters/DiverHD`) | `SK_Diver`: SCAPH mesh, audit score 3 | See [2](#2-player-diver) | Mannequin and animation: Quaternius UAL 1 and 2, CC0. Suit, helmet, gear, bake and clips: project-generated (`build_diver_hd.py`, `diver_anim.py`) | `Screenshots/animation/clips_*.jpg`, `ingame_*.jpg`, `after/helm_05c_seated_thirdperson.jpg` |

## 1. PBR material library

| | |
|---|---|
| **Maps** | Each set is repacked at 1024² into three maps: base colour, OpenGL normal, and a mask (metallic, occlusion, height, smoothness). Some sets are re-hued. |
| **Materials** | `MaterialLibraryBuilder` wires the sets into the station, sub and prop materials. |
| **Commit** | `11a0693` |

## 2. Player diver

### Before

| Item | Value |
|---|---|
| Mesh | `SK_Diver`, the Tripo-generated SCAPH mesh: 10,202 triangles, one LOD |
| Material | One albedo-only 2K JPG with lighting baked in |
| Rig | 22 bones, no fingers |
| Clips | 17 procedural clips |
| Audit score | 3 |

### After

| Item | Value |
|---|---|
| Model | Mark V standard dress: a canvas suit with folds; a 12-bolt copper helmet with face and side ports, breastplate and gooseneck; rubber gloves with brass cuffs; lead boots; a weight belt with a knife; twin backpack cylinders and a hose |
| LODs | LOD0 40,786 triangles, LOD1 17,130, LOD2 5,710 |
| First-person arms | 12,279 triangles |
| Textures | 4K atlas: base colour, normal, and mask (metallic, occlusion, smoothness), baked in Cycles |
| Materials | Lit, plus transparent glass for the ports |
| Skeleton | UE-named Humanoid with fingers |
| Clips | 31 clips, all passing the animation gates |

### Original and remaining work

- **Original.** Kept in `Assets/Legacy/Characters/Diver`. The SCAPH source is untouched.
- **Open.** The D2 diver polish:
  - suit albedo under strong spot lights;
  - stain distribution;
  - two skin-weight artefacts (`AnimationReview.md`).
