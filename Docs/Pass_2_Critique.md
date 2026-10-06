# Pass 2 Critique: atmosphere, lighting and water, audio, animation, UI, storytelling

**Scope.** Same build and scene as Pass 1. This pass judges how the game looks and sounds, and finishes the two
performance decisions Pass 1 measured.

**Method.**
- **Walkthrough screenshots.** The scripted `-democapture` run of the Pass 1 build (`Docs/Screenshots/Demo`) and the
  PlayMode shots. The walkthrough now also covers the notices wall, the signage, and two exterior views of the sub
  under way with its headlights on.
- **Diagnostic captures.** One frame per suspect light, for the cockpit glare (`-diaglights`).
- **Loudness.** All 119 generated clips measured (`Art/AudioSource/measure_loudness.py`).
- **Profiles.** The Pass 1 performance capture and allocation profiles.
- **Feel test.** It ran again after every change; all metrics unchanged.

| # | Area | Severity | Issue (evidence) | Fix | Result |
|---|---|---|---|---|---|
| 1 | Lighting | High | **A sun in the cockpit.** At the helm a blinding hot spot sat on the console's top edge and washed out the view through the window (`06/08/09` in the Pass 1 walkthrough). A capture with `Light_Cockpit` off made it vanish (`06_Diag_NoLight_Cockpit`). Cause: the lamp's specular on brass with 0.70 smoothness on a fully metallic map, where every bevelled edge catches the light. Bloom (clamp 30, wide scatter) then grew the highlight into a disc. | Brass aged to smoothness ×0.8. Bloom clamp 30 → 8 on every profile. Interior bloom threshold 1.0 → 1.3, intensity 0.5 → 0.35, scatter 0.7 → 0.62. Cockpit lamp 10 → 8. (Moving the lamp forward was tried and reverted: it put the bulb itself in view.) | Helm shot 06 |
| 2 | Atmosphere | High | **Bioluminescence drew solid cyan squares** (`Station_FromBelow`). `Bioluminescence_float` sampled the glow texture's **red** channel, but `T_FX_Glow` keeps its falloff in **alpha** and its RGB is white, so every card was fully opaque. | Sample `.a`. | Soft glowing points (shots 10, 11) |
| 3 | Performance | Med | **The GPU Resident Drawer cost more than it saved.** Pass 1 measured it on Medium: +0.2 ms GPU, +0.1 ms CPU and about 190 B/frame of allocations for 40% fewer draw calls on a few hundred static props. | Off on every tier. BRG variants are stripped again ("keep if Entities Graphics"). | Medium GPU 0.56–0.65 ms (was 0.80–0.97); Lit variants 480 → **256** |
| 4 | Performance | Med | **A hidden light rendered shadows every frame.** The engine-room flicker bulb cast realtime point shadows (six faces) whenever it was in range, including from the hangar and open water, where it is sealed inside the hull: 180–340 shadow casters per frame. | It casts shadows only while the local player is aboard. | Shadow casters in the hangar views: 0 (was 180–340); Low hangar 235k → 143k triangles |
| 5 | Audio | Med | **The mix was set by guesswork.** Measured short-term loudness: the UI deny buzzer (about -14 dB) played louder than the hatch; the sonar ping, every 3.2 s under way, sat near the alarm; repair and upgrade jingles were 8 dB above UI clicks; and the "distant" threat cues played at about -11 dB with spatial blend 0.3–0.6, so they sounded close and directionless. | Data-driven mix. `measure_loudness.py` writes `loudness.json`. `AudioAssets` declares a target loudness per sound family and solves each sound's volume from the measurement, and the build logs every result. Threat cues are spatial (0.7–0.85) and sit at -20 to -22 dB. | Mix table in the build log; re-synthesizing a clip keeps its level |
| 6 | Animation | Med | **Seat transitions cut.** Sitting down at or leaving the helm moved the camera about 1 m (and reset the pitch) in one frame. | `CameraRig.BeginBlend`: a 0.45 s eased blend from the old pose, stored in the parent's space so it follows the moving sub. | Code (owner only) |
| 7 | Animation | Low | **The dock clamps moved like robots.** The hydraulic arms swung at constant speed and stopped dead. | Critically damped motion (`SmoothDamp`, 0.55 s): they ease off the hull and settle into place. | Code |
| 8 | UI | Med | **The HUD covered the instruments.** At the helm the sub readout panel sat over the depth gauge, and the funds corner sat over the speed gauge (`06_Helm_Docked`, Pass 1). | Seated, the panel moves to the top-left (on the dome frame) and the funds corner hides. | Shot 06 |
| 9 | UI | Low | **Crew funds were shown twice** while a terminal was open (`03`, `05`): once in the panel footer, once in the HUD corner. | The HUD corner hides while a modal is open. | Shots 03–05 |
| 10 | UI | Low | **Unity's default scrollbar** (white bar, arrow buttons) in the dark brass terminal UI (`05_Terminal_Workshop`). | A thin brass rail with no buttons, styled in USS. | Shot 05 |
| 11 | UI / instruments | Med | **The depth dial ran out before the map did.** It ended at 200 m, but the Drowned Foundry lies at 260 m, so the needle would peg mid-expedition. The dial faces also still read as white under the cockpit lamp. | 0–300 m dial (red from 250 m) and a matching `depthFullScale`. Faces 15% darker with half the emission. | Shot 06 |
| 12 | Materials | Med | **The leather read as cracked stone** (the pilot seat, bunks): about 3 cm Worley cells outlined by dark creases. | New generator: a 5 mm pebble grain (a periodic 64 px tile), soft one-directional folds, and polished wear on the high spots. | `T_Kit_Leather_*` |
| 13 | Storytelling | High | **The station had no human trace.** Nothing said who works here, what happened to earlier crews, or why the player should be afraid. | Notices kit (`build_notices.py`, one atlas, six props): the harbourmaster's warning ("If your lamps fail below three hundred metres, TURN BACK"), a MISSING poster for the submersible *Perseverance*, Marta's salvage rates ("NO BONES. NO EXCEPTIONS."), an expedition chalkboard matching the game's real maps and depths, a brass memorial naming lost subs (including *Perseverance*), and a torn page of the last crew's log on the sub's chart table ("Arnaud did not hear the second set."). | Shot 01b; the log page is aboard |
| 14 | Atmosphere | Low | **Marine snow followed the wrong camera.** It tracked the player camera even when the environment was evaluated for another one (captures, future spectator or cutscene cameras), so an exterior view had no snow. | `UnderwaterEnvironment.ViewCamera`; the snow follows it. | Shots 10, 11 |
| 15 | Atmosphere | Med | **Open water was a flat navy void.** Outside the headlight beams the hull, rocks and seabed disappeared into the fog (`Sub_OpenWater`, `11_Exterior_Seabed`). | Mid-depth ambient lifted about 25%. The abyss end of the gradient is unchanged, so deep water stays black. | Shots 10, 11 |
| 16 | Materials | Low | **Paper notices glowed white** under the cage lamp (first notices capture). | Aged paper albedo (0.64 instead of 0.80). | Shot 01b |
| 17 | Tooling | Low | **The Audio Mixer window was empty.** A mixer created from script has no group view, so the builder's view setup always failed ("Index was outside the bounds of the array") and the window showed no groups. | The builder creates the view first. | No warning in the content build |

