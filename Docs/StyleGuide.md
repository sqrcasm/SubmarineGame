# Style Guide: "Brass & Abyss"

Derived from the two reference assets: the **SCAPH** hard-hat diver (player) and the **Orthoceras**
steampunk cruiser (submarine reference). Palette values were sampled by k-means from their albedo
textures, not eyeballed. Every new asset (Blender kit, props, sub, FX, UI) must read as belonging
next to them.

## 1. Pillars

1. **Jules Verne salvage-punk.** Riveted iron and bronze plate, polished brass bands, verdigris copper,
   canvas and leather, analog gauges, valve wheels, caged tungsten bulbs. 1870s engineering kept alive
   with 1950s industrial repairs (cables, hazard paint, stencils, patched welds).
2. **Weathered, semi-realistic PBR.** Painted-texture feel, not photoreal. Wear concentrates on edges and
   cavities: grime in seams, brass rubbed bright where hands touch, rust and verdigris weeping down from rivets.
3. **Warm metal vs cold abyss.** Interiors are warm (tungsten and brass); the ocean is cold teal-black. Teal light
   *inside* a space means "instrument / glass / water". Red means danger.
4. **Lonely, used, slightly wrong.** Spaces look recently abandoned: tools left out, a mug still on the
   console, a locker forced open, scratch marks low on a door. Never gore-forward; the dread comes from implication.

## 2. Palette (sRGB)

| Role | Swatches | Source |
|---|---|---|
| Hull bronze (dominant metal) | `#553B2A` `#574030` `#3C2C21` (dark) | Orthoceras body/parts |
| Polished brass (trim, rings, gauges) | `#D6A65F` `#BD9354` aged `#8C6C3E` | Orthoceras |
| Verdigris copper (patina accents) | `#415757` `#49605C` `#3E5554` | Orthoceras |
| Teal glass / instrument glow | `#2A747F` (glass), glow `#45D6C8` | Orthoceras portholes |
| Canvas & leather (soft goods) | `#75594A` `#8B7060` `#A58A76`, leather `#462F26` | SCAPH |
| Darks (never pure black) | `#150B0A` `#1A1614` iron `#2B2724` | SCAPH |
| Hazard paint (sparingly) | ochre `#B88A2E`, faded black `#24211E`, stencil white `#CFC6B4` | new, desaturated to fit |

**Light colors.** Station/sub lamps are tungsten 2700 K (`#FFB46B`). Instrument faces are amber `#FFC07A`
with teal `#45D6C8` needles/CRT. Emergency light is `#FF3A26`. Bioluminescence is `#5CFFD8` (common) and
`#B060FF` (rare, wrong-feeling). Headlights are a cool-white 5200 K (`#FFF1DE`).

**Value rule.** Albedo stays between sRGB 0.05 and 0.75. Brass highlights come from smoothness and metallic,
not from bright albedo. Saturation stays low everywhere except emissives and hazard paint.

## 3. Forms

- Chunky, readable silhouettes. Generous bevels (2–4 cm on kit edges) so edges catch light.
- Round things are round: portholes, hatches, gauges, pipes. Use 16–24 segments for hero rounds, 8–12 for pipes.
- Repetition with purpose: rivet rows on plate seams, brass bands every 2–4 m along tubes.
- Doors are heavy bulkhead hatches with radius corners and a wheel lock or lever.
- Asymmetry from use, not design: one dented panel, one replaced plate in different metal.

## 4. Poly budgets (triangles)

| Asset type | LOD0 | LOD1 | LOD2 / notes |
|---|---|---|---|
| Player character | ≤ 15k (SCAPH 10.2k) | — | first-person; shadow-casting body |
| Drivable sub, exterior | ≤ 25k | ≤ 10k | ≤ 3k |
| Sub interior, whole | ≤ 70k total | — | split into culling zones ≤ 20k each |
| Station kit: wall/floor/ceiling 4 m module | 50–600 | — | grid modules |
| Kit: door frame + door | ≤ 2.5k | ≤ 800 | |
| Kit: pipe 4 m / elbow / valve | 60–300 / 100–400 / ≤ 800 | | |
| Small prop (mug, tool, gauge) | 50–500 | | no LOD; cull by size |
| Medium prop (crate, locker, terminal) | 300–2.5k | ≤ 40% | |
| Large set piece (fuel pump, crane, counter) | ≤ 8k | ≤ 40% | ≤ 15% |
| Scene on screen | ≤ 300–500k | | ≤ 400 SetPass on Low |

## 5. Textures

