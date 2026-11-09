# Character Animation Research: Weight, Feel and Free Sources

**Date:** 2026-10-05. **Branch:** `fix/playtest-pass`. **Scope:** research only; no animation files were downloaded.

**Character.** A hard-hat diver: brass helmet locked onto a breastplate, canvas suit, lead boots. The rig is a 22-bone,
Mixamo-named Humanoid with 17 procedural clips. The local player sees the world in first person; co-op peers see the
full body.

**Units.** spm = steps per minute (one step = one foot contact); p-p = peak-to-peak; DS = double support (both feet
down); RM = root motion; speeds are in m/s.

**Current state, read from code.**

- Walk clip: 1.20 m/s at 109 spm, 0.66 m step, 62% stance.
- Run clip: 2.92 m/s at 167 spm, 40% stance.
- `DiverController`: walk 1.6 m/s, sprint 3.2 m/s, acceleration 9 m/s².
- `CameraRig`: bob 2.8 cm p-p vertical and 3.2 cm p-p lateral, ±0.5° roll; field of view (FOV) 72° vertical (≈ 104°
  horizontal at 16:9).

Section 4.12 lists the gaps this research exposes.

---

## 1. Summary of principles

1. **Match the human gait clock.** Adults prefer 1.10–1.65 m/s, with energy cost lowest near 1.23 m/s. Cadence is
   106 spm at 1.12 m/s, 114 at 1.34 and 122 at 1.56. Between 0.8 and 1.8 m/s people go faster by lengthening the
   stride, not by stepping faster, so match speed with stride (blend position, warping) before playback rate.
2. **Walk and run are different gaits: switch, don't blend.** A walk is 60% stance (two 10% DS windows) and 40%
   swing. A jog at 2–3.6 m/s is 37–46% stance at 160–174 spm, with 6–7.7 cm vertical oscillation. The switch comes
   near 140 spm, or Froude ≈ 0.5, which is about 2.0 m/s for a 0.80 m leg. Unity blend trees need foot contacts at the
   same normalized time.
3. **Weight lives where the mass is.**
   - Each kg added to a foot cuts walking step frequency by 2.5–3%. Trunk mass lengthens stance and DS instead (+65%
     body mass gave +26% DS and +5% duty factor).
   - A Mark V rig weighs about 86–93 kg (190–204 lb): about 25 kg of helmet and breastplate, about 8 kg per boot,
     38 kg of belt and 14 kg of dress.
   - Diver target: 0.9–1.2 m/s, 80–95 spm, 25–30% DS, low foot clearance, a short "grounded" jog instead of a run.
4. **Walks vault, runs compress.** In a walk the centre of mass is highest at mid-stance and lowest at DS, just after
   heel strike. In a run it is lowest at mid-stance. Hips, head and the first-person camera must share this phase.
5. **Momentum means a predictable delay, not input lag.** Humans reach steady speed after about 2 steps. For Honor
   accepted ≈ 1 m stops and aimed to be "predictable". RDR2 responds after ≈ 11 frames (3–6 in comparable games) and
   was called sluggish. React within about 3 frames; put the weight in acceleration and start/stop clips.
6. **Do not stretch clips.** Time-scale by +10% / −20% at most (Clavet). Beyond that, add clips or warp the stride;
   Paragon reached up to 60%.
7. **Planted feet sell weight.** Lock the toe, drop the pelvis to the lowest foot, rotate feet to the ground normal.
   Research calls > 2.5 cm of movement within 5 cm of the ground "skating"; section 6 is stricter.
8. **Transitions must keep velocity.** ≈ 0.2 s crossfades are "normal". Gears of War 4's inertialization adds a
   decaying quintic offset that matches pose and velocity, never overshoots, and costs 60% less than a blend. Re-enter
   the walk cycle on the matching foot.
9. **Turn in place with hysteresis (ALS).** Start a turn when the yaw offset passes 45°, after a delay of up to
   0.75 s. Use a 180° clip above 130°. Suppress turns while the camera yaws faster than 50°/s.
10. **Layer instead of multiplying clips.** Use base locomotion, a masked upper-body action layer, an additive
    breathing/fear layer, then procedural IK and aim.
11. **Secondary motion goes last and is driven by animation.** Uncharted 4's physics layer only worked once animation
    drove the physics: "Players tend to prefer responsiveness over reality." Overgrowth got fluid motion from 13
    keyframes plus procedural physics.
12. **Heads hold a fixation point.** Vertical head motion runs at step frequency (1.4–2.5 Hz) and lateral motion at
    half that. Above 1.2 m/s, head pitch compensates to aim about 0.8–1 m ahead. Studies report 2–9 cm of vertical
    travel and 1.5–8.5° of pitch.
13. **First-person motion must be optional.** Offer sliders for bob, shake and FOV, and a toggle for blur. Guidelines
    suggest a default FOV of about 90° on PC and 60° on TV. In tight interiors, shake should rotate rather than
    translate.
14. **State lives in posture.** RE2 slows the player at Caution and Danger. Dead Space (2023) drives heart rate,
    breathing and line delivery from stress, fatigue, oxygen and health. People pitch the head down in the dark.
    Alien: Isolation's Alien never looks "rushed".
15. **Smooth means minimum jerk.** Human motion minimises jerk, which gives bell-shaped velocity profiles. Measure
    smoothness with dimensionless jerk or SPARC, and never ship cusps in camera curves.

---

## 2. Findings by game and talk

### 2.1 Naughty Dog: The Last of Us Part I and II, Uncharted 4