## Results

Screenshots: `Docs/Screenshots/Demo_Pass2` (16 shots, the same walkthrough plus the notices, signage and exterior
views). Compare with `Docs/Screenshots/Demo` from Pass 1. The diagnostic frames for #1 came from a `-diaglights` run
during the pass. They aren't archived, but the run can be repeated with that flag.

**Performance** (same machine and settings as before; the full table is in `Docs/PerfReport.md`):

| | Pass 1 | Pass 2 |
|---|---|---|
| Lit `ForwardLit` variants (fragment) | 480 | **256** |
| Low GPU ms (hangar / dock / interior / open water) | 0.55 / 0.58 / 0.52 / 0.40 | 0.50 / 0.53 / 0.52 / 0.38 |
| Medium GPU ms | 0.84 / 0.97 / 0.80 / 0.42 | **0.55 / 0.65 / 0.66 / 0.40** |
| High GPU ms | 1.36 / 1.51 / 1.49 / 0.76 | **1.01 / 1.13 / 1.25 / 0.65** |
| Medium CPU main ms | 0.95–1.21 | 0.82–1.02 |
| Shadow casters, hangar views | 180 (Low), about 300 (Medium/High) | **0** |
| Low triangles, hangar view | 235k | 143k (the hidden point shadow map is gone) |
| Profiled allocations (Low / Medium) | 34 / 223 B/frame | **36 / 34 B/frame**, all from Unity's EventSystem (32 B) |
| Player build | 247 MB, 6 warnings | 253 MB (new atlases), 1 warning (team script) |

The GPU Resident Drawer is now off everywhere, so High submits more draw calls (up to 1,799, all through the SRP
Batcher). It is still about 0.35 ms faster on GPU and 0.3 ms faster on CPU main than with GRD.

**Feel:** the feel test passes with identical numbers (6.00 m/s top speed, 42 m turning circle, 2.6 m ballast
overshoot). Nothing in this pass changed handling.

**Verification:**
- PlayMode 5/5 and EditMode 22/22 pass.
- The `-democapture` walkthrough runs clean: no exceptions in the player log, gauges checked (depth 39 m, fuel 65%,
  hull 100%, speed 0).
- The only error-like line in the player log is Unity's own `Curl error 6: Could not resolve host:
  config.uca.cloud.unity3d.com` (the project isn't linked to Unity Cloud).

**Still rough after this pass:**
- The console rail still carries a warm highlight at the helm. It no longer covers the window, but a reflective-rail
  rethink (or a shaded lamp) would finish it.
- Open water is deliberately dark, but beyond the beams there's still little to look at. That needs the ruin and
  monster content, not more ambient light.
- The diver's own animations are only visible to other players. I didn't review them beyond the existing previews.
