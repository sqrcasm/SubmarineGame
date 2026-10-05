# Project Audit — SubmarineGame

*Phase 0, read-only discovery. Audited 2026-10-05 on branch `Xavier` @ `74e5cdd` ("import assets").
All work since is on `feature/starting-scene`.*

## 1. Engine, packages, settings

| Item | Value |
|---|---|
| Unity | **6000.5.9f1** (Unity 6.5), editor open on `Monster Test` |
| Render pipeline | **URP 17.5.0** (Render Graph only; compatibility mode no longer exists) |
| Shader Graph | 17.5 (bundled with URP) |
| Color space | **Linear** |
| Input | **New Input System 1.20** (`InputSystem_Actions.inputactions`, generated C# class), but *Active Input Handling = Both*. Code still calls legacy `Input.GetKey*` in `Player.HandleCursor` and `SubmarineController.Update`. |
| Networking | **Netcode for GameObjects 2.13.2**, Unity Transport, Relay + Authentication, Multiplayer Services 2.3.1, Vivox 16.11, Multiplayer Play Mode 2.0.2, Multiplayer Center quickstart (its `ClientNetworkTransform` is used by the player) |
| Other notable | AI Navigation 2.0.14 (NavMesh), glTFast 6.20 (imports the `.glb` models), Test Framework 1.7 (+ Performance), Timeline, Visual Scripting, uGUI 2.5 (TextMeshPro included; **TMP Essential Resources not imported**) |
| Editor plugins in Assets | `UModelerX-Hub` (precompiled editor DLL), `Blocks/` (Multiplayer Center session UI blocks), `TutorialInfo/` + `Readme.asset` (URP template leftovers) |
| Physics | Default PhysX, fixed step 0.02 s, collision matrix all-on; layers `Water(4) UI(5) Player(6) Submarine(7) Monster(8)` |
| Enter Play Mode | Options enabled, domain + scene reload ON (normal static behaviour) |
| Frame Timing Stats | **Off** (needed for GPU timings in players) |
| Build scenes | `Assets/Submarine/Scenes/TechnicalDive.unity` (**missing file**), `SampleScene`, `Submarine Test`, `Monster Test` |

### URP configuration

| | PC_RPAsset (in use) | Mobile_RPAsset (orphaned) |
|---|---|---|
| Quality level using it | `PC` (the **only** quality level) + Graphics default | none |
| Renderer | `PC_Renderer`: **Forward+**, native render pass, SSAO feature | `Mobile_Renderer`: Forward, no features |
| Depth / Opaque texture | **On / On** (nothing currently samples either) | Off / Off |
| HDR / MSAA / Render scale | On / off / 1.0, upscaler Auto | On / off / 0.8 |
| Main-light shadows | 2048, **4 cascades, 50 m**, soft shadows (high) | 1024, 1 cascade, hard |
| Additional lights | per-pixel, 4/object, shadows 2048 atlas | per-pixel, no shadows |
| SRP Batcher / dynamic batching | On / off | On / off |
| GPU Resident Drawer | Disabled | Disabled |
| Light probes | Light Probe Groups (legacy) | same |
| Volume profile | `DefaultVolumeProfile` (template stack incl. Bloom, Tonemapping, Film Grain, Motion Blur, Lens Flare, SMH, etc.) | same |

**URP 17.5 features available in this version** (verified in the package source): Forward+ / Deferred+,
Full Screen Pass Renderer Feature, Decal Renderer Feature (DBuffer + Screen Space), SSAO, Screen Space
Shadows, Render Objects, **GPU Resident Drawer** (BatchRendererGroup), **STP** and **FSR 1** upscaling
(plus the newer upscaler framework), **Adaptive Probe Volumes** (incl. scenarios and streaming),
LOD cross-fade, Mesh LOD, Light Layers / rendering layers, Light cookies, data-driven and screen-space
lens flares, on-tile post-processing, and a new **Surface Cache GI** renderer feature.

## 2. Folder structure (Assets, 46 MB)

```
Art/Characters/ADS_Diver.fbx        procedural diver from an earlier session (3,148 tris), unused
Art/Submarine/SCAPH.glb             the player model (see 3)
Art/Submarine/orthoceras_*.glb      the submarine model (see 3) + its AnimatorController
Interaction System/                 IInteractable, PlayerInteractor, NetworkLever, Interactable (colour test)
Scripts/Player/                     Player, GameInput, SubmarineController, SubmarinePassengerCarrier, SubmarineSpawner
Scripts/Net/                        NetworkUI (OnGUI LAN/Relay menu), RelayManager, NetworkDebug, Player.prefab, Submarine.prefab
Scripts/Monster/                    GazeMonster (look-to-freeze), RoamMonster (NetcodeMonster: patrol/chase NavMesh AI), spawners, prefabs
Scripts/{Cargo,Core,Interact,Ship,Tools,UI}/   empty folders (planned structure; reused below)
Water&swim/                         WaterScript (swim trigger volume), WaterMaterialProto (transparent URP Lit)
Scenes/                             SampleScene, Submarine Test, Monster Test (+ baked NavMesh)
_Recovery/                          three Unity crash-recovery scenes committed to git
Settings/                           URP assets/renderers, volume profiles
Blocks/, TutorialInfo/, UModelerX-Hub/   third-party / template content
```

`ArtSource/` (outside Assets) holds `ADS_Diver.blend` + its generator script.

## 3. Imported art

### Player: `SCAPH.glb` (used by `Scripts/Net/Player.prefab`)
- Classic hard-hat diver: brass Mark V-style helmet, canvas suit, leather harness and belt, knee pads, lead boots, backpack. **AI-generated (Tripo)**, single mesh, **10,202 tris / 6,264 verts**, one material, **one 4096² JPEG albedo** (11 MB; no normal/roughness maps; lighting partly painted in).
- Scale: mesh is 1.0 unit tall inside a node scaled ×4.343; the prefab overrides the scale to **2.0 → 2.0 m tall**. Pivot between the feet (good). Faces +Z in Unity. **A-pose** (arms ~40° down), clean symmetric silhouette, good for rigging.
- **Not rigged, no Animator, no avatar.** The CharacterController is 2.0 m × 0.5 m radius, camera at 1.8 m (first-person).
- Glb lives in `Art/Submarine/` (misfiled); glTFast importer, so no Humanoid import is possible from the glb as-is.

### Submarine: `orthoceras_-_steampunk_abyssal_cruiser.glb`
- Sketchfab, by Red Kaiser. **License: CC Attribution-NonCommercial 4.0** (embedded in the file and confirmed on the
  [Sketchfab page](https://sketchfab.com/3d-models/orthoceras-steampunk-abyssal-cruiser-1d3278516cad4f28a9d2d46fe823304d):
  "made available for free non-commercial use"). **⚠ It cannot ship in a commercial game.**
- **98,968 tris** in 4 meshes: body 19k, parts 61k (emissive), propeller 15k (has a `Propeller_action` spin clip), harpoon gun 4k.
  3 materials, **10 × 2048² PNG textures** (albedo/ORM/normal/emission), `KHR_materials_specular` (unsupported, glTFast warns).
- ~85 m long at import scale; placed at 0.5 scale (~42 m) in `Monster Test`. **Exterior shell only:** no interior, and no
  separable doors, windows or hatches.
- Not yet used by the drivable `Submarine.prefab`, which is a greybox of 11 cubes + 1 sphere.

### Others
- `ADS_Diver.fbx`: my earlier procedural diver (3,148 tris), not referenced by any prefab. Left as is.

## 4. Gameplay that exists

| System | State / notes |
|---|---|
| Player (`Player.cs`) | First-person CharacterController, NGO owner-driven via `ClientNetworkTransform` (local space). Walk, jump, mouse look, cursor lock; swimming with drag and a "rope" ascend/descend. `HandleSwimOut` resets `jumpHeight` to 0.6 instead of the initial 1.2. `Update` early-outs on `!IsOwner`, so the player only works when a NetworkManager is running (host). |
| Interaction | `IInteractable { Interact(ulong clientId); GetInteractionPrompt(); }`. `PlayerInteractor` raycasts on the Interact action and sends a `ServerRpc`, and the server calls `Interact`. No on-screen prompt UI. |
| Submarine (`SubmarineController`) | Server-authoritative; the driver is seated via interaction. Movement **sets velocity directly** (no inertia/buoyancy); old-Input keys for vertical; `GetInteractionPrompt()` **throws NotImplementedException**; `Debug.Log` **every frame** on clients. |
| Moving platform (`SubmarinePassengerCarrier`) | Trigger re-parents players to the sub and snaps idle players to a stored local position. Jitter-prone: CharacterController sweeps against colliders at the physics pose while the parent transform is interpolated. |
| Monsters | `GazeMonster` (freezes when watched) and `NetcodeMonster` (patrol/chase/search NavMesh AI with jumpscare RPCs). |
| Network UI | OnGUI LAN/Relay host/join menu; Relay via Unity Services. |
| Economy / items / UI / save | **None yet.** |

## 5. Risks & recommendations

1. **License blockers for a commercial release.** The Orthoceras sub is NC-only, and SCAPH depends on the Tripo plan it was generated on
   ([Tripo: free-plan outputs are not cleared for commercial use](https://www.tripo3d.ai/help/privacy-policy/how-to-use-tripo-models-commercially)).
   → The drivable sub uses a new, original model (Blender). The Orthoceras file stays untouched for prototyping.
   SCAPH stays the player, pending your confirmation of the plan.
2. `.glb` is not covered by LFS in `.gitattributes`, so 44 MB of binaries are now in plain git history. Recommend adding `*.glb lfs` before the next model import (history isn't rewritten).
3. One quality level only; the URP asset is configured above the laptop target (4 cascades, soft shadows, opaque+depth textures, 2K additional shadow atlas).
4. Missing build scene `Assets/Submarine/Scenes/TechnicalDive.unity`.
5. Texture budgets: the SCAPH 4K albedo (≈21 MB in VRAM as BC7) should be capped at 2K.
6. TMP Essential Resources missing (TMP text renders nothing without them).
7. `Interactable` uses `renderer.material` (per-instance material copies break SRP Batcher batching), and there's minor log spam in several scripts.

## 6. Decisions taken from this audit

- New work goes in **new files/prefabs**; existing scripts, prefabs and scenes are reused or copied, never rewritten.
  The `IInteractable` contract and NGO host/client model are kept, so new interactables work with the team's code.
- Pure, testable logic lives in a `SubGame.Core` assembly (`Assets/Scripts/Core`, asmdef). MonoBehaviour/NetworkBehaviour
  glue stays in Assembly-CSharp next to the existing code (`Scripts/Ship`, `Scripts/Interact`, `Scripts/Cargo`, `Scripts/UI`, `Scripts/Tools`).
- The existing first-person design is kept; the player gets a full-body rig for other players and for the shadow.
- Single-player runs as an auto-started **host**, so everything stays multiplayer-ready.
- Blender sources go in `Art/BlenderSource/` (repo root, outside `Assets/`), per the brief. The older `ArtSource/` is left as is.
