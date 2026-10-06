# Water Tech Decision

Pass D1 (graphics). The options, measurements and references are in [`GraphicsResearch.md`](GraphicsResearch.md)
§2–4 and §7; this page records the decision and the scope actually built.

## The water this game has

| Where | What the player sees | How often |
|---|---|---|
| Open water, 40–300 m | A volume: 25–40 m of visibility, lit by the sub's lamps and the station's floods, black beyond | Most of every dive |
| The moon pool (air pocket, 40 m down) | A surface seen from the hangar deck (every session), from inside it while swimming, from below when leaving | Every session |
| The sea surface (y = +40) | Only from below, in the shallow band near the station: a bright Snell's window | Leaving and returning |
| A waterline | The camera crossing the moon-pool surface while swimming | Often |

There is no horizon ocean, no shoreline, no boat on the surface. That decides most of what follows.

## Decision

**Custom URP HLSL water, no third-party ocean.** Four parts:

1. **`SubGame/MoonPoolWater` surface shader** (all tiers, features by tier):
   - four Gerstner waves (λ 4.0 / 2.3 / 1.3 / 0.7 m, A 3 / 1.5 / 0.8 / 0.4 cm, Σ Q·k·A ≤ 0.6, c = √(g/k)) on a 0.25 m grid
     (0.5 m on Low), plus two scrolling detail normals and a macro normal against tiling;
   - Schlick Fresnel with F0 0.02, specular from every hangar light (Forward+), the box-projected hangar reflection
     probe;
   - refraction through the Opaque Texture on Medium and High (half resolution), a depth tint on Low;
   - below the surface the same Beer–Lambert absorption as the volume, so the hull and the pool walls fade with depth;
   - contact foam from the depth difference, broken by the ripples; crest scatter toward the nearest flood;
   - from below: refraction with total internal reflection past 48.6°, so the hangar shows through a bright window.
2. **`UnderwaterVolume` full-screen pass** (all tiers; URP Full Screen Pass Renderer Feature, before transparents):
   - per pixel, the length of the camera ray that runs through water: clipped at the sea plane and at the air boxes
     (the hangar's air pocket above its water level, the sub's cabin while the camera is aboard);
   - T = e^(−σₜ·path) per channel and colour·T + inscatter·(1 − T), with σₜ and the in-scatter colour from the depth
     band (§3.2 of the research; red dies first);
   - the waterline: each pixel's near-plane point is tested against the local water level, and a dark refracting
     meniscus marks the line; it replaces the screen overlay quad (GFX-003);
   - Snell's-window glow when looking up in the shallow band.
   Measured cost goes in `PerfReport.md`. If Low can't afford it, Low falls back to the per-band exponential fog it
   uses today (the research's plan); the look stays the same family because the fog colours come from the same
   coefficients.
3. **`SubGame/SeaSurface`**: a large normal-mapped plane at y = +40 seen from below (Snell's window, TIR outside the
   97° cone, in-scatter colour beyond). No clipmap or displacement: at 20–40 m below, waves aren't resolvable, and
   nothing in the game reaches the surface.
4. **Light in the water** (GFX-005, GFX-009):
   - lamp beams stay as cone meshes on every tier, with a soft depth intersection, a near-camera fade, a forward-scatter
     term, two noise octaves and per-channel absorption along the beam;
   - marine snow lit only inside the beams;
   - sun shafts modulated by the caustic texture and faded out by about 60 m;
   - caustics as the existing directional cookie with a depth fade.

## Why

- **Fit.** Our water is a volume and an enclosed pool. FFT cascades, foam simulation, shoreline and buoyancy tooling
  (what the ocean packages sell) would be unused cost.
- **Licence and access.** The one complete Render-Graph-proven package, Crest 5, is a per-seat Asset Store licence
  (a purchase, which the brief rules out, and closed source in a shared repo). The free options are Built-in-only
  (Crest 4), prototypes or single-maintainer projects (`GraphicsResearch.md` §4 table).
- **Control.** One Gerstner function serves the shader and the C# buoyancy; the absorption maths is shared by the
  volume pass, the moon-pool underside and the beams, so every view of the water agrees.
- **No Render Graph C#.** The volume pass uses URP's built-in Full Screen Pass feature with our shader; only the
  material parameters are driven from C#.

## Not doing (and why)

| Item | Reason |
|---|---|
| Sea-surface clipmap, FFT | Never seen up close (the game has no surface play). |
| Planar reflection for the moon pool (High) | The box-projected probe plus Forward+ specular already shows the floods; a second camera costs 0.5–0.9 ms GPU and 0.3–0.5 ms CPU. Revisit if the pool still reads flat. |
| Raymarched volumetric lamps (CristianQiu package, High) | Adds a third-party render feature for one tier; the improved cones carry the look on all tiers. Logged as a High-tier follow-up. |
| Docking wake ripple simulation | Low visual return for the cost; the contact foam marks the hull line. |

## Tiers

| Feature | Low (Iris Xe) | Medium (GTX 1650) | High (RTX 3060) |
|---|---|---|---|
| Moon pool | 0.5 m grid, depth tint, probe, foam | 0.25 m grid, + refraction | same as Medium |
| Volume pass | on if ≤ 0.4 ms, else band fog | on | on |
| Waterline | in the volume pass | same | same |
| Beams | improved cones | same | same |
| Marine snow | 0.45× | 1× | 1.4× |