- **Texel density.** Environment kit 256–512 px/m (tileables). Props 512 px/m. Character ≈ 1024 px/m (2K over 2 m).
- **Max size 2048.** Default 1024 for kit tileables, 512 for small props. Mipmaps always on.
- **Compression (PC).** Albedo BC1 (BC7 when alpha). Normal BC5. Mask BC7. Emission BC1.
  Only albedo and emission are sRGB.
- **Packed mask** `_MAS`: R = Metallic, G = Ambient Occlusion, A = Smoothness. The same texture feeds URP Lit's
  Metallic and Occlusion slots, so there's one texture fetch per material instead of three.
- **Naming.** `T_<Asset>_BC`, `_N`, `_MAS`, `_E`.

## 6. Materials

- **URP Lit** (metallic workflow) for everything solid. One shared material per surface type
  (`M_Kit_IronPlate`, `M_Kit_Brass`, `M_Kit_Verdigris`, `M_Kit_Grate`, `M_Kit_HazardPaint`,
  `M_Kit_Rubber`, `M_Kit_Glass`, `M_Emissive_*`). Never create per-renderer material instances at
  runtime. Use separate material assets or `MaterialPropertyBlock`-free designs so the **SRP Batcher** keeps batching.
- **GPU instancing** enabled on shared kit/prop materials (used by repeated meshes when not SRP-batched).
- **Custom shaders only in Shader Graph** (water surface, light shafts, headlight cones, bioluminescence,
  waterline overlay, caustics cookie). All must respect fog.
- Glass is opaque-looking or a cheap transparent with no refraction (no Opaque Texture).
- Emissive lamps use emission for bloom; actual light comes from baked lights where possible.

## 7. Lighting & mood

| Space | Key light | Mood |
|---|---|---|
| Docking bay | Two sodium-orange floodlights from the gantry (baked), teal bounce from the moon pool | cavernous, dripping, steam |
| Corridors | Caged tungsten bulbs every 6–8 m with dark gaps between | footsteps echo, pipes tick |
| Shop / exchange | Warm desk lamps and terminal glow, one flickering tube (the only shadowed realtime light) | "someone was just here" |
| Sub interior | Amber gauge glow, low red emergency strips, one caged ceiling bulb per zone | cramped, creaking |
| Open water | **Headlights only** (shadowed spots + fake cones); fog swallows everything past 25–40 m | dread |

- **Post:** crushed cold blacks (lift shadows slightly toward teal), warm highlights, low saturation;
  bloom only above threshold (lamps, bioluminescence); vignette and grain barely noticeable.
- **Fog:** exponential-squared, color and density driven by depth (surface teal → abyss near-black).
- Baked lightmaps and light probes for the static station. The moving sub uses cheap shadowless Forward+ lights.

## 8. Scale, pivots, naming, export

- **1 Blender unit = 1 m.** Modular grid is 1 m, with modules of 2 m and 4 m. Wall height 4 m, door clearance
  ≥ 2.3 m (the player is 2.0 m tall). Corridor width ≥ 2 m. Sub interior headroom ≥ 2.4 m on the walkway.
- **Pivots.** Kit modules at the floor, back-left corner on grid (snap-friendly). Props at base center.
  Doors at the hinge or slide origin. Characters between the feet.
- **Orientation.** Blender model faces **-Y**, Z up. The FBX exporter with default axes (-Z forward, Y up) and
  "Apply Transform" makes it face Unity **+Z**.
- **Names.** `SM_Kit_Wall_4x4_A`, `SM_Prop_Crate_Small`, `SK_Diver`, `PF_` prefabs, `M_` materials,
  `SG_` shader graphs, `A_` audio, `VFX_` effects, `UCX_` collision meshes.
- **Collision.** Primitives first; `UCX_` convex hulls when primitives don't fit. Never mesh colliders on
  dynamic rigidbodies.

## 9. UI

Diegetic-feeling **terminal UI**. Near-black panels (`#0B0F10` at 88% alpha) with a 1 px brass border
(`#8C6C3E`). Primary text is amber `#FFC07A`, values and highlights are teal `#45D6C8`, warnings are
`#FF4A3A`. Use a monospace or condensed face with ALL-CAPS headers and a subtle scanline overlay.
Sounds are mechanical clicks and relay clunks; no glossy modern UI sounds.

## 10. Audio

Low and physical: sub-bass drones, metal stress creaks, distant unidentified moans, sonar pings, drips,
mechanical hums. Everything diegetic is 3D-spatialized. The underwater mix is low-passed. Silence is
used deliberately; ambient beds duck when tension rises.
