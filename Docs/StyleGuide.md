# Style Guide: "Hadal Industrial"

The visual and audio rules for every asset in the game. Rewritten in the playtest pass (Pass D) for the brief's
target: **realistic, physically based, oppressive**. It supersedes "Brass & Abyss", the semi-realistic steampunk
guide from the previous session (still in git history, commit `9448136`, see D-10). Research behind it:
[`GraphicsResearch.md`](Playtest/GraphicsResearch.md), [`WaterTechDecision.md`](Playtest/WaterTechDecision.md),
[`UIRedesign.md`](Playtest/UIRedesign.md).

## 1. Pillars

1. **Real equipment, run down.** The station and the sub are commercial deep-salvage hardware from the 1960s to
   80s, kept running long past their service life by a company that won't pay for new kit. Think saturation-diving
   systems, North Sea platform modules, DSV Alvin and the Ben Franklin, Soviet Mir-class submersibles. Everything has
   a function you could explain: why a pipe is there, what a valve feeds, where the cable goes. No brass ornament for
   its own sake.
2. **Physically based first, then dirtied.** Materials sit inside measured PBR ranges (§5); character comes from
   use, not from painted lighting: wear on edges people touch, grime in cavities, rust bleeding from fasteners and
   welds, salt crust, condensation, wet floors.
3. **Darkness is the medium.** Light is scarce and has a source. The hangar is a pocket of sodium and tungsten in
   black water; at sea the only light is what the sub carries. Below 40 m the sea is black beyond the lamps.
4. **Warm inside, cold outside.** Interiors are warm (tungsten, sodium, phosphor amber); the sea is cold blue-green
   that eats red first. Red light means danger, nothing else.
5. **Lonely, used, slightly wrong.** Recently abandoned, not ruined: a mug on the console, a forced locker, a log page
   left on the chart table. Dread comes from implication, never gore.

## 2. Palette (sRGB, albedo before lighting)

Values are albedo (what the material is), not how it looks lit. Dielectric albedo stays between 30 and 240 sRGB
(≈ 0.012–0.87 linear); nothing is pure black or pure white.

| Role | Swatches | Notes |
|---|---|---|
| Sub hull paint (dark steel grey) | `#3A3D3C`, worn `#4A4C4A`, primer showing `#6E6A62` | Most of the hull. Anti-fouling below the old waterline `#2B2422`. |
| Sub sail and fins (faded international orange) | new `#B4532A`, faded `#8E4A2C`, chalked `#9C6A50` | High-visibility paint for recovery crews; scuffed to grey primer and rust on edges. |
| Rust and rust bleed | `#5A2E1C`, `#7A3E22`, streak `#8C5232` | From fasteners, welds and scratches, running down. |
| Structural steel (station) | oxide primer `#6B3A2A`, grey `#5C5F5D`, galvanised `#8A8D8A` | Beams, gratings, stairs, rails. |
| Concrete and ballast | `#6F6C66`, wet `#4A4844`, efflorescence `#B7B3A8` | Walls and the moon-pool rim. |
| Machinery paint (interior) | hammer green-grey `#5A6A5E`, cream `#C9C2AE`, Bakelite `#2A2420` | Consoles, cabinets, instrument faces. |
| Hazard and signage | yellow `#C9A227`, black `#1E1D1B`, stencil white `#D3CEC2`, danger red `#A3281C` | Sparingly: edges, drops, hatches, warnings. |
| Brass and copper (functional only) | brass `#9C7A3C`, copper `#8A5A3C`, verdigris `#3E5554` | Valves, gauge bezels, fittings people touch. |
| Light sources | sodium 2,000 K, tungsten 2,700 K, fluorescent 4,500 K with a green cast, sub lamps 5,200 K, emergency `#FF3A26` | See §7. |

UI tokens (ABYSS, IRON, BONE, PHOSPHOR, CAUTION, DANGER, OK, DIM, PAPER, INK) are defined in `UIResearch.md` §8.6 and
apply to screens, plates, lamps and print.

## 3. Forms

- **Silhouette from function.** The sub reads as a pressure hull with things bolted to it: ballast tanks, thrusters,
  lamp bars on brackets, masts, rails, hatch rings, a manipulator or sample basket. The station reads as modules on a
  frame: beams, pipe racks, cable trays, walkways.
- **Every round thing is round.** Hero rounds (hatches, portholes, gauges, wheels) 32–48 segments; pipes 12–16;
  small fittings 8. Weighted normals on every hard-surface mesh so 2–4 cm chamfers catch light without a bake.
- **Connections are visible.** Brackets, bolts, welds, flanges, clamps and cable glands where parts meet; nothing
  floats (the validators fail floating islands, LV-001 to LV-009).
