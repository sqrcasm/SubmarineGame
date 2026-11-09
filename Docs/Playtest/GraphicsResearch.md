# Graphics Research: a grounded, dark underwater look in URP 17.5

Research for the playtest graphics pass, 2026-10-05. Unity 6000.5.9f1, URP 17.5, Forward+, Linear. URP is Render Graph only: Compatibility Mode was removed for custom passes in 6.4 [91]. Tiers, all 1080p60: Low = Iris Xe laptop, Medium = GTX 1650 / RTX 3050 laptop, High = RTX 3060 class.

**Costs.** Numbers with a reference are quoted. Numbers marked ≈ are my estimates from pass count and bandwidth, scaled with the `Docs/PerfReport.md` ratios (GTX 1650 ≈6×, Iris Xe ≈11× slower than the RTX 4070 SUPER dev machine). Confirm each with `-perfcapture`.

**What the player sees**, by screen time:
1. The open-water volume: 25–40 m visibility, lit only by the sub's lamps, down to 260 m.
2. The moon-pool surface in the hangar's air pocket at −40 m, from above while docking and from below when leaving.
3. The sea surface from below, only in the shallow band.

In Jerlov type II water (Kd 0.07–0.10 m⁻¹ [25]), 2–6% of daylight reaches 40 m and 10⁻⁸ or less reaches the Drowned Foundry at 260 m, so the ruins really are pitch-black. Spend milliseconds on the volume, the lamps and the particles, give the moon pool a good surface shader, and skip the FFT ocean.

**Budget.** Pass 2 puts Low at ≈5.8 ms GPU on an Iris Xe and ≈3.2 ms on a GTX 1650. New water and atmosphere work gets ≤1.5 ms on Low, ≤2.5 ms on Medium and ≤4 ms on High, leaving room for the ruins, the monster and multiplayer.

## 1. Summary

### 1.1 Techniques per tier

| Feature | Low (Iris Xe) | Medium (GTX 1650) | High (RTX 3060) |
|---|---|---|---|
| Resolution / AA | 0.77 scale + FSR 1 + FXAA (current); 0.67 if over budget | Native + SMAA; STP 0.77 only after a ghosting test | STP 0.87 instead of MSAA 2×, or native + SMAA High |
| Underwater absorption | URP exp² fog in-shader (free), per-band density/colour + per-band LUT | Full-screen per-channel Beer–Lambert pass (Full Screen Pass feature + Shader Graph) | Same |
| Lamp beams | Fake cones: soft depth intersection, near fade, forward-scatter term, noise | Cones + analytic unshadowed in-scatter in the fog pass | Raymarched shadowed volumetrics (CristianQiu, MIT), ½ res, 32 steps; cones off |
| Shadowed lamps | 1 spot, 256 tier | 2, 512 tier | Up to 4, 1024 tier |
| Sun shafts (0–60 m) | Mesh shafts modulated by the caustic texture | Same | Volumetric main light through the caustic cookie |
| Caustics | Flip-book directional cookie, "Color Low" atlas, depth fade | Two scrolling layers, `min()`, N·up fade | + chromatic split |
| Marine snow | 400 beam-lit soft particles | 1,000 | 2,500 + debris |
| Moon pool | 4 Gerstner waves, 2 normal maps, probe reflection, depth tint, contact foam | + opaque-texture refraction (½ res), crest SSS, ripple RT wake | + planar reflection (½ res) |
| Sea surface from below | Flat plane + normals, Snell's window/TIR | 3-level Gerstner clipmap | 5-level clipmap |
| Waterline | Per-pixel waterline + meniscus, pass active only near the surface | + helmet-glass droplets | Same |
| GI | Lightmaps + APV L1 (current) | Same | APV L2 |
| SSAO | Off | Depth, downsampled, 4 samples, Kawase | Depth Normals, 8 samples, bilateral |
| Decals | Mesh decals | + URP Screen Space decals | URP DBuffer decals |
| Materials | Trim sheet, vertex-colour grime/wear, wetness | + detail normals on hero kit | + POM on grating/rivets |
| Bloom | Quarter res, 4 iterations | Half, 5 | Half, 6, HQ filtering |
| Post | ACES + HDR grading, dithering, grain | Same | + slight CA in the helmet view |
| **Added GPU** | **≈0.7–1.2 ms** | **≈1.5–2.2 ms** | **≈3–4 ms** |

### 1.2 Highest visual impact per millisecond

1. **Per-channel absorption and in-scatter.** Red dies first, and the fog colour falls out of the coefficients. ≈0.3 ms (free on Low via in-shader fog).
2. **Beam-lit marine snow.** Backscatter only inside the lamp cones. ≈0.05–0.15 ms.
3. **Lamp cookie + soft cones with a forward-scatter term.** ≈0.1–0.3 ms.
4. **Depth-faded caustic cookie.** ≈0.05–0.15 ms.
5. **Hangar wetness.** Darkened albedo, raised smoothness, puddles, drip streaks. ≈0.05 ms.
6. **Cubemap cookies on caged bulbs + correct colour temperatures.** ≈0.02 ms, replacing 6-face point shadows.
7. **Moon-pool refraction, probe reflection, contact foam, crest SSS.** ≈0.3–0.4 ms.
8. **Grading, dithering and grain.** ≈0.05 ms; dithering removes banding in dark gradients.

## 2. Ocean surface rendering

### 2.1 What AAA does

- **FFT (Tessendorf).**
  - Grids run from 16 to 2048, and 128–512 is "sufficient"; *Waterworld* and *Titanic* used 2048² at about 3 cm spacing.
  - Horizontal "choppy" displacement λ·D sharpens crests, and a negative Jacobian marks folding, the standard whitecap mask [1].
- **Sea of Thieves** (UE4; laptop iGPUs to high-end PCs) [2]:
  - Tessendorf FFT. Colour blends deep and sub-surface colour by view angle, sun direction and a wave-peak mask taken from the choppiness offsets.
  - Jacobian foam, plus depth-tested intersection foam in a camera-centred window, blurred with feedback.
  - Area specular for a low sun; Snell's window from below.