- **The Last of Us (2013).** The GDC 2014 melee talk covered animation syncing and the hybrid gunplay-melee design,
  alongside the Ellie buddy-AI talk. Animation was designed together with the systems
  ([Naughty Dog](https://www.naughtydog.com/blog/2014_naughty_dog_gdc_talks_and_the_last_of_us_accolades)).
- **The Last of Us Part II (2020).** Naughty Dog switched to motion matching, used mainly for locomotion and also for
  traversal, melee and cover. The abstract describes "initial joy, later frustration and ultimate fear": the data and
  tooling are expensive
  ([GDC Vault](https://gdcvault.com/play/1027118/Motion-Matching-in-The-Last),
  [Naughty Dog](https://www.naughtydog.com/blog/naughty_dog_at_gdc_2021)).
- **Uncharted 4 (2016).** A "more grounded" Drake; a reach mechanic for hand placement, with slower, shakier climbs on
  small holds; full-body IK and physics "fill in the nuances"; 60+ ammo-pickup variants, up from 2; pose-matched
  combat transitions
  ([Game Informer](https://www.gameinformer.com/b/features/archive/2015/01/23/how-uncharted-4-is-taking-game-technology-to-the-next-level.aspx)).
  Michal Mach's physics layer worked only once animation drove it
  ([Naughty Dog GDC 2017](https://naughtydog.com/blog/naughty_dog_gdc_2017)).
- **For us:** action variants, IK hand placement, animation-driven physics. Adopt motion matching's principles, not
  the system: predicted trajectory, pose/phase-matched transitions, IK cleanup. We have 17 clips, not hours of mocap.

### 2.2 Red Dead Redemption 2

- **Deliberate weight.** Interactions are tied to long animations (looting, doors, pickups), which slows the game's
  pace on purpose
  ([3DVF](https://3dvf.com/actualite-24987-red-dead-redemption-2-animations-jeu-analysees-html/)).
- **The cost.** Dan Lowe (Motive) measured frames from input to response
  ([Mein-MMO](https://mein-mmo.de/en/red-dead-redemption-2-experte-steuerung-traege,288771)). RDR2's 11 frames is
  ≥ 330 ms at 30 fps.

  | Game | Frames to respond |
  |---|---|
  | RDR2 | 11 |
  | Uncharted: The Lost Legacy | 6 |
  | Assassin's Creed Odyssey | 4 |
  | Spider-Man | 3 |
  | Destiny 2 | 1 |

- **For us:** weight belongs in acceleration, foot plants and start/stop clips, never in latency. Make interactions
  interruptible after their contact frame.

### 2.3 God of War (2018) and Ragnarök

- **God of War (2018).** Kratos got more human proportions so the close, continuous camera could carry emotion, and his
  walk became "dynamic, strong, and grounded". The mocap share flipped from about 10% to about 90%
  ([GameRevolution](https://www.gamerevolution.com/features/513433-god-of-war-mature-kratos-sony-santa-monica),
  [GDC Vault](https://gdcvault.com/play/1025836/Animation-Bootcamp-God-of-War)).
- **Ragnarök.** Actors and martial artists ground the motion, and sequences are blocked with design before detail is
  added ([La Tercera](https://www.latercera.com/mouse/una-conversacion-con-bruno-velazquez-director-de-animacion-de-god-of-war-ragnarok-no-hay-nada-que-dejamos-fuera/),
  [GDC Vault](https://gdcvault.com/play/1028940/Animation-Summit-Animation-in-God)).
- **For us:** a close camera punishes exaggeration, and heavy does not mean slow motion.

### 2.4 Horror: Alien: Isolation, Dead Space (2023), Resident Evil 2/4

- **Alien: Isolation.** The team chose first person because it "felt like Alien"
  ([Game Developer](https://gamedeveloper.com/design/how-creative-assembly-brought-fear-to-i-alien-isolation-i-)).
  - Animator Simon Ridge: too much sway looked human, too much tiptoe looked like Nosferatu, and too much plod looked
    like a T-Rex.
  - A slow, awkward gait "unfurls" into fast, low movement, never "rushed or flustered"
    ([PlayStation Blog](https://blog.playstation.com/archive/2014/10/07/creative-assembly-brought-iconic-monster-life-alien-isolation)).
- **Dead Space (2023).** The A.L.I.V.E. system sets heart rate, breathing and how lines are delivered (Normal, Fatigued,
  Injured) from combat intensity, scares, exhaustion, oxygen and health
  ([Gameranx](https://gameranx.com/updates/id/292765/article/isaacs-dialogue-will-change-depending-on-how-tired-he-is-in-dead-space-remake/)).
- **Resident Evil 2/4.**
  - RE ENGINE has procedural animation and motion matching. RE2 used motion retargeting and character synchronization
    for paired grabs and bites ([GameAnim](https://www.gameanim.com/2019/11/16/capcoms-re-engine-animation-features/)).
  - Zombies react to hits and lose limbs in real time
    ([Wikipedia](https://en.wikipedia.org/wiki/Resident_Evil_2_(2019_video_game))).
  - The player slows at Caution and is "very slow" at Danger
    ([GameWith](https://gamewith.net/residentevil2/article/show/3735)).
- **For us:** a single stress/exertion/injury value should drive the gait set, speed, breathing additive and helmet
  audio. Our monster should look calm and in control.

### 2.5 First-person bodies: Metro Exodus and Subnautica

- **Metro.** The gas mask, first aid and battery charging each have a unique hand animation. The watch is the filter
  timer, and can replace the HUD entirely
  ([GamersDecide](https://gamersdecide.com/articles/why-metro-exodus-provides-immersive-experience),
  [Game Developer](https://www.gamedeveloper.com/design/user-interface-design-in-video-games)).
- **Subnautica.**
  - Charlie Cleveland names the core underwater problems: slow movement, a largely blue world, slow projectiles, and
    movement that is hard to gate
    ([Vice](https://www.vice.com/en/article/qkvy47/there-arent-many-underwater-games-but-subnautica-proves-thats-a-mistake)).
  - The design leverages player fears
    ([GDC Vault](https://www.gdcvault.com/play/1025745/The-Design-of-Subnautica)).
- **Unity practice.** Put the camera on a pivot at the head that the controller rotates, not on the animated head bone,
  and hide the head with culling
  ([Unity Discussions](https://discussions.unity.com/t/proper-cinemachine-camera-placement-on-full-body-first-person-model/1590365)).
- **For us:** keep "full body minus head", so co-op peers see the same animation, and add visible hand actions such as
  gauge checks and valve turns.

### 2.6 Technique talks

- **Motion matching: Clavet, For Honor**
  ([GDC Vault](https://gdcvault.com/play/1022985/Motion-Matching-and-The-Road),
  [GameAnim notes](https://www.gameanim.com/?p=13538),
  [Game Developer](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)).
  - Picks the mocap frame matching current pose plus planned trajectory, then blends briefly. The capture follows a
    "dance card" of starts, stops, circles, 45–180° planted turns and strafes.
  - Also the source of the ≈ 15 cm root clamp (section 4.6), the ≈ 1 m stop, the +10%/−20% time-scale limit, toe
    locking and hips pulled to the lowest foot.
- **Paragon, UE5 and Lyra.** Paragon used "reverse root motion" to world markers for starts, stops and pivots, stride
  warping up to 60%, ground-normal foot IK and hip springs (same roundup). UE orientation warping defaults to 90°
  ([Epic](https://dev.epicgames.com/documentation/en-us/unreal-engine/pose-warping-in-unreal-engine)). Lyra
  distance-matches starts, stops and lands, offsets root yaw for turn in place, and blends layers per bone
  ([Lyra](https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine)).
- **Inertialization: Bollo, Gears of War 4**
  ([SIGGRAPH 2017](https://history.siggraph.org/wp-content/uploads/2022/09/2017-Talks-Bollo_High-Performance-Animation-in-Gears-of-War-4.pdf),
  [GDC 2018](https://www.gdcvault.com/play/1025165/Inertialization)).
  Cut to the target, add a quintic offset curve whose initial acceleration prevents overshoot; 12 µs against 30 µs
  for a blend. Foot phase on re-entry comes from the left foot's position relative to the right, along velocity.
- **Daniel Holden.** Learned motion matching swaps stored data for networks
  ([page](https://theorangeduck.com/page/learned-motion-matching)). Half-life springs handle smoothing, prediction and
  inertialization ([Spring-It-On](https://theorangeduck.com/page/spring-roll-call)). He calls ≈ 0.2 s a normal blend
  ([Dead Blending](https://theorangeduck.com/page/dead-blending)). Code-driven displacement gives control and root
  motion gives realism; hybrids clamp the drift, which matters for netcode
  ([Code vs Data](https://theorangeduck.com/page/code-vs-data-driven-displacement)).
- **Rosen, Overgrowth.** Fluid motion from 13 keyframes; physics first, animation on top
  ([Game Developer](https://gamedeveloper.com/design/video-an-indie-approach-to-procedural-animation),
  [Unity thread](https://discussions.unity.com/t/an-indie-approach-to-procedural-animation-gdc-video-talk/538228)).
- **Bereznyak, IK Rig.** Runtime pose adaptation to terrain, props (weight, usage) and character stats such as tired
  or wounded ([GDC Vault](https://www.gdcvault.com/play/1022984/IK-Rig-Procedural-Pose)).
- **Unity Animation Rigging.** These constraints run as Animation Jobs after the Animator
  ([constraints](https://docs.unity3d.com/Packages/com.unity.animation.rigging@1.3/manual/ConstraintComponents.html)):
  - Two Bone IK: target, hint, weights.
  - Multi-Aim: weighted sources, limits per axis.
  - Damped Transform: 0–1 damping on position and rotation.

### 2.7 Research on human movement and cameras

- **Head motion while walking.**
  - Hirasaki 1999: head translation runs at 1.4 Hz at 0.6 m/s and 2.5 Hz at 2.2 m/s; between 0.8 and 1.8 m/s the
    stride lengthens while frequency holds near 2.0 Hz; above 1.2 m/s pitch cancels translation
    ([abstract](https://europepmc.org/article/MED/10442403)).
  - Borg 2015: vertical motion at step frequency, lateral at stride frequency, fixation point ≈ 0.8 m ahead
    ([PLoS ONE](https://doi.org/10.1371/journal.pone.0129902)).
  - NASA review: 2–9 cm of vertical travel and 1.5–8.5° of pitch
    ([NTRS](https://ntrs.nasa.gov/api/citations/20080026154/downloads/20080026154.pdf)).
  - Pozzo 1990: 1–25 cm across tasks with the head within 20° of level; energy at 0.4–3.5 Hz with harmonics to
    6–8 Hz; the head pitches down in darkness ([abstract](https://europepmc.org/article/MED/2257917)).
- **Camera motion and sickness.**
  - Terziman 2013: players could perceive camera motion tuned to the gait and to the character's weight and fatigue
    ([abstract](https://europepmc.org/article/MED/23428450)).
  - de Vries 2007: narrow and wide FOVs both sicken; here the screen-matched FOV was worst
    ([VIMS](https://www.ieda.ust.hk/dfaculty/so/pdf/Pages89-95-VIMS2007.pdf)).
  - Eiserloh: smoothing and shake ([GDC Vault](https://gdcvault.com/play/1023557/Math-for-Game-Programmers-Juicing)).
  - Quake: bob = 0.02 × speed on a fixed 0.6 s cycle, clamped to −7…+4 units, not tied to footfalls
    ([view.c](https://raw.githubusercontent.com/id-Software/Quake/master/WinQuake/view.c)).
- **Accessibility.**
  - Game Accessibility Guidelines (GAG): adjustable FOV, 90° default on PC and 60° on TV
    ([GAG](https://gameaccessibilityguidelines.com/if-the-game-uses-field-of-view-3d-engine-only-set-an-appropriate-default-for-the-expected-viewing-environment/));
    toggles for bob, shake and blur
    ([GAG](https://gameaccessibilityguidelines.com/avoid-or-provide-option-to-disable-any-difference-between-controller-movement-and-camera-movement/)).
  - Xbox Accessibility Guideline (XAG) 117: adjustable shake, bob and blur. Examples: Halo Infinite 0–100%, The Elder
    Scrolls Online head-bob intensity, Minecraft FOV to 110°
    ([XAG 117](https://devdocs.xbox.com/gaming/accessibility/xbox-accessibility-guidelines/117)).
- **Smoothness.**
  - Flash & Hogan 1985: humans minimise jerk ([abstract](https://europepmc.org/article/MED/4020415)).
  - Hogan & Sternad 2009: use dimensionless jerk ([abstract](https://europepmc.org/article/MED/19892658)).
  - Balasubramanian 2015: SPARC, which also works for rhythmic motion
    ([abstract](https://europepmc.org/article/MED/26651329)).

---

## 3. Measurable targets

Rows marked **Design** are our proposals derived from the data. They are not published standards; tune them in
playtests.

| # | Metric | Target / range | Source / basis |
|---|---|---|---|
| 1 | Preferred walk speed, adults | 1.10–1.65 m/s; energy optimum ≈ 1.23 m/s | [Wikipedia: Preferred walking speed](https://en.wikipedia.org/wiki/Preferred_walking_speed) |
| 2 | **Diver walk speed** | 0.9–1.2 m/s, default 1.1. Author the walk clip at this speed. | Design, from rows 4 and 6 |
| 3 | Walk cadence vs speed | 96 spm at 0.89 m/s, 106 at 1.12, 114 at 1.34, 122 at 1.56, 129 at 1.79 | [CADENCE-Adults](https://europepmc.org/article/PMC/PMC6337834), Table 2 (n = 76) |
| 4 | **Diver walk cadence** | 80–95 spm | Design: −2.5 to −3% per kg per foot ([JEB 2026](https://doi.org/10.1242/jeb.252161)) × 8 kg boots ([Mark V](https://diversinstitute.edu/programs/suit-up/mark-v)), extrapolated linearly |
| 5 | Step length vs speed | 0.63 m at 1.12 m/s, 0.71 at 1.34, 0.77 at 1.56 | Derived from row 3 |
| 6 | Walk phases | 60% stance (DS 10% + 10%), 40% swing. **Diver DS 25–30%.** | [Wikipedia: Bipedal gait cycle](https://en.wikipedia.org/wiki/Bipedal_gait_cycle); +26% DS at +65% mass (JEB 2026) |
| 7 | Walk-to-jog switch | ≈ 140 spm, or Froude 0.5 (≈ 2.0 m/s for a 0.80 m leg). Do not blend walk into run below it. | CADENCE-Adults; [Froude number](https://en.wikipedia.org/wiki/Froude_number); [Unity blend trees](https://docs.unity3d.com/Manual/class-BlendTree.html) |
| 8 | Jog/run | 160–174 spm at 2.0–3.6 m/s. Stance 46% → 37%. Stride 1.46 → 2.50 m. Vertical oscillation 6–7.7 cm. | [Running reference values 2026](https://doi.org/10.3390/jfmk11030350) |
| 9 | **Diver jog** | 2.2–2.8 m/s at 150–165 spm; stance ≥ 45%; vertical 4–6 cm | Design, from rows 4 and 8 |
| 10 | Gait start | Steady speed after about 2 steps (≈ 1.2–1.4 s at 85–100 spm) | [Gait initiation 2025](https://doi.org/10.1159/000547017) |
| 11 | Stopping distance | ≤ 0.5 m from a walk; ≤ 1.0 m from a jog | Clavet ≈ 1 m ([GameAnim](https://www.gameanim.com/?p=13538)) |
| 12 | Input to first visible motion | ≤ 3 frames at 60 fps (≈ 50 ms); never more than 6 | [Dan Lowe's frame counts](https://mein-mmo.de/en/red-dead-redemption-2-experte-steuerung-traege,288771) |
| 13 | **Controller acceleration** | 2.5–4 m/s² up, 3–5 m/s² down; the start clip sells the ramp | Design. Current: 9 m/s². |
| 14 | Playback-rate window | 0.8–1.1 × the authored speed | Clavet |
| 15 | Stride warp | ±30% routinely, 60% maximum | Paragon ([Game Developer](https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016)) |
| 16 | Blend-parameter damping | `SetFloat` dampTime 0.10–0.15 s (current: 0.12) | [Unity](https://docs.unity3d.com/ScriptReference/Animator.SetFloat.html) |
| 17 | Crossfade length | 0.15–0.25 s within locomotion; ≈ 0.1 s into reactions; 0.3–0.5 s into and out of seated or swim | Holden ≈ 0.2 s ([Dead Blending](https://theorangeduck.com/page/dead-blending)); design |
| 18 | Inertialization | 0.15–0.3 s, velocity-matched, no overshoot | [Bollo](https://history.siggraph.org/wp-content/uploads/2022/09/2017-Talks-Bollo_High-Performance-Animation-in-Gears-of-War-4.pdf); [Holden](https://theorangeduck.com/page/spring-roll-call) |
| 19 | Turn in place | Trigger above 45–60° of offset after ≤ 0.75 s. 180° clip above 130°. Suppress while yaw rate > 50°/s. Clip turn rate ≈ 90°/s. | [ALS](https://raw.githubusercontent.com/dyanikoglu/ALS-Community/main/Source/ALSV4_CPP/Public/Library/ALSAnimationStructLibrary.h); [Kevin Iglesias](https://kevdev.itch.io/basic-motions-free) |
| 20 | Orientation warp | Up to ±90° before switching clip | [UE pose warping](https://dev.epicgames.com/documentation/en-us/unreal-engine/pose-warping-in-unreal-engine) |
| 21 | Planted-foot drift in game | ≤ 1 cm per contact at a walk, ≤ 2 cm at a jog. Research "skate" flag: > 2.5 cm of movement within 5 cm of the ground. | [Karunratanakul 2023](https://arxiv.org/html/2305.12577v3); [Kovar 2002](https://research.cs.wisc.edu/graphics/Gallery/kovar.vol/Cleanup) |
| 22 | Bob frequency | Vertical = step frequency (1.3–1.6 Hz for the diver; humans 1.4–2.5 Hz). Lateral = half. | [Hirasaki](https://europepmc.org/article/MED/10442403); [Borg](https://doi.org/10.1371/journal.pone.0129902) |
| 23 | Bob amplitude | Vertical 2–3 cm p-p walking, 4–5 cm jogging. Lateral 1.5–2.5 cm p-p. Roll ≤ 1°. Scales with speed. | [NASA](https://ntrs.nasa.gov/api/citations/20080026154/downloads/20080026154.pdf) (2–9 cm); row 8; design |
| 24 | Bob phase | Walk: lowest within ±40 ms of heel strike, highest at mid-stance. Jog: lowest at mid-stance. | [Wikipedia: Walking](https://en.wikipedia.org/wiki/Walking) |
| 25 | Gaze-stabilising pitch | atan(Δy / D), with D = look distance clamped to 0.8–5 m | Fixation point 0.8–1 m (Hirasaki, Borg) |
| 26 | Landing dip | 2–3 cm for a step-down, 5–8 cm for a 1 m drop, clamped at 10 cm. Peak at 0.08–0.12 s, recover over 0.3–0.4 s. ζ 0.9–1.0. | Design. Current ζ ≈ 0.59. |
| 27 | Camera shake | Rotation ≤ 2–3°; translation ≤ 1 cm indoors; trauma² falloff; 0–100% slider | [Eiserloh](https://gdcvault.com/play/1023557/Math-for-Game-Programmers-Juicing); [XAG 117](https://devdocs.xbox.com/gaming/accessibility/xbox-accessibility-guidelines/117) |
| 28 | Field of view | Default ≈ 90° horizontal on PC (≈ 59° vertical at 16:9). Slider 70–110°. Sprint boost ≤ +4°. | [GAG](https://gameaccessibilityguidelines.com/if-the-game-uses-field-of-view-3d-engine-only-set-an-appropriate-default-for-the-expected-viewing-environment/); XAG 117 |
| 29 | Jerk reference | A 3 cm p-p bob at 2 Hz peaks at 2.4 m/s² acceleration and ≈ 30 m/s³ jerk. Flag spikes above 2× that. | Derived: A(2πf)² and A(2πf)³ ([Flash & Hogan](https://europepmc.org/article/MED/4020415)) |
| 30 | Breathing additive | 12–20 breaths/min at rest, 25–40 under exertion or fear; chest ±0.5–1.5° | Design (the resting rate is the clinical norm) |

---

## 4. Techniques and how we apply them in Unity

### 4.1 Architecture

```
INPUT (owner) / replicated NetMove + NetFlags (peers)
   v
DiverController (CharacterController: displacement is code-driven)
   desired velocity -> critically damped spring (half-life 0.15-0.25 s), accel 2.5-4 m/s2
   v  planar velocity relative to the deck, flags
Gait model: gait (walk/jog), cadence, stride, PHASE 0..1 (locomotion normalized time or contact curves)
   +--> Footstep SFX and bubbles (contact events)
   +--> CameraRig (owner): bob(phase), landing spring, shake, FOV, settings sliders
   v
Animator (Humanoid)
 L0 Base (Override, IK Pass)
    Grounded: Idle(+fidgets) -> Start L/R -> Loco 2D Freeform (MoveX/MoveY in m/s:
              walk ring 1.1, side/back 0.8, jog 2.4) -> Stop L/R; TurnInPlace +-90/180; Land
    Air:      JumpStart -> Fall -> Land soft/hard
    Swim:     idle <-> forward (1D)
    Seated:   SitDown -> Helm idle -> StandUp
 L1 Upper body (Override, mask spine+arms): Interact (button/lever/wheel/hatch), PickUp, Carry, Flinch
 L2 Additive (mask spine/chest/shoulders): breathing, fear, exertion, deck-balance lean
   v
Animation Rigging (RigBuilder, runs after the Animator)
   Foot IK (2x TwoBoneIK + pelvis offset) -> torso MultiAim -> hand TwoBoneIK
   -> Damped Transform (air hose, belt weights)
```

### 4.2 Locomotion

- **Author clips at the speeds the controller uses.** In the blend tree, use "Compute Thresholds → Velocity X/Z" so
  that blend positions are in m/s, with one idle at (0, 0)
  ([1D](https://docs.unity3d.com/Manual/BlendTree-1DBlending.html),
  [2D](https://docs.unity3d.com/Manual/BlendTree-2DBlending.html)).
- **Keep `MotionSpeed` between 0.8 and 1.1, and switch gaits at about 2.0 m/s.**
  - Blended clips need the left foot down at normalized time 0.0 and the right at 0.5.
  - Quaternius v3.0 already starts every 8-direction clip on the left foot.
- **Mirror left/right variants** with the Humanoid Mirror option
  ([clip settings](https://docs.unity3d.com/Manual/class-AnimationClip.html)).
- **Allow for the suit's bulk.** Retargeted feet will be too close together: add 3–5 cm per side through an IK
  offset, plus a 10–15° arm-abduction additive so the arms clear the breastplate and belt weights.

### 4.3 Starts, stops and turns

- **Starts and stops:** one clip per lead foot, 0.6–1.2 s each. Distance-match stops as Lyra does, by driving the state's
  **Motion Time** parameter from the remaining distance ([Unity](https://docs.unity3d.com/Manual/class-State.html)).
- **Turn in place:** use row 19's thresholds with 90° and 180° clips. While idle, a visual child counter-rotates against
  the capsule; when the turn plays, the body catching up with the camera itself adds weight.
- **Reversals while moving (135–180°):** use a pivot clip. The cheap fallback is decelerate, turn, start.

### 4.4 Transitions

- **Use Fixed Duration.** On locomotion transitions, set Interruption Source to "Current State then Next State" and
  turn on Ordered Interruption, so jump, flinch and land can cut in. Only one-shots should rely on Has Exit Time
  ([Unity](https://docs.unity3d.com/Manual/class-Transition.html)).
- **Re-enter locomotion on the matching foot (Bollo):** compute the foot phase from the feet's positions, then call
  `CrossFadeInFixedTime(state, 0.2, layer, fixedTimeOffset)`
  ([API](https://docs.unity3d.com/ScriptReference/Animator.CrossFadeInFixedTime.html)).
- **If pops survive tuning,** write Bollo's offset decay as a custom Animation Rigging job. Record each bone's offset
  and velocity at the transition, then decay them with a quintic over 0.2 s or a critically damped spring.

### 4.5 Foot IK, pelvis and the moving submarine

- **Feet.** Turn on Humanoid Foot IK on locomotion states. In `OnAnimatorIK`, sphere-cast (r = 0.05 m for grating)
  1.0 m down from 0.5 m above each foot, and place the foot at hit + ankle height, aligned to the normal up to 25°
  ([IK](https://docs.unity3d.com/Manual/InverseKinematics.html)).
- **Pelvis.** Offset = min(left Δ, right Δ): down with a 0.05 s half-life, up with 0.1 s. IK weights come from
  `FootL`/`FootR` contact curves. Lock the toe in deck space while planted; release at heel-off or past 2 cm.
- **Moving submarine.** Raycasts and locks live in submarine space. Move the submarine and the player in the same
  loop: update mode Normal if the submarine moves in Update, Fixed if it is a Rigidbody
  ([AnimatorUpdateMode](https://docs.unity3d.com/ScriptReference/AnimatorUpdateMode.html)). Animate from deck-relative
  velocity (`LocalPlanarVelocity`). On deck tilt, add a 30–50% counter-lean damped over 0.3 s and widen the stance.

### 4.6 Root motion policy

- **Default:** displacement is code-driven through the `CharacterController`. It is predictable and network-friendly
  (Holden), and the animation supplies only the pose.
- **Use root motion only for:** turn in place, distance-matched stops, climbs and ladders, sitting at and leaving the
  helm, and hatches.
  - Apply it through `OnAnimatorMove` → `CharacterController.Move`, clamped to within 15 cm of the simulation
    (Clavet) ([OnAnimatorMove](https://docs.unity3d.com/ScriptReference/MonoBehaviour.OnAnimatorMove.html)).
  - Use `MatchTarget` for contact points. It works on the base layer only and requires `applyRootMotion`
    ([MatchTarget](https://docs.unity3d.com/ScriptReference/Animator.MatchTarget.html)).
- **Quaternius ships both RM and in-place clips:** choose per clip with "Bake Into Pose"
  ([root motion](https://docs.unity3d.com/Manual/RootMotion.html)).

### 4.7 Look-at with a helmet locked to the breastplate

- The Mark V bonnet locks onto the breastplate and the head turns inside it, so the visible "look" must come from the
  torso: MultiAim on Spine, Chest and UpperChest (weights 0.25, 0.35, 0.4), total yaw ±70°, pitch ±35°, damped over
  0.15–0.25 s
  ([Multi-Aim](https://docs.unity3d.com/Packages/com.unity.animation.rigging@1.3/manual/constraints/MultiAimConstraint.html)).
- Peers aim at the replicated camera yaw and pitch; the owner's torso follows camera yaw with a lag; idle divers look
  at interactables within 3 m.

### 4.8 Hands, carrying and the helm

- **Hand IK.** Two Bone IK per arm on the lever, valve or hatch-wheel grip, hint at the elbow. Weight rises 0 → 1
  between 25% and 40% of the clip, holds, then releases
  ([Two Bone IK](https://docs.unity3d.com/Packages/com.unity.animation.rigging@1.3/manual/constraints/TwoBoneIKConstraint.html));
  wheels rotate the target. Align the approach so IK corrects less than 10–15 cm, or it looks rubbery.
- **Carrying.** An upper-body carry pose with hand IK on the grips; lean back 2–5° and lose 10–25% of speed, scaled
  by mass. UAL2's `WALK_CARRY` is the reference.
- **Helm.** A seated idle with hand IK on the controls and an additive lean.
- **Follow-through.** Put a Damped Transform on the hose and belt weights, with low weights so animation leads physics.

### 4.9 Breathing, fear and injury

- **Breathing:** an additive clip whose speed follows breath rate and whose weight follows stress.
- **Fear:** shoulders up, chin down (Pozzo), shorter steps and more torso glances. References: 100STYLE `InTheDark`
  and `Followed`.
- **Injury:** 100STYLE `LimpLeft` and `LimpRight`, with speed reduced by 15–30% (as in RE2).
- **One value drives it all:** a single stress/exertion/oxygen/health value, in the spirit of A.L.I.V.E., drives
  posture, helmet breathing audio and camera intensity.

### 4.10 First-person camera and full body

- **Pivot.** The camera sits on a pivot that the controller rotates, not on the head bone.
- **Bob.** Drive the bob from the boots' gait phase, with `p = 0` at heel strike.
  - Vertical: `y = -A*(1+cos(2πp))/2`. It is smooth, lowest at contact and highest at mid-stance.
  - Optional boot impact: −0.3 A over a 60 ms raised cosine.
  - Lateral: `x = B*sin(2π·p_stride)`.
  - Add the row 25 pitch.
- **Landing.** Use a critically damped spring (c = 2√k), or compress fast and recover slowly.
- **Shake.** Mostly rotation, so the near clip plane stays out of walls.
- **Settings.** Bob, shake and landing dip as 0–100% sliders, plus FOV. A "Reduce motion" preset sets bob to 0%, shake
  to 25% and dip to 50%.

### 4.11 Networking

- **Locomotion:** every peer derives it from replicated velocity, so no parameters are sent.
- **One-shots:** sent by RPC. With `NetworkAnimator`, server authority makes the owner lag one round trip, owner
  authority makes peers lag one round trip, and triggers reach only already-connected clients (Netcode for
  GameObjects 2.13.2 docs, `networkanimator.md`).
- **IK and look-at:** computed locally from replicated targets.

### 4.12 Gaps in the current build

These come from reading the code, not from a playtest.

1. **The default walk is a walk/run blend.** The controller walks at 1.6 m/s but the walk clip is 1.2 m/s, so forward
   walking blends 23% into the run (radius 1.23). That mixes a 62%-stance walk with a 40%-stance run below the gait
   switch.
2. **The start is too fast.** At 9 m/s² the diver reaches walk speed in 0.18 s; a human takes about 2 steps
   (≈ 1.2 s).
3. **The bob drifts and has the wrong shape.**
   - The bob uses a fixed 0.72 m step and the footstep audio a 0.68–1.05 m step. The animated boots step 0.66 m at
     1.2 m/s, or about 0.8 m (estimated from the weighted cycle length) in the default 1.6 m/s walk/run blend. So the bob drifts against the boots by about 1 step
     every 8–12, and the audio by about 1 every 20–35.
   - `-|sin|` puts the velocity cusp at the top of the arc and the smooth trough mid-step: the inverse of walking.
4. **The landing spring overshoots.** k = 140 and c = 14 give ζ ≈ 0.59: 10% overshoot, ≈ 0.57 s to settle, and up to
   ≈ 8.5 cm of dip. The comment says "critically damped", which needs c ≈ 23.7.
5. **Shake translates up to 3.5 cm** in interiors 1–3 m wide.
6. **There are no bob, shake or FOV settings.** `BaseFov` is never set.
7. **Transitions cannot be interrupted:** `AnimatorBuilder` sets `InterruptionSource.None` on every transition.
8. **Footsteps come from a distance accumulator,** not from contact events.

---

## 5. Free animation sources

### 5.1 Evaluation

Licenses and download flows were checked on the official pages on 2026-10-05.

**Recommended**

| Source | License | Login? | Free content relevant to us | Skeleton / notes |
|---|---|---|---|---|
| **Quaternius Universal Animation Library (UAL1), Standard** | CC0 1.0 ([pack](https://quaternius.com/packs/universalanimationlibrary.html)) | **No:** itch.io "No thanks, just take me to the downloads" ([purchase](https://quaternius.itch.io/universal-animation-library/purchase)); [OpenGameArt](https://opengameart.org/content/universal-animation-library) zip may be older | 45 of 120+ clips (the library spans 8-direction walk/jog, sprint, push, crawl, swim, sit, death); free list shown only as an image. v3.0 (June 2026): RM and in-place, left-foot-synced 8-direction steps; 30 fps. FBX/GLB, 15 MB, 4.9/5 (135 ratings). | Universal humanoid, "compatible with... Mixamo"; imports as Humanoid. A review reports UpperChest over-bending ([Godot store](https://store.godotengine.org/asset/quaternius/universal-animation-library/)). **Primary.** |
| **Quaternius UAL2, Standard** | CC0 | **No** ([itch.io](https://quaternius.itch.io/universal-animation-library-2), [OpenGameArt](https://opengameart.org/content/universal-animation-library-2)) | 42 clips, incl. `CHEST_OPEN`, `CLIMBUP_1M`, `KNOCKBACK(_RM)`, `WALK_CARRY`, `IDLE_LANTERN`, `IDLE_RAIL`, `LAYTOIDLE`, `CONSUME`, `NINJAJUMP_*`, `SLIDE_*`, melee/farming/zombie sets; 17 MB; RM since v2.0. | Same rig. **Primary** for interactions, carry, climb, knockback. |
| **100STYLE** (Mason et al.) | **CC BY 4.0**, attribution required ([page](https://www.ianxmason.com/100style/)) | **No:** per-style Google Drive zips or [Zenodo](https://zenodo.org/record/8127870) (1.47 GB) | 100 styles × forward/backward/sidestep walk and run, idle, 3 transitions. Useful: `Heavyset`, `Stiff`, `Old`, `Crouched`, `InTheDark`, `Followed`, `StartStop`, `Balance`, `WideLegs`, `LimpLeft/Right`, `DragLeftLeg`. | Xsens, 60 fps, unedited 28-bone BVH (trim with `Frame_Cuts.csv`). Blender BVH → FBX; manual Humanoid mapping (`LeftHip` = upper leg). **Secondary** (style). |
| **Kevin Iglesias Human Basic Motions FREE** | Royalty-free, commercial OK, credit optional, no standalone redistribution, single entity ([license](https://www.keviniglesias.com/)) | **No** ([itch.io](https://kevdev.itch.io/basic-motions-free)) | 118 clips: idles, walk ×8 (2 m/s), run ×8 (4 m/s), sprint ×5 (6 m/s), **turns at 90°/s** (RM and in place), jump begin/land, falling. | 15 MB Unity package, Humanoid. **Tertiary:** turns and jumps; its walk is too fast for the diver. |
| **CMU Motion Capture Database** (and cgspeed BVH) | "Free for all uses"; may ship in commercial products, no resale even converted; acknowledgement requested ([CMU](http://mocap.cs.cmu.edu/)) | **No:** direct zips; [cgspeed BVH](https://sites.google.com/a/cgspeed.com/cgspeed/motion-capture/the-motionbuilder-friendly-bvh-conversion-release-of-cmus-motion-capture-database) ("free to use worldwide for any purpose") on MediaFire | ≈ 2,500 motions, many everyday actions | Vicon 120 Hz; noisy toes and hands, weaker early subjects ([FAQ](http://mocap.cs.cmu.edu/faqs.php)). **Fallback.** |

**Not recommended or excluded**

| Source | License | Login? | Free content | Verdict |
|---|---|---|---|---|
| Unity Starter Assets | Unity-only license ([Unity Companion License](https://unity.com/legal/licenses/unity-companion-license)) | **Yes:** Unity ID via the [Asset Store](https://assetstore.unity.com/packages/slug/196526) | 8 clips: Idle, Walk_N, Run_N, Run_S, two lands, Jump, InAir ([list](https://ynitta.net/lec/unity/StarterAssets/6000.0.50f1/humanoid2)) | Optional, low value |
| Kenney Animated Characters 1–3 | CC0 | No ([itch.io](https://kenney-assets.itch.io/animated-characters-3)) | Idle, jump and run only | Not useful |
| Bandai Namco Research Motion Dataset | CC BY-NC 4.0 ([README](https://github.com/BandaiNamcoResearchInc/Bandai-Namco-Research-Motiondataset/blob/master/README.md)) | No | Daily actions, fighting and dance, in styles | **Excluded:** non-commercial |
| Ubisoft LAFAN1 | CC BY-NC-ND 4.0 ([GitHub](https://github.com/ubisoft/ubisoft-laforge-animation-dataset)) | No | 77 sequences, 4.6 h | **Excluded:** non-commercial |
| Mixamo | Adobe terms | **Yes:** Adobe ID ([mixamo.com](https://www.mixamo.com/)) | Large library | **Excluded:** login |
| Rokoko free mocap | Commercial use allowed | **Yes:** a Studio account ([CG Channel](https://www.cgchannel.com/2020/03/get-150-free-mocap-moves-from-rokokos-motion-library)) or a name/email form ([Rokoko](https://www.rokoko.com/resources/download-263-rokoko-motion-capture-assets)) | 150–263 clips | **Excluded:** login or personal data |
| Truebones free packs | Royalty-free; no redistribution | Gumroad checkout with a code, email required ([Truebones](https://truebones.gumroad.com/p/free-motion-capture-animations-only-from-truebones)) | Mostly animals | **Excluded** |
| UE Game Animation Sample, Paragon | Epic content | **Yes:** Fab plus an Epic account ([docs](https://dev.epicgames.com/documentation/en-us/unreal-engine/game-animation-sample-project-in-unreal-engine)) | Motion-matching sets, shipped as a UE project | **Excluded** |

### 5.2 Which source for which clip

† marks a UAL1 Standard item. Verify it against the 45-clip list after download; if it is missing, use the fallback.

| Need | First choice | Fallback |
|---|---|---|
| Idle variants | UAL1 idles †; 100STYLE `Heavyset_ID`, `Stiff_ID` | Procedural breathing additive |
| Heavy walk, 8 directions | UAL1 walk † (RM, left-foot synced), retimed to 85–95 spm within 0.8–1.1×; lower foot clearance, wider stance | 100STYLE `Heavyset_FW/BW/SW` |
| Jog, sprint | UAL1 jog and sprint † | 100STYLE `Heavyset_FR` |
| Starts, stops, pivots | 100STYLE `StartStop`, cut into L/R clips | Blender keyframes |
| Turn in place, 90° and 180° | Kevin Iglesias turns | Blender (UAL2's `TURN180` is in the paid tier only) |
| Crouch, careful walk | 100STYLE `Crouched`, `InTheDark` | UAL1 crouch † |
| Jump, fall, land | UAL1 jumps †; Kevin Iglesias jump begin/land | Our clips plus landing IK |
| Interactions: button, lever, wheel, hatch | UAL2 `CHEST_OPEN`; UAL1 push † for heavy doors | Our Interact plus hand IK; valve wheel in Blender |
| Pick up, carry | UAL2 `WALK_CARRY` plus our PickUp | CMU lifting and carrying |
| Sit, stand, helm | UAL1 sitting † | Blender plus helm IK |
| Ladder, climb up | UAL2 `CLIMBUP_1M` | Blender plus rung IK |
| Hit, stumble, flinch | UAL2 `KNOCKBACK(_RM)` | Our Flinch plus an additive |
| Death, downed, revive | UAL1 death †; UAL2 `LAYTOIDLE` | 100STYLE `LimpLeft`, `DragLeftLeg` |
| Swim | UAL1 swim † | Our procedural swim. 100STYLE `Swimming` is a *walking* style. |
| Fear, injured gait | 100STYLE `InTheDark`, `Followed`, `LimpLeft/Right` | Additive fear layer |
| Holding a light; leaning on a rail | UAL2 `IDLE_LANTERN`, `IDLE_RAIL` | — |

### 5.3 Recommendation

1. **Base library:** Quaternius UAL1 and UAL2, Standard tier. CC0, no login, Unity-ready FBX with RM and in-place
   versions, 30 fps.
2. **Style layer:** 100STYLE (CC BY 4.0). It requires the line `100STYLE dataset, I. Mason et al., CC BY 4.0` in
   `Docs/Credits.md`.
3. **Turns:** Kevin Iglesias FREE. The license is single-entity, so confirm the team qualifies.
4. **Gap filler:** CMU or cgspeed, with the acknowledgement CMU requests.
5. **Stays procedural:** IK, look-at, breathing, deck lean and hose follow-through.
6. **Pipeline:**
   - Keep raw packs and their licenses in `Art/AnimSource/<pack>/`, outside `Assets/`.
   - Convert in headless Blender: BVH import, 60 → 30 fps, trim, retime, FBX export.
   - Import as Humanoid with a saved avatar, and commit only the edited clips.

---

## 6. Validation metrics and thresholds

**How to measure.**

- **Clips:** an EditMode test samples each clip on the Humanoid model at 120 Hz with `AnimationClip.SampleAnimation`.
- **Runtime:** `-democapture` and `-perfcapture` runs write bone, camera and event traces to CSV.
- **Analysis:** Blender's Python (numpy) computes the metrics.

**Thresholds.** These are stricter than the research flags, because a first-person player looks straight at their
boots.

| Metric | Definition | Pass | Warn |
|---|---|---|---|
| Foot slide, authored clip | Contact = foot < 5 cm above rest height and vertical speed < 0.1 m/s; measure horizontal world speed during contact, root path applied | Mean ≤ 1 cm/s; ≤ 0.5 cm drift per plant | ≤ 2 cm/s; ≤ 1 cm |
| Foot slide, in game | Same on runtime traces (optional height weighting v·(2 − 2^(h/5 cm))) | Mean ≤ 3 cm/s walking, ≤ 5 jogging; drift ≤ 1 cm (walk) / 2 cm (jog) per contact; 0 frames past the research skate flag | Frames > 10 cm/s ≤ 5% |
| Loop seam | Per-joint angle first vs wrap frame, `2·acos(abs(dot(q0, qN)))`; one-sided velocities at the seam; end effectors in root space | Max ≤ 1.0°, mean ≤ 0.3°; ends ≤ 0.5 cm; velocity mismatch ≤ 10% of joint RMS | ≤ 2°; ≤ 20% |
| Transition pop | Peak per-joint angular acceleration in the window ÷ steady-state 95th percentile; hip vertical step per frame at 60 Hz | Ratio ≤ 1.5; hip ≤ 1 cm/frame; no foot lift > 2 cm while both clips are planted | 1.5–2.5; **fail** > 2.5 |
| Jitter | Power share above 10 Hz in joint rotations (locomotion lives at 0.4–3.5 Hz, Pozzo); camera above 8 Hz, excluding shake | Joints ≤ 2%; camera ≤ 1% | Joints ≤ 5% |
| Smoothness | Log dimensionless jerk or SPARC on hip and camera paths vs the reference or last approved version | Within 10% | Within 20% |
| Camera kinematics | No velocity discontinuity except a contact impulse ≤ 0.05 m/s; peak jerk vs an equivalent sinusoid (≈ 30 m/s³) | ≤ 2× | ≤ 3× |
| Speed match | (Controller speed − clip speed × rate) ÷ controller speed, steady state | ≤ 5%, rate 0.8–1.1 | ≤ 10% |
| Phase coherence | Footstep sound vs contact; camera low point vs heel strike; over 20 steps | ≤ 33 ms, zero drift; camera ≤ 40 ms | ≤ 66 ms |
| Latency | Input frame → first frame with changed root or pose velocity | ≤ 3 frames at 60 fps | ≤ 6 |
| Network | Peer foot slide at a simulated 100 ms round trip vs the owner | Same as "in game" | +50% |

---

## 7. Sources

All accessed 2026-10-05.

**Games and talks**

- https://www.naughtydog.com/blog/2014_naughty_dog_gdc_talks_and_the_last_of_us_accolades
- https://www.naughtydog.com/blog/naughty_dog_at_gdc_2021
- https://gdcvault.com/play/1027118/Motion-Matching-in-The-Last
- https://naughtydog.com/blog/naughty_dog_gdc_2017
- https://80.lv/articles/learn-from-naughty-dog-at-gdc-2017/?amp=1
- https://www.gameinformer.com/b/features/archive/2015/01/23/how-uncharted-4-is-taking-game-technology-to-the-next-level.aspx
- https://mein-mmo.de/en/red-dead-redemption-2-experte-steuerung-traege,288771
- https://3dvf.com/actualite-24987-red-dead-redemption-2-animations-jeu-analysees-html/
- https://www.gamerevolution.com/features/513433-god-of-war-mature-kratos-sony-santa-monica
- https://gdcvault.com/play/1025836/Animation-Bootcamp-God-of-War
- https://gdcvault.com/play/1028940/Animation-Summit-Animation-in-God
- https://www.latercera.com/mouse/una-conversacion-con-bruno-velazquez-director-de-animacion-de-god-of-war-ragnarok-no-hay-nada-que-dejamos-fuera/
- https://gamedeveloper.com/design/how-creative-assembly-brought-fear-to-i-alien-isolation-i-
- https://blog.playstation.com/archive/2014/10/07/creative-assembly-brought-iconic-monster-life-alien-isolation
- https://gameranx.com/updates/id/292765/article/isaacs-dialogue-will-change-depending-on-how-tired-he-is-in-dead-space-remake/
- https://www.gameanim.com/2019/11/16/capcoms-re-engine-animation-features/
- https://gamewith.net/residentevil2/article/show/3735
- https://en.wikipedia.org/wiki/Resident_Evil_2_(2019_video_game)
- https://gamersdecide.com/articles/why-metro-exodus-provides-immersive-experience
- https://www.gamedeveloper.com/design/user-interface-design-in-video-games
- https://www.vice.com/en/article/qkvy47/there-arent-many-underwater-games-but-subnautica-proves-thats-a-mistake
- https://www.gdcvault.com/play/1025745/The-Design-of-Subnautica
- https://discussions.unity.com/t/proper-cinemachine-camera-placement-on-full-body-first-person-model/1590365

**Techniques**

- https://gdcvault.com/play/1022985/Motion-Matching-and-The-Road
- https://www.gameanim.com/?p=13538
- https://gamedeveloper.com/programming/most-inspiring-game-animation-tech-talks-of-2016
- https://history.siggraph.org/wp-content/uploads/2022/09/2017-Talks-Bollo_High-Performance-Animation-in-Gears-of-War-4.pdf
- https://www.gdcvault.com/play/1025165/Inertialization
- https://theorangeduck.com/page/learned-motion-matching
- https://theorangeduck.com/page/spring-roll-call
- https://theorangeduck.com/page/dead-blending
- https://theorangeduck.com/page/code-vs-data-driven-displacement
- https://gamedeveloper.com/design/video-an-indie-approach-to-procedural-animation
- https://discussions.unity.com/t/an-indie-approach-to-procedural-animation-gdc-video-talk/538228
- https://www.gdcvault.com/play/1022984/IK-Rig-Procedural-Pose
- https://dev.epicgames.com/documentation/en-us/unreal-engine/pose-warping-in-unreal-engine
- https://dev.epicgames.com/documentation/en-us/unreal-engine/animation-in-lyra-sample-game-in-unreal-engine
- https://dev.epicgames.com/documentation/en-us/unreal-engine/game-animation-sample-project-in-unreal-engine
- https://raw.githubusercontent.com/dyanikoglu/ALS-Community/main/Source/ALSV4_CPP/Public/Library/ALSAnimationStructLibrary.h
- https://raw.githubusercontent.com/dyanikoglu/ALS-Community/main/Source/ALSV4_CPP/Private/Character/Animation/ALSCharacterAnimInstance.cpp
- https://gdcvault.com/play/1023557/Math-for-Game-Programmers-Juicing
- https://raw.githubusercontent.com/id-Software/Quake/master/WinQuake/view.c

**Unity documentation**

- https://docs.unity3d.com/Manual/class-Transition.html
- https://docs.unity3d.com/ScriptReference/Animator.SetFloat.html
- https://docs.unity3d.com/Manual/class-BlendTree.html
- https://docs.unity3d.com/Manual/BlendTree-1DBlending.html
- https://docs.unity3d.com/Manual/BlendTree-2DBlending.html
- https://docs.unity3d.com/Manual/class-State.html
- https://docs.unity3d.com/Manual/AnimationLayers.html
- https://docs.unity3d.com/Manual/class-AnimationClip.html
- https://docs.unity3d.com/Manual/RootMotion.html
- https://docs.unity3d.com/Manual/InverseKinematics.html
- https://docs.unity3d.com/ScriptReference/Animator.CrossFadeInFixedTime.html
- https://docs.unity3d.com/ScriptReference/Animator.MatchTarget.html
- https://docs.unity3d.com/ScriptReference/Animator-feetPivotActive.html
- https://docs.unity3d.com/ScriptReference/AnimatorUpdateMode.html
- https://docs.unity3d.com/ScriptReference/MonoBehaviour.OnAnimatorMove.html
- https://docs.unity3d.com/Packages/com.unity.animation.rigging@1.3/manual/ConstraintComponents.html
- https://docs.unity3d.com/Packages/com.unity.animation.rigging@1.3/manual/constraints/DampedTransform.html
- https://docs.unity3d.com/Packages/com.unity.animation.rigging@1.3/manual/constraints/MultiAimConstraint.html
- https://docs.unity3d.com/Packages/com.unity.animation.rigging@1.3/manual/constraints/TwoBoneIKConstraint.html
- Netcode for GameObjects 2.13.2 package docs (`Documentation~/components/helper/networkanimator.md`)

**Biomechanics, perception and accessibility**

- https://europepmc.org/article/PMC/PMC6337834 (CADENCE-Adults, doi:10.1186/s12966-019-0769-6)
- https://europepmc.org/article/MED/10442403 (Hirasaki 1999)
- https://europepmc.org/article/MED/2257917 (Pozzo 1990)
- https://doi.org/10.1371/journal.pone.0129902 (Borg 2015)
- https://ntrs.nasa.gov/api/citations/20080026154/downloads/20080026154.pdf (Peters, van Emmerik, Bloomberg)
- https://doi.org/10.1242/jeb.252161 (anthropometry and gait, JEB 2026)
- https://doi.org/10.3390/jfmk11030350 (running reference values, 2026)
- https://doi.org/10.1159/000547017 (gait initiation, 2025)
- https://en.wikipedia.org/wiki/Preferred_walking_speed
- https://en.wikipedia.org/wiki/Froude_number
- https://en.wikipedia.org/wiki/Walking
- https://en.wikipedia.org/wiki/Bipedal_gait_cycle
- https://diversinstitute.edu/programs/suit-up/mark-v
- https://navalunderseamuseum.org/mk-v/
- https://europepmc.org/article/MED/4020415 (Flash & Hogan 1985)
- https://europepmc.org/article/MED/19892658 (Hogan & Sternad 2009)
- https://europepmc.org/article/MED/26651329 (Balasubramanian 2015)
- https://arxiv.org/html/2305.12577v3 (Karunratanakul 2023)
- https://research.cs.wisc.edu/graphics/Gallery/kovar.vol/Cleanup (Kovar 2002)
- https://europepmc.org/article/MED/23428450 (Terziman 2013)
- https://www.ieda.ust.hk/dfaculty/so/pdf/Pages89-95-VIMS2007.pdf (de Vries 2007)
- https://gameaccessibilityguidelines.com/if-the-game-uses-field-of-view-3d-engine-only-set-an-appropriate-default-for-the-expected-viewing-environment/
- https://gameaccessibilityguidelines.com/avoid-or-provide-option-to-disable-any-difference-between-controller-movement-and-camera-movement/
- https://devdocs.xbox.com/gaming/accessibility/xbox-accessibility-guidelines/117

**Animation sources**

- https://quaternius.com/packs/universalanimationlibrary.html
- https://quaternius.itch.io/universal-animation-library
- https://quaternius.itch.io/universal-animation-library/purchase
- https://opengameart.org/content/universal-animation-library
- https://store.godotengine.org/asset/quaternius/universal-animation-library/
- https://80.lv/articles/get-your-hands-on-over-120-ready-to-use-game-animations
- https://quaternius.itch.io/universal-animation-library-2
- https://opengameart.org/content/universal-animation-library-2
- https://digitalproduction.com/2026/02/10/130-animations-one-rig-zero-drama/
- https://www.ianxmason.com/100style/
- https://zenodo.org/record/8127870
- https://arxiv.org/abs/2201.04439v1
- https://kevdev.itch.io/basic-motions-free
- https://www.keviniglesias.com/
- http://mocap.cs.cmu.edu/
- http://mocap.cs.cmu.edu/faqs.php
- http://mocap.cs.cmu.edu/resources.php
- https://sites.google.com/a/cgspeed.com/cgspeed/motion-capture/the-motionbuilder-friendly-bvh-conversion-release-of-cmus-motion-capture-database
- https://assetstore.unity.com/packages/slug/196526
- https://unity.com/legal/licenses/unity-companion-license
- https://ynitta.net/lec/unity/StarterAssets/6000.0.50f1/humanoid2
- https://kenney-assets.itch.io/animated-characters-3
- https://github.com/BandaiNamcoResearchInc/Bandai-Namco-Research-Motiondataset/blob/master/README.md
- https://github.com/ubisoft/ubisoft-laforge-animation-dataset
- https://www.rokoko.com/resources/download-263-rokoko-motion-capture-assets
- https://www.cgchannel.com/2020/03/get-150-free-mocap-moves-from-rokokos-motion-library
- https://truebones.gumroad.com/p/free-motion-capture-animations-only-from-truebones
- https://www.mixamo.com/