- **Repetition with variation.** Panels and rivet rows repeat at engineering spacing (plate seams 1–2 m, rivets
  every 8–12 cm), broken by repairs: one replaced plate in a different paint, a welded patch, a dent.
- **Scale.** 1 unit = 1 m. Door clearance ≥ 2.3 m, corridors ≥ 2 m, rails 1.05 m, steps 0.2 m, valve wheels 0.25–0.5 m.

## 4. Budgets (triangles, LOD0 / LOD1 / LOD2)

Targets for the tiers in `PerfReport.md` (Iris Xe, GTX 1650, RTX 3060 at 1080p). Hero assets get detail where the
camera goes; LODs keep the frame inside budget.

| Asset | LOD0 | LOD1 | LOD2 | Notes |
|---|---|---|---|---|
| Sub exterior | 30–150k | 10–40k | 1.5–10k | Hero. LOD bias on Low. Built at 34k / 11.6k / 1.5k: a smooth hull reads round with 64 segments, so triangles go to the parts that read (D-61). |
| Sub interior (all zones) | ≤ 90k | — | — | Culled by zone; cockpit ≤ 30k. |
| Player (HD diver) | ≤ 40k | 15k | 5k | Done in B2 (`AssetUpgradeLog.md`). |
| Hero station prop (pump, counter, workbench, terminal, board, crane) | 5–25k | 40 % | 15 % | |
| Medium prop (crate, locker, barrel, gas bottle) | 1–5k | 40 % | — | |
| Small prop (tool, mug, gauge) | 100–1.5k | — | — | Culled by size. |
| Kit module (4 m wall, floor, beam) | 300–3k | 40 % | — | Bevels and weighted normals. |
| Rocks and seabed pieces | 1–6k | 30 % | 10 % | |
| Frame on screen | ≤ 1.5M | | | ≤ 400 SetPass calls on Low. |

## 5. Materials

- **Shader.** URP Lit (metallic) for solids; custom HLSL or Shader Graph only for water, beams, CRTs, particles.
  Every custom shader keeps the `UnityPerMaterial` CBUFFER (SRP Batcher). Property blocks only where an object must
  differ at runtime (annunciator lamps, CRT screens).
- **Measured ranges.** Dielectric albedo 30–240 sRGB; metal F0: steel 0.56–0.58, iron 0.53–0.56, brass 0.91/0.78/0.42,
  copper 0.95/0.64/0.54; water F0 0.02. Dry painted steel smoothness 0.3–0.45, worn edges 0.5–0.6, rust 0.1–0.25,
  wet anything +0.3 (capped 0.9), glass and water 0.95+.
- **Sources.** The CC0 scanned library (Poly Haven, ambientCG; `Credits.md`) is the base for every tileable; generated
  textures only for printed things (dials, signs, legends) and masks.
- **Wear and grime.** Vertex colour: R cavity grime, G convex edge wear, B wetness (baked by the Blender generators
  from curvature). Rust bleed and stencils as mesh decals (alpha-tested, batched).
- **Wetness** (hangar, moon-pool rim, anything that was underwater): albedo × lerp(1, 0.2 + 0.8·(1 − porosity), wet),
  smoothness + 0.3·wet; metals don't darken.
- **Marine growth** only on surfaces that live underwater: the station's exterior and legs, the sub's lower hull and
  tanks. Never inside.
- **Texel density.** 512 px/m within 3 m of walkable space, 256 px/m above; props 512–1024 px/m; the player
  ≈ 1024 px/m. Max 2048 (4096 for the diver atlas).
- **Compression.** Albedo BC1, BC7 for dark gradient-heavy albedos (BC1 bands in murk); normals BC5; masks `_MAS`
  (R metallic, G occlusion, A smoothness) BC7; emission BC1. Only albedo and emission are sRGB.

## 6. Water and atmosphere

Defined in [`WaterTechDecision.md`](Playtest/WaterTechDecision.md). In short:

- **Absorption per channel**, red first: σₜ ≈ (0.35, 0.13, 0.08) m⁻¹ in the shallow band rising to (0.41, 0.19, 0.14)
  in the abyss. Visibility 25–40 m; past it, black.
- **In-scatter** takes the band's ambient; the lamps add their own scatter in the beams; marine snow shows only where
  light hits it.
- **Surfaces.** The moon pool is a real surface: waves, refraction, reflections of the hangar lamps, contact foam, a
  depth tint. The sea surface is seen from below as a Snell's window in the shallow band.
- **Waterline.** A per-pixel split with a dark meniscus when the camera crosses a surface.

## 7. Lighting and exposure