- **Assassin's Creed III / Black Flag:**
  - Two precomputed Tessendorf tiles stored in RGB textures, on a camera-projected grid.
  - Beaufort 0–12 drives scale, height, choppiness and foam decay.
  - A refracting transparent shader near the camera blends to an opaque LOD at about 400 m; foam comes from three greyscale maps [3].
  - Black Flag masks water inside hulls with a depth-only "lid" [4].
- **Uncharted 3/4:** wave particles for local detail, adapted with flow for the UC4 rapids [5][6].
- **Crest** [7][8][9]:
  - CDClipmaps: power-of-2 rings with vertices snapped to their grid, morphed by `lodAlpha`.
  - Gerstner components rendered into per-LOD 256² displacement textures by wavelength.
  - Normal and foam maps sampled at two LOD scales and blended.
- **Gerstner sums.** GPU Gems uses 4 vertex waves plus about 15 waves baked into a 256² normal map; loops appear once Σ Qᵢ·wᵢ·Aᵢ > 1 [10]. Phase speed c = √(g/k) [11].
- **Meshes.**
  - The projected grid spaces vertices evenly in screen space, with no LOD levels [13].
  - World-anchored clipmaps (255² grids, 64×64 blocks, 11 levels) ran at 130 fps on a GeForce 6800 GT [14].

### 2.2 What we will do

`SG_WaterSurface` becomes `SG_Water` (Shader Graph, Transparent, Cull Off), which calls `WaterOptics.hlsl`. The same Gerstner code runs in C# for buoyancy, so the sub bobs with the visible waves.

1. **Waves.**
   - 4 Gerstner waves in the vertex stage with analytic tangents; Σ Q·k·A ≤ 0.6; speed c = √(g/k) [11].
   - Moon pool: λ 4.0 / 2.3 / 1.3 / 0.7 m, A 3 / 1.5 / 0.8 / 0.4 cm. Two opposed copies of the longest wave give a standing slosh.
   - Sea: λ 60 / 31 / 17 / 9 m, A 0.6 / 0.35 / 0.2 / 0.1 m.
2. **Meshes.**
   - Moon pool: a static grid at 0.25 m (≈10k triangles for 25×12 m). Low uses 0.5 m (≈2.4k).
   - Sea: a camera-centred clipmap. The inner 64×64 quads are at 1 m; rings at 2 / 4 / 8 / 16 m spacing hold 64²−32² quads each.
   - Rings snap to twice their spacing, and their outer 20% morphs to the coarser ring [7][14].
   - Size: ≈33k triangles in 5 draws to ±512 m on High; 3 levels (≈20k, ±128 m) on Medium. Off below 60 m depth.
3. **Normals.** The existing two detail normals, plus a ⅛-frequency macro normal against tiling. Strength × saturate(1 − dist/40 m) stops far aliasing.
4. **Fresnel and specular.** Schlick with F0 = 0.02 [23], smoothness 0.95–0.98. Floods glint through Forward+, which has no per-object light limit [21].
5. **Reflections.**
   - All tiers: the box-projected hangar probe. Forward+ always blends probes per pixel, more than two at once [21][22].
   - High: a planar reflection for the moon pool, only while it is on screen and the camera is dry.
   - Boat Attack's script targets URP 7 and the obsolete `RenderSingleCamera` [18][20]. We write about 150 lines on `RenderPipeline.SubmitRenderRequest`, which is legal inside `beginCameraRendering` since 6000.0.12f1 [19].
   - Reuse Boat Attack's settings: ½ resolution, clip offset 0.07, max LOD 1, LOD bias ×0.5, fog and shadows off, no particles or small props [20].
   - URP SSR is targeted for 6.7 (preview in 6000.6.0a7) [26].
6. **Refraction (Medium/High).**
   - Opaque Texture with "2x Bilinear", a half-resolution copy [17]. Scene Color reads the copy made before transparents [16].
   - UV offset = normal.xy × 0.03 × saturate(depthDiff). Reject samples that land in front of the water [12].
   - Low keeps the depth tint and skips the copy, which a bandwidth-starved iGPU feels.
7. **Below the surface.** scene × e^(−σₜd) + inscatter × (1 − e^(−σₜd)) with §3.2's coefficients, so the pool reads deep and the hull fades.
8. **Foam.**
   - Contact: saturate(1 − depthDiff/0.25 m) × the foam texture.
   - Sea crests: for Gerstner waves J ≈ 1 − Σ QᵢkᵢAᵢ sin θᵢ; foam where J < 0.4, the stand-in for Tessendorf's fold test [1].
   - Docking wake (Medium/High): a 256² R16G16 ripple RT (~0.1 m texels), one wave-equation compute dispatch, with the hull and the diver as sources. ≈0.05 ms.
9. **Crest SSS** (the Sea of Thieves recipe [2]): lerp(deep, sss, saturate(height/A) × pow(saturate(dot(V, −L)), 4) × (1 − F)). L is the nearest flood in the hangar and the sun at sea.
10. **From below.**
    - Back faces compute refract(V, −N, 1/1.333).
    - Past the 48.6° critical angle (total internal reflection), return the in-scatter colour. Inside, return the sky or the refracted hangar × (1 − F).
    - Snell's window is a 97° cone [15] with a radius of about 1.13 × depth. Leaving the station, the player sees the lit hangar through a bright disc.

**Cost.**
- Moon-pool shading: ≈0.15 ms on Low, ≈0.3–0.4 ms on Medium including the opaque copy.
- Planar reflection: ≈0.5–0.9 ms GPU and ≈0.3–0.5 ms CPU on High.
- Clipmap vertices: negligible.

## 3. Underwater volume

### 3.1 Optics and AAA practice

- **Absorption.**
  - Pure water (Pope & Fry 1997), m⁻¹: 450 nm 0.0092, 500 nm 0.0204, 550 nm 0.0565, 600 nm 0.222, 650 nm 0.340, 700 nm 0.624 [24]. After 10 m, 650 nm keeps 3%, 550 nm 57% and 450 nm 91%.
  - Seawater adds particles and dissolved matter. Kd(490) is 0.035–0.040 (Jerlov IA), 0.042–0.065 (IB), 0.07–0.10 (II), 0.115–0.14 (III) and 0.15–0.35 (coastal); 1% of light remains at 88, 68, 58 and 34 m [25].
- **Visibility.** Horizontal black-target visibility ≈ 4.8/c, where c is the photopic beam attenuation; within 10% [27].
- **Fog maths.** Separate per-channel extinction and in-scatter, col·e^(−d·bₑ) + fogCol·(1 − e^(−d·bᵢ)). Height fog has a closed form, and the colour shifts toward the light with pow(sunAmount, 8) [28].
- **Froxels.**
  - AC4 Black Flag: 160×90×64 (or ×128), exponential slices, 50–128 m range, ESM shadows, an art-driven two-colour phase (Henyey–Greenstein named as the physical upgrade). **≈1.1 ms** total, 1.6 ms at double resolution [29].
  - Frostbite: 8×8-pixel tiles × 64 slices, Halton jitter, 5% temporal blend. **2.95 ms** on PS4 at 900p [30].
  - HDRP: 240×135×64 at 1080p [31]. The Last of Us Part II also uses a froxel grid [32].
- **Raymarching.** Killzone Shadow Fall marches at ½ resolution with a random step offset, then blurs bilaterally and upscales. Temporal reuse "effectively doubles the sample count" [33].
- **Screen-space radial blur** (GPU Gems 3): about 100 samples, and it fails when the light is off-screen [34].
- **Lit particles.** Alien: Isolation lights its steam particles in their own G-buffer, so they read as volumetric [35].
- **Crest underwater.** A full-screen pass between transparents and post, a meniscus line where lens meets water, and the effect is off when the camera is dry [36].

### 3.2 Coefficients we will use

σₜ = σₐ(water) + σₛ, where σₛ is grey particle scattering and σₐ ≈ (0.28, 0.057, 0.009) at ≈620/550/450 nm [24]. In-scatter colour = band ambient × σₛ/σₜ, tinted by the existing band colours.

| Band | σₛ | σₜ R / G / B (m⁻¹) | Visibility 4.8/σ_G | URP exp² density (Low) |
|---|---|---|---|---|
| Shallow 0–40 m | 0.07 | 0.35 / 0.127 / 0.079 | 38 m | 0.056 |
| Deep 40–150 m | 0.10 | 0.38 / 0.157 / 0.109 | 31 m | 0.070 |
| Abyss > 150 m | 0.13 | 0.41 / 0.187 / 0.139 | 26 m | 0.084 |

- **Density conversions.** For 1% transmittance at distance V, exponential density is 4.6/V and URP ExponentialSquared is 2.146/V.
- **At 10 m in the shallow band** red keeps 3%, green 28% and blue 45%.
- **Greener water.** Add about 0.03 m⁻¹ to blue for a greener coastal teal.
- **Lamp light travels twice.** It goes out and back, so scale the path by k = 1.6–2.0 when the camera rides the sub's lamps.

### 3.3 What we will do

1. **UnderwaterVolume pass (Medium/High).**
   - URP's Full Screen Pass Renderer Feature with a Fullscreen Shader Graph. Injection: Before Rendering Transparents. Requirements: Depth. Fetch Color Buffer on [37].
   - No Render Graph C# unless we outgrow it [38].
   - Per pixel: path = distance in water, with the ray clipped at the sea plane and at the air-pocket boxes. T = e^(−σₜ·path·k); output colour·T + inscatter·(1 − T) + lamp in-scatter.
   - `RenderSettings.fog` goes off underwater on these tiers. Transparents (water, cones, particles, bioluminescence) call `WaterOptics.hlsl`.
   - Cost: ≈0.2–0.3 ms on a GTX 1650 and ≈0.3–0.5 ms on an Iris Xe, so Low keeps in-shader fog.
2. **Analytic lamp in-scatter (Medium).**
   - For a point light at distance h from the ray, ∫ I/(h²+s²) ds = I·(atan(s₁/h) − atan(s₀/h))/h.
   - Multiply by a smoothstep spot mask, an HG phase (g = 0.6) and e^(−σₜ·range).
   - About 40 ALU per pixel for two lamps, ≈0.05–0.1 ms, unshadowed.
3. **Raymarched shafts (High): CristianQiu/Unity-URP-Volumetric-Light [39].**
   - The package:
     - MIT; Unity 2022.3–6000.6; Render Graph; Forward+.
     - Main, spot and point lights with shadows and cookies; APV contribution.
     - Marches at ½ resolution, then runs a depth-aware blur (1–4 iterations) and upsample.
   - Our settings: distance 48 m (default 64), maxSteps 32 (128), anisotropy 0.6 (0.4), scattering 0.15, blur 2.
   - Add `VolumetricAdditionalLight` to both lamps. Shadowed beams catch rock and monster silhouettes.
   - It blends transparents incorrectly; ours add their own in-scatter.
   - Cost: ≈1–1.5 ms on an RTX 3060.
   - **Froxels rejected.** With 2–4 lights inside 50 m, a fixed grid (1.1–2.95 ms on consoles [29][30]) buys little over a ½-res march, and we verified no MIT froxel package on 6.5.
4. **Fake cones (Low/Medium).** Keep `SG_LightShaft` and `HeadlightCones`, and add:
   - a soft depth intersection (0.5 m);
   - an in-cone camera fade (0–1.5 m);
   - forward scatter, pow(saturate(dot(V, beamDir)), 2);
   - two noise octaves and e^(−σₜ·distance).

   Additive, at most two layers.