| Space | Key light | Colour | Mood |
|---|---|---|---|
| Hangar | Sodium floods on the gantry, tungsten cages on the walls | 2,000 K / 2,700 K | Cavernous, dripping, steam over the pool |
| Service counters | Tungsten desk lamps, CRT glow, one tired fluorescent tube | 2,700 K / 4,500 K green | "Someone was just here" |
| Sub interior | One caged bulb per zone, gauge glow, CRT amber; red emergency strips | 2,700 K / phosphor / `#FF3A26` | Cramped, creaking |
| Open water | The sub's lamps (shadowed spots, beams) and the station's floods | 5,200 K / 2,000 K | Dread |

- **Relative intensity ladder** (URP has no physical units): sub lamp 1.0, flood 0.6, cage bulb 0.25, instrument
  emissive 0.05.
- **GI.** Baked lightmaps and APV for the static station; the moving sub uses shadowless Forward+ lights except its
  two lamps. Cookies (cubemap cages, lamp lens grime) instead of point shadows.
- **Post.** ACES with HDR grading; saturation −15 to −20; shadows lifted slightly toward blue-green, highlights warm;
  contrast +10; vignette 0.2; grain 0.1–0.2; dithering on (dark gradients band at 8 bits). Bloom only above threshold
  (lamps, phosphor, bioluminescence).
- **Exposure per space.** The hangar sits about 1.5 stops brighter than the sub interior; open water is graded down
  so the lamps carry the frame. No automatic exposure.

### Exterior and signal lights

- **Red dies first.** The water takes red within about 10 m and leaves green-blue. Lights that must read at range
  (homing beacons, markers) are white or green-white; red is for alarms seen close, in air.
- **A structure is drawn by its lamps.** Beyond about 30 m lit plating is gone in this water and only light sources
  carry. Outline stations with marker lamps along roof edges and deck lines, emission about 28. Light portholes from
  outside with glow discs that face the sea only.
- **Homing strobe:** a white double flash every 2.5 s (`StationBeacon`), on a fixed rhythm the crew learns.
- **Route lights** (`RouteLights`, `NavigationResearch.md`): the old salvage line, one lamp every 40 m on an 8 m
  mast, old-chemical green (0.62, 1, 0.32) at emission 48 peak and 22 % between flashes. They are yellower than the
  cyan bioluminescence. A flash runs down the line toward home every 6 s. Emission only: they mark the way and light
  nothing. Some are dead and some flicker; the trench line gives out.
- **Beams:** floodlights and lamps get scattering shafts dimmed by the water between beam and eye (`SG_LightShaft`).
- **Lamp code** (annunciators, checklist, cradle guide): amber triangle = caution (1 Hz blink when it wants action),
  green dot = OK, red square = danger (3 Hz). Filament response: warm in about 100 ms, cool in about 300 ms. The air
  gauge's reserve lamp (milestone 3) is a red jewel over its dial: steady below the reserve line, 3 Hz at empty.

## 8. UI

The world is the interface (`UIRedesign.md`): one reticle dot, a label-tape tag, a subtitle line; values live on
CRTs, lamps, gauges and receipts. Barlow Condensed for what people made, VT323 for what machines print. Stamped iron
plates for pause and settings.

## 9. Audio

Physical and diegetic: every sound has a source in the world. Recorded CC0 layers over the synthesized base for
impacts and footsteps; reverb per space (hangar long and metallic, sub short and boxy, open water low-passed and
wide); the helmet adds breathing and gear. Silence is used on purpose; beds duck when tension rises.
The boat's navigation cues are instruments too (`SubNavigation`). The ruin's transponder is thin, high and wavering:
dread. The station's homing bell is warm bronze: home. The proximity tick is dry and quickens like a Geiger counter.
Each plays from where it comes from.
The air (milestone 3) is heard before it is read. The recall horn is a diaphone's long low blast with the grunt at
its end, rich enough to carry through the water round a ruin: three blasts at the reserve line, one a minute after.
In the helmet the free-flow hiss runs under every breath on the banks; at empty it sputters and stops, the bottle's
valve cracks and each breath on it hisses through the demand valve, and a stale cabin or a drowning diver breathes
ragged and loud. The quiet helmet is the warning.

## 10. Pipeline conventions

- **Generators.** Meshes, textures and audio are built by scripts (`Art/BlenderSource/scripts`, `Art/AudioSource`);
  an art change is a diff to a script. Models are authored in Unity space through `blib.MB`; wall-mounted faces look
  along +Z with U running from +X to -X, so text reads correctly.
- **Pivots.** Kit modules at the floor, back-left corner on the 1 m grid; props at base centre; doors at the hinge.
- **Names.** `SM_Kit_*`, `SM_Prop_*`, `SK_*`, `M_*`, `T_*_BC/_N/_MAS/_E`, `SG_*`, prefabs by role.
- **Collision.** `*_COL` children become mesh colliders on static geometry; primitives on anything that moves.
- **Licences.** Only CC0 or CC-BY inputs, each listed in `Credits.md`. Originals replaced by an upgrade move to
  `Assets/Legacy` with `git mv`.