5. **Sun shafts (0–60 m).** Mesh shafts take alpha from the projected caustic texture and fade out by about 60 m, where 1–6% of light remains [25]. High adds the package's main light through the caustic cookie, with no sun shadow map.
6. **Caustics.**
   - Keep the directional cookie. URP supports 2D cookies on directional and spot lights, with Cookie Size/Offset on directional [40]. Use the "Color Low" atlas format [41].
   - Medium/High: two scrolling layers of one tileable texture, combined with `min()`. High: R/G/B taps offset ±0.6% for a chromatic split.
   - Intensity × e^(−depth/12 m) × saturate(N·up).
   - Projecting top-down is sound because caustics peak along vertical rays [42].
7. **Marine snow.**
   - Soft particles and Camera Fading, which need the Depth Texture (already on) [43].
   - A custom graph lights each particle in the vertex stage from the two lamp cones, so snow appears only in the beams. Add a faint ambient floor in the shallow band; streaks lengthen with speed.
   - Counts are 400 / 1,000 / 2,500 in a 15 m box that follows `UnderwaterEnvironment.ViewCamera`.
   - Hangar steam uses Particles Lit, so the floods light it [35].
8. **Waterline.**
   - The pass tests each pixel's near-plane point against the pool or sea height. That replaces the overlay quad and handles half-submerged views.
   - A 3 px dark, refracting band forms the meniscus.
   - Low runs a stripped variant, only within 1 m of the surface.
   - After surfacing, droplets refract the view on the SCAPH helmet glass for 2 s.
9. **Snell's window** (§2.2 step 10). Shallower than 40 m, multiply in-scatter by (1 + 2·pow(saturate(V·up), 8)) for the overhead glow.

## 4. Water options and decision

| Option | License | Unity 6.5 URP / Render Graph | Features | Perf | Risk | Verdict |
|---|---|---|---|---|---|---|
| **Custom Shader Graph + HLSL Gerstner + clipmap** | Ours | Native: Shader Graph + built-in Full Screen Pass feature; only the planar camera is custom C# | §2–3; same Gerstner on CPU | ≈0.2–0.6 ms | ≈2–3 weeks | **Adopt** |
| Crest 4, wave-harmonic/crest (3.9k★, pushed Jun 2026) [44] | MIT | Repo is Built-in only; URP build sold on the Asset Store; 2022.3.62f3+ | CDClipmaps, LOD waves, foam sim, underwater | – | Not URP | Mine ideas; reuse clipmap code with attribution |
| Crest 5 [45][46][47][48] | Asset Store EULA "Extension Asset": one seat per user (2 computers), no redistribution [49]; $240 list | BIRP/URP/HDRP; release notes cover Render Graph URP (5.4.1, 5.5.1) and 6.3–6.5 (5.8.0), add 6.7 (5.10.2) | Underwater, meniscus, foam, buoyancy, portals | Simple Transparency / Quad Mesh modes; no ms figures | Seat per teammate; closed source in a shared repo | Fallback for a real surface ocean |
| Boat Attack water [18][20] | Unity Companion License: commercial OK, Unity projects only [50] | URP 7 era: legacy `ScriptableRenderPass`, `RenderSingleCamera` | Gerstner, planar reflection, caustics | – | Port = rewrite | Reference |
| Oceana-URP (80★, last push Apr 2025) [51] | Apache-2.0 | Unity 6 package, `RecordRenderGraph` passes | Scroll-map waves, SSS, foam, underwater fog, god rays | Not stated | One maintainer; single mesh at origin; README asks for the deferred path | Study only |
| Mozobo/Ocean-Simulation (10★) [52] | MIT | URP; Render Graph not mentioned | IFFT + JONSWAP, ≤4 cascades, tessellation, refraction | Not stated | Young, unverified on 6.5 | FFT reference |
| gasgiant/FFT-Ocean [53] | MIT | Old | FFT | – | "Not recommended for real projects" | No |
| FFT-Ocean-URP (supercoderrrrr) [54] | **None** | URP 14 | Cascades, clipmap, Jacobian foam | – | Not usable | No |
| Unity.Environment.Ocean [55] | MPL-2.0 (1★) | Unity 6000.0+ | Shader Graph + volume, no underwater | – | Thin | No |
| Unity Water System [56][57] | Unity | **HDRP only** | FFT 3 bands, foam, caustics, underwater | ≈4 ms GPU on current consoles | Pipeline switch | No (§8) |

**Decision: a custom Shader Graph/HLSL Gerstner surface on a camera-centred clipmap, plus the UnderwaterVolume pass.**
1. Our water is a volume and an enclosed pool, not a horizon ocean, so FFT cascades, foam simulation and shoreline tools would be unused cost.
2. The only complete Render-Graph-proven package (Crest 5) is per-seat and closed. The free options are Built-in-only, prototypes or one-person projects.
3. Apart from the planar camera, the custom path needs no Render Graph C#.
4. One Gerstner function on GPU and CPU keeps buoyancy and visuals in step.

For volumetric light (not water) we do adopt open source: CristianQiu's package (MIT, Render Graph, Forward+, 922★, pushed Sep 2026). The backup is sinnwrig/URP-Fog-Volumes (MIT, half/quarter resolution, temporal), but it documents only 2022.3 and nothing about Render Graph [58].

## 5. PBR realism on a budget

### 5.1 AAA practice

- **Texel density.**
  - A common studio guideline: 5.12 px/cm for background, 10.24 px/cm for hero assets [59].
  - Frozenbyte uses 200 px/m at its camera distances [60].
  - Our style guide: kit 256–512, props 512, characters ≈1024 px/m.
- **Trim sheets.**
  - Insomniac's "Ultimate Trim" (*Sunset Overdrive*, GDC 2015) is one standard layout of one-direction strips with 45° normal-map bevels, so low-poly 90° edges read as bevelled [61][62].
  - Materials swap without touching UVs, and vertex colour plus noise adds painted variation. A small team covered a 1.4×2.4 km world.
  - Frozenbyte's rules: grid divisible by 10; flat blend edges (normal 128,128,255); alpha-test pseudo-decals are fine; never alpha-blend the trim material [60].
  - Star Citizen builds tileable materials as coordinated sets from shared Substance presets [63].
- **URP decals [64].**
  - DBuffer renders into a decal buffer during opaques; it needs a DepthNormal prepass and offers up to Albedo Normal MAOS.
  - Screen Space renders after opaques with normals from depth; Normal Blend Low/Medium/High = 1/3/5 depth samples.
  - Decals aren't SRP-batched (property blocks) but are GPU-instanced.
- **Wet surfaces (Lagarde) [23].**
  - factor = lerp(1, 0.2, porosity); albedo ×= lerp(1, factor, wet); gloss = lerp(1, gloss, lerp(1, factor, 0.5·wet)).
  - Without a porosity map, porosity ≈ saturate(((1−gloss) − 0.5)/0.4). Metals don't darken.
  - Puddles take the vertex normal and smoothness 1.
  - *Resident Evil 2* remake's graphics keywords were "wetness" and "darkness" [65].
- **POM.** Shader Graph's POM node runs `Steps` linear-search taps and fades at a `LOD Threshold` mip [66].

### 5.2 What we will do

1. **Texel density.**
   - 512 px/m within 3 m of walkable space, 256 px/m above that.
   - Hero kit gets a 4×-tiled detail normal.
   - The Blender build fails any asset more than ±25% off target.
2. **Station trim sheet** (2048²; BC7 / BC5 / BC7):
   - Strips for iron plate, rivet rows, brass bands, pipe wraps and grating, with 45° bevel normals.
   - Most kit maps to it, so there are fewer materials and fewer SRP Batcher state changes.
3. **`SG_KitLit`** (SRP-Batcher compatible).
   - Vertex colour: R = cavity grime, G = convex edge wear (bright brass or bare iron), B = wetness.
   - The Blender scripts bake R and G with **Dirty Vertex Colors**: cavities → dirt, convex → highlight, with angle, blur and Normalize controls [67].
   - Cost: one noise fetch plus ALU.
4. **Hangar wetness.**
   - wet = max(vertex B, splash mask up to 1.5 m above the pool × noise), plus wall drip streaks scrolling at 0.1 m/s.
   - Floor puddles: smoothness 0.95, flattened normals.
5. **Decals.**
   - Every tier: signage, stencils and rust streaks are mesh decals (alpha-tested, SRP-batched).
   - Medium: URP Screen Space decals with Normal Blend Low. High: DBuffer with Albedo Normal MAOS. Max Draw Distance 30 m.
6. **Detail maps.** URP Lit Detail Inputs on at most 6 hero materials; each feature is a variant that costs SRP Batcher batches [68].
7. **POM.** High only: grating and rivet plates, 8–16 steps, LOD Threshold 3. Medium uses single-tap Parallax Mapping.
8. **Bevels.** 2–4 cm chamfers plus Blender's Weighted Normal modifier (face area, Keep Sharp) instead of baked normals on the kit [69]. Bake normal maps only for hero props.
9. **CC0 inputs.**
   - Poly Haven: CC0, commercial use, no attribution [70].
   - ambientCG: CC0 1.0, raw files may ship [71].
   - Use them for grunge masks, detail normals and noise sources, logged in `Credits.md`.

## 6. Lighting

### 6.1 AAA practice and URP facts

- **Alien: Isolation.**
  - Deferred lighting with many dynamic lights; particles lit in their own G-buffer; up to 1M compute-shader particles; runtime radiosity [35].
  - Analog grit from screens re-recorded via VHS on tube TVs, plus a film-grain option [72], with the 1979 film as the bible (Fox supplied 3 TB of production material) [73].
- **Metro Exodus (non-RT path).**
  - Deferred + RSM/voxel GI + volumetric atmospherics + clustered lights/IBL/SSR, resolved by TAA.
  - 4A notes SSAO "misses interior occlusion" while ray-traced AO darkens enclosed spaces [74][75]. So large-scale darkness must come from baked GI, not SSAO.
- **APV (URP 17).** 4×4×4 probe bricks with default spacing 1–27 m; per-pixel sampling of the 8 nearest probes; streaming; Lighting Scenarios blended at runtime [76].
- **Light units and colour.**
  - URP has no physical light units (HDRP only) [57], but it has Kelvin via "Filter and Temperature" [40].
  - Candle 1,850 K, incandescent 2,400 K, studio tungsten 3,200 K, warm white 2,700 K, cool white 5,000 K, daylight 6,500 K [77]. Sodium 1,400–2,700 K, "white" HPS about 2,500 K [78].
- **SSAO [79].** Downsample removes 75% of pixels; going from 4 to 8 samples doubles cost; blur High = bilateral (3 passes), Medium = Gaussian (2), Low = Kawase (1).
- **Tonemapping [80].** Neutral barely shifts hue; ACES adds contrast and hue/saturation shifts, and grades in ACES space.
- **Bloom [81].** Defaults: threshold 0.9, scatter 0.7, 6 iterations; Downscale cuts cost.

### 6.2 What we will do

1. **Lightmaps + APV** (already baked).
   - Lightmaps can't blend. For a scripted power failure, make the failing hangar lights realtime unshadowed Forward+ lights.
   - Bake two APV Lighting Scenarios ("mains" and "emergency red") and blend them over 0.5 s.
   - L1 on Low/Medium, L2 on High.
2. **Probes.** One baked, box-projected probe per zone: 128 px on Low, 256 px elsewhere, 1 m blend distance. No realtime probes.
3. **Colour temperatures.**
   - Sodium floods 2,000 K with a slight yellow-green filter; tungsten cages 2,700 K; tired fluorescent tubes 4,000–5,000 K with a green filter; lamps 5,200 K; emergency #FF3A26.
   - In place of physical units, keep a relative-intensity ladder: lamp 1.0, flood 0.6, cage bulb 0.25, instrument emissive 0.05.
4. **Cookies.**
   - Cubemap cookies on caged bulbs give cage shadows without 6-face point shadow maps. Pass 2 found one hidden point light costing 180–340 casters.
   - The lamp cookie gets a hot core, rings and lens grime.
5. **SSAO.**
   - Low: off (lightmaps plus the AO in `_MAS`).
   - Medium: Depth, Downsample, 4 samples, Kawase, 0.3 m radius, 25 m falloff.
   - High: Depth Normals, 8 samples, bilateral.
6. **Grade (every tier).**
   - ACES with HDR grading, one LUT fetch, so one look everywhere. Fall back to Neutral + LUT on Low if it costs.
   - Saturation −20, teal-lifted shadows, warm highlights, contrast +10, vignette 0.2.
   - Grain 0.1–0.2 after upscaling [84].
   - Camera dithering on: dark teal gradients band at 8 bits, and INSIDE dithered against banding [85].
   - CA only in the helmet view.
7. **Bloom.** Quarter res / 4 iterations on Low, half / 5 on Medium, half / 6 + HQ filtering on High. Keep Pass 2's clamp 8 and interior threshold 1.3.

## 7. Performance

- **Upscaling.**
  - URP offers Bilinear, Nearest-Neighbor, FSR 1 and STP; no DLSS or FSR 2. STP can't combine with dynamic resolution [82].
  - FSR 1: modes at 77 / 67 / 59 / 50% scale. At 4K it costs ≤1.0 ms on RTX 2060S-class GPUs and ≤0.6 ms on an RTX 3060 Ti. It runs after tonemapping and AA [84].
  - STP needs compute, SM 5.0 and TAA, and filters more heavily on desktop [83].
  - Plan:
    - Low keeps FSR 1 at 0.77.
    - Medium tries STP 0.77 only after testing ghosting on marine snow and the interior-proxy camera.
    - High uses STP 0.87 instead of MSAA 2×, which also forces resolves of the opaque and depth copies.
- **LOD.**
  - LOD Groups on the sub exterior (25k / 10k / 3k), the ruins and set pieces.
  - Cross-fade on High only, with Bayer dithering, which is cheaper than Blue Noise [17].
  - Mesh LOD (6.2+) keeps all LODs in one mesh, but its cross-fade needs the GPU Resident Drawer [86]. Use it with hard switches on ruin props.
- **GPU Resident Drawer.**
  - Needs Forward+, compute shaders (not GLES) and MeshRenderers; adds BRG variants. It helps CPU-bound scenes with many copies of one mesh [87].
  - Our measurement: +0.2 ms GPU and +0.1 ms CPU on unique props, so it stays off (PerfReport).
  - Retest only if the ruins are a few meshes repeated many times. GPU occlusion culling needs it and pays only with heavy occlusion of high-vertex objects [88].
- **SRP Batcher.** Every custom graph keeps the `UnityPerMaterial` CBUFFER and uses no property blocks [89].
- **Occlusion culling.** Keep the baked data, make the planar camera use it, and build the ruins with occluder walls.
- **Mipmap streaming.** The Memory Budget covers streamed and non-streamed textures, and Max Level Reduction caps mip loss [90]. Set the budget to ≈1.5× measured texture memory.
- **Compression.**
  - Desktop guidance: RGB BC1 at 4 bpp, RGBA BC7 at 8 bpp, HDR BC6H [92].
  - Keep BC1 / BC5 / BC7, but move dark, gradient-heavy albedos to BC7, because BC1 bands in murky fog.
- **Shadows.** No sun shadows. Spot tiers 256/512/1024; 1/2/4 shadowed lights per frame. Exclude the sub's own hull from its lamps' casters.
- **Overdraw.** At most 3 transparent layers anywhere; check with the Rendering Debugger. No full-screen transparent quads.
- **Half resolution.**
  - The opaque copy, Medium SSAO, the volumetric march, planar reflection, and quarter-res bloom on Low.
  - Sea of Thieves composites clouds at quarter resolution [2].

## 8. HDRP note

**What HDRP would add:**
- The Water System: pool/river/ocean, FFT up to 3 bands, foam, procedural caustics, underwater, deformers and CPU height queries, at about 4 ms GPU on current consoles [56].
- Volumetric fog with local volumes [31].
- Physically based sky, physical light units, SSGI, SSR, ray tracing, DLSS/FSR 2 and subsurface scattering [57].

**Why we stay on URP:**
1. 1080p60 on an Iris Xe is URP territory. HDRP's water alone takes about 4 ms on consoles several times faster.
2. All our content is URP: Shader Graph targets, renderer features, the UI Toolkit HUD and the 256-variant Lit.
3. Unity 6.5 put HDRP in maintenance mode and deprecated the Built-in RP [93][94]. New rendering lands in URP: SSR is targeted for 6.7 [26], and Surface Cache GI (realtime diffuse GI, compute fallback) is previewing for 6.7 LTS [95].

Crest 5.10.2 notes "Unity 6.7 Volumetric Fog support URP" [48], hinting at first-party URP volumetric fog; check again at 6.7.

## 9. References

1. Tessendorf, *Simulating Ocean Water* — https://jtessen.people.clemson.edu/reports/papers_files/coursenotes2004.pdf
2. Ang et al., *The Technical Art of Sea of Thieves*, SIGGRAPH 2018 — https://history.siggraph.org/wp-content/uploads/2022/09/2018-Talks-Ang_The-Technical-Art-of-Sea-of-Thieves.pdf
3. fxguide, *Assassin's Creed III: the tech behind the action* — https://www.fxguide.com/?p=38193
4. Simon Schreibt, *Black Flag waterplane* — https://simonschreibt.de/gat/black-flag-waterplane/
5. Advances 2016 (*Rendering Rapids in Uncharted 4*) — https://advances.realtimerendering.com/s2016/index.html
6. Wave particles (Uncharted 3/4) — https://github.com/acskyline/wave-particles-with-interactive-vortices
7. Crest technical documentation — https://crest.readthedocs.io/en/4.9/user/technical-information.html
8. Advances 2017 (Crest) — https://advances.realtimerendering.com/s2017/index.html
9. Advances 2019 (*Multi-resolution Ocean Rendering in Crest*) — https://advances.realtimerendering.com/s2019/index.htm
10. GPU Gems ch. 1, *Effective Water Simulation from Physical Models* — https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-1-effective-water-simulation-physical-models
11. Catlike Coding, *Waves* — https://catlikecoding.com/unity/tutorials/flow/waves/
12. Catlike Coding, *Looking Through Water* — https://catlikecoding.com/unity/tutorials/flow/looking-through-water/
13. Johanson, *Projected grid* — https://fileadmin.cs.lth.se/graphics/theses/projects/projgrid
14. GPU Gems 2 ch. 2, *GPU-Based Geometry Clipmaps* — https://developer.nvidia.com/gpugems/gpugems2/part-i-geometric-complexity/chapter-2-terrain-rendering-using-gpu-based-geometry
15. *Snell's window* — https://en.wikipedia.org/wiki/Snell%27s_window
16. Shader Graph Scene Color node — https://docs.unity3d.com/Packages/com.unity.shadergraph@17.0/manual/Scene-Color-Node.html
17. URP Asset reference — https://docs.unity3d.com/6/Documentation/Manual/urp/universalrp-asset.html
18. Boat Attack — https://github.com/Unity-Technologies/BoatAttack ; license https://raw.githubusercontent.com/Unity-Technologies/BoatAttack/master/LICENSE.md
19. SubmitRenderRequest in `beginCameraRendering` (Unity staff) — https://discussions.unity.com/t/rendersinglecamera-is-obsolete-but-the-suggested-solution-has-error/898627?page=2
20. Boat Attack `PlanarReflections.cs` — https://raw.githubusercontent.com/Unity-Technologies/BoatAttack/master/Packages/com.verasl.water-system/Scripts/Rendering/PlanarReflections.cs
21. URP Forward+ — https://docs.unity.cn/Manual/urp/rendering/forward-plus-rendering-path.html
22. URP reflection probes — https://docs.unity3d.com/6000.0/Documentation/Manual/urp/lighting/reflection-probes-introduction.html
23. Lagarde, *Physically based wet surfaces* — https://seblagarde.wordpress.com/2013/04/14/water-drop-3b-physically-based-wet-surfaces/
24. Pope & Fry 1997 absorption data (OMLC) — https://omlc.org/spectra/water/data/pope97.txt ; https://omlc.org/spectra/water/abs/pope97.html
25. Kd(490) Jerlov classification — https://repository.ias.ac.in/98963
26. URP SSR preview — https://discussions.unity.com/t/preview-of-screen-space-reflections-for-urp/1721494
27. Zaneveld & Pegau 2003, *Robust underwater visibility parameter* — https://misclab.umeoce.maine.edu/ftp/classes/OO2017/readings/Zaneveld_visibility_OX2003.pdf
28. Quilez, *Fog* — https://iquilezles.org/articles/fog/
29. Wronski, *Volumetric Fog*, SIGGRAPH 2014 — https://bartwronski.com/wp-content/uploads/2014/08/bwronski_volumetric_fog_siggraph2014.pdf ; https://bartwronski.com/publications/
30. Hillaire, *Physically Based and Unified Volumetric Rendering in Frostbite* — https://www.slideshare.net/DICEStudio/physically-based-and-unified-volumetric-rendering-in-frostbite ; https://advances.realtimerendering.com/s2015/index.html
31. HDRP Fog — https://docs.unity3d.com/Packages/hdrp/manual/Override-Fog.html
32. Kovalovs, *Volumetric Effects of The Last of Us Part II* — https://history.siggraph.org/learning/volumetric-effects-of-the-last-of-us-part-two-by-kovalovs
33. Valient, *Killzone Shadow Fall* GDC 2014 — https://www.slideshare.net/slideshow/killzone-shadow-fall-gdc2014-valient-killzonegraphics/35308676
34. GPU Gems 3 ch. 13, *Volumetric Light Scattering as a Post-Process* — https://developer.nvidia.com/gpugems/gpugems3/part-ii-light-and-shadows/chapter-13-volumetric-light-scattering-post-process
35. Alien: Isolation engine (DSOGaming) — https://www.dsogaming.com/news/alien-isolations-engine-supports-up-to-a-million-particles-via-computer-shaders/
36. Crest underwater — https://crest.readthedocs.io/en/4.23.0/user/underwater.html
37. URP Full Screen Pass Renderer Feature — https://docs.unity3d.com/Manual/urp/renderer-features/renderer-feature-full-screen-pass.html
38. URP Render Graph: write a render pass — https://docs.unity3d.com/cn/current/Manual/urp/render-graph-write-render-pass.html
39. CristianQiu, Unity-URP-Volumetric-Light — https://github.com/CristianQiu/Unity-URP-Volumetric-Light (sources: `Runtime/VolumetricFogVolumeComponent.cs`, `Runtime/VolumetricFogRenderPass.cs`)
40. URP Light component — https://docs.unity3d.com/Manual/urp/light-component.html
41. URP performance settings — https://docs.unity3d.com/Manual/urp/optimize-for-better-performance.html
42. GPU Gems ch. 2, *Rendering Water Caustics* — https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-2-rendering-water-caustics
43. URP Particles Unlit — https://docs.unity3d.com/Manual/urp/particles-unlit-shader.html
44. Crest (GitHub) — https://github.com/wave-harmonic/crest ; https://github.com/crest-ocean/crest
45. Crest Water 5 (Asset Store) — https://assetstore.unity.com/packages/tools/particles-effects/crest-water-5-oceans-rivers-lakes-268614
46. Crest 5 requirements — https://docs.crest.waveharmonic.com/Manual/GettingStarted/Requirements.html
47. Crest 5 performance guide — https://docs.crest.waveharmonic.com/Manual/Guides/PerformanceGuide.html
48. Crest 5 release notes — https://docs.crest.waveharmonic.com/About/History.html
49. Unity Asset Store EULA — https://unity.com/legal/as-terms
50. Unity Companion License — https://unity.com/legal/licenses/unity-companion-license
51. Oceana-URP — https://github.com/ZloyKorovanovich/Oceana-URP
52. Ocean-Simulation (Mozobo) — https://github.com/Mozobo/Ocean-Simulation/
53. FFT-Ocean (gasgiant) — https://github.com/gasgiant/FFT-Ocean
54. FFT-Ocean-URP — https://github.com/supercoderrrrr/FFT-Ocean-URP
55. Unity.Environment.Ocean — https://github.com/EggyStudio/Unity.Environment.Ocean
56. Unity blog, *New HDRP water system* — https://unity.com/blog/engine-platform/new-hdrp-water-system-in-2022-lts-and-2023-1
57. Render pipeline feature comparison — https://docs.unity3d.com/6000.1/Documentation/Manual/render-pipelines-feature-comparison.html
58. URP-Fog-Volumes — https://github.com/sinnwrig/URP-Fog-Volumes
59. RebusFarm, *Texel density basics* — https://rebusfarm.net/blog/texel-density-basics-every-artist-should-know
60. Frozenbyte, *Tile Textures and Trimsheets* — https://wiki.frozenbyte.com/index.php/3D_Asset_Workflow:_Tile_Textures_and_Trimsheets
61. Olsen, *The Ultimate Trim*, GDC 2015 — https://gdcvault.com/play/1022323/The-Ultimate-Trim-Texturing-Techniques
62. *The Ultimate Trim* summary (DTF) — https://dtf.ru/gamedev/3902797-idealnye-tehniki-teksturirovaniya
63. Adobe, *Star Citizen texturing* — https://www.adobe.com/products/substance3d/magazine/star-citizen-texturing-sci-fi-open-world-game-substance.html
64. URP Decal Renderer Feature reference — https://docs.unity3d.com/Manual/urp/renderer-feature-decal-reference.html
65. Capcom on *Resident Evil 2* ("wetness and darkness") — https://wccftech.com/resident-evil-2-graphics-movie-like/amp/
66. Shader Graph POM node — https://docs.unity3d.com/Packages/com.unity.shadergraph@17.1/manual/Parallax-Occlusion-Mapping-Node.html
67. Blender vertex paint (Dirty Vertex Colors) — https://docs.blender.org/manual/en/latest/sculpt_paint/vertex_paint/editing.html
68. URP Complex Lit / detail inputs — https://docs.unity3d.com/Manual/urp/shader-complex-lit.html
69. Blender Weighted Normal modifier — https://docs.blender.org/manual/en/latest/modeling/modifiers/normals/weighted_normal.html
70. Poly Haven license — https://polyhaven.com/license
71. ambientCG license — https://docs.ambientcg.com/license/
72. Engadget, *Alien: Isolation* interview — https://www.engadget.com/2014-10-07-alien-isolation-launch-interview.html
73. Kotaku, *Alien: Isolation* art design — https://kotaku.com/alien-isolation-10-year-art-design-original-film-1851452422
74. 4A Games, *Exploring the Ray Traced Future in Metro Exodus*, GTC 2019 — https://developer.download.nvidia.com/video/gputechconf/gtc/2019/presentation/s9985-exploring-ray-traced-future-in-metro-exodus.pdf
75. NVIDIA, *Global Illumination in Metro Exodus* — https://developer.nvidia.com/blog/global-illumination-in-metro-exodus
76. URP Adaptive Probe Volumes — https://docs.unity3d.com/Manual/urp/probevolumes-concept.html
77. *Color temperature* — https://en.wikipedia.org/wiki/Color_temperature
78. *Sodium-vapor lamp* — https://en.wikipedia.org/wiki/Sodium-vapor_lamp
79. URP SSAO reference — https://docs.unity3d.com/Manual/urp/ssao-renderer-feature-reference.html
80. URP Tonemapping — https://docs.unity3d.com/6000.0/Documentation/Manual/urp/post-processing-tonemapping.html
81. URP Bloom — https://docs.unity3d.com/6/Documentation/Manual/urp/post-processing-bloom.html
82. Unity upscalers by pipeline — https://docs.unity.com/en-us/engine/6000.7/manual/cameras/resolution-scale/introduction ; https://docs.unity3d.com/6/Documentation/Manual/resolution-scale-introduction.html
83. URP STP — https://docs.unity3d.com/6000.0/Documentation/Manual/urp/stp/stp-upscaler.html
84. AMD FSR 1 — https://gpuopen.com/fidelityfx-superresolution/
85. Gjøl & Svendsen, *Low Complexity, High Fidelity: INSIDE Rendering*, GDC 2016 — https://gdcvault.com/play/1023002/Low-Complexity-High-Fidelity-INSIDE
86. Mesh LOD — https://docs.unity3d.com/Manual/lod/mesh-lod-landing.html ; https://docs.unity3d.com/Manual/lod/lod-transitions-mesh-lod.html
87. GPU Resident Drawer — https://docs.unity3d.com/6000.0/Documentation/Manual/urp/gpu-resident-drawer.html
88. GPU occlusion culling — https://docs.unity3d.com/6000.4/Documentation/Manual/urp/gpu-culling.html
89. SRP Batcher — https://docs.unity3d.com/6000.0/Documentation/Manual/SRPBatcher-landing.html
90. Mipmap streaming — https://docs.unity3d.com/Manual/TextureStreaming-configure.html
91. Unity 6.4 upgrade guide — https://docs.unity3d.com/6000.4/Documentation/Manual/UpgradeGuideUnity64.html ; Render Graph in 6.3: https://discussions.unity.com/t/render-graph-updates-in-unity-6-3/1668122
92. Texture formats by platform — https://docs.unity3d.com/6000.0/Documentation/Manual/texture-choose-format-by-platform.html
93. What's new in Unity 6.5 — https://docs.unity3d.com/Manual/WhatsNewUnity65.html
94. CG Channel, *Unity 6.5* — https://www.cgchannel.com/2026/06/unity-releases-unity-6-5-discover-5-key-features-for-cg-artists/
95. Surface Cache GI preview — https://discussions.unity.com/t/surface-cache-gi-preview/1720494

Project sources: `Docs/PerfReport.md`, `Docs/Pass_2_Critique.md`, `Docs/StyleGuide.md`.
