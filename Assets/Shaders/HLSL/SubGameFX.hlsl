// Custom functions for the FX Shader Graphs: fake volumetric light shafts / headlight cones, the sonar CRT,
// pulsing bioluminescence and the camera waterline overlay. All per-pixel math only; no extra passes.
#ifndef SUBGAME_FX_INCLUDED
#define SUBGAME_FX_INCLUDED

// Water extinction from the UnderwaterVolume pass (xyz per channel, 1/m). Transparents draw after that pass, so the
// shafts dim with their distance from the camera themselves.
float4 _UW_SigmaT;

// Additive shaft on a cone or quad mesh. UV.y runs from the light source (0) to the far end (1).
void LightShaft_float(float3 PositionWS, float3 NormalWS, float4 ScreenPos, float SceneEye, float Time, float4 UV,
                      UnityTexture2D ShaftTex, float4 Tint, float4 Params,
                      out float3 Color, out float Alpha)
{
    float3 V = normalize(_WorldSpaceCameraPos - PositionWS);
    float facing = saturate(abs(dot(normalize(NormalWS), V)));
    float edge = pow(facing, Params.w);                                  // fade the silhouette (no hard cone edges)
    float along = saturate(UV.y);
    float lengthFade = (1.0 - along) * (1.0 - along) * saturate(along * 10.0);
    float soft = saturate((SceneEye - ScreenPos.w) / max(0.01, Params.y)); // soft where it meets geometry
    float nearFade = saturate((ScreenPos.w - 0.4) / 2.0);                // don't fill the screen when inside it
    float2 nuv = float2(UV.x * 2.0 + Time * Params.z * 0.03, UV.y * 0.8 - Time * Params.z * 0.06);
    float noise = SAMPLE_TEXTURE2D(ShaftTex.tex, ShaftTex.samplerstate, nuv).r;
    float a = edge * lengthFade * soft * nearFade * (0.45 + 0.55 * noise) * Params.x;
    // Through the water between the shaft and the eye, per channel (red goes first).
    float3 t = exp(-_UW_SigmaT.xyz * ScreenPos.w * 0.85);
    Color = Tint.rgb * t / max(max(t.r, t.g), max(t.b, 1e-4));
    Alpha = saturate(a * max(max(t.r, t.g), t.b));
}

// Sonar CRT: rotating sweep with a phosphor trail, range rings, crosshair and a few contacts lit by the sweep.
void SonarScreen_float(float4 UV, float Time, float4 Tint, float4 Params, out float3 Color)
{
    float2 p = UV.xy * 2.0 - 1.0;
    float r = length(p);
    float ang = atan2(p.y, p.x);
    float sweep = frac(Time * Params.x) * 6.2831853 - 3.1415926;
    float behind = frac((sweep - ang) / 6.2831853);
    float trail = pow(1.0 - behind, 7.0);
    float rings = (1.0 - smoothstep(0.0, 0.025, abs(frac(r * Params.y + 0.5) - 0.5))) * 0.22;
    float cross = (1.0 - smoothstep(0.0, 0.012, abs(p.x))) * 0.18 + (1.0 - smoothstep(0.0, 0.012, abs(p.y))) * 0.18;
    float blips = 0.0;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float fi = (float)i;
        float2 b = float2(sin(fi * 12.9 + 1.3), cos(fi * 7.1 + 0.4)) * (0.3 + 0.17 * fi);
        float lit = pow(1.0 - frac((sweep - atan2(b.y, b.x)) / 6.2831853), 4.0);
        blips += (1.0 - smoothstep(0.0, 0.05, length(p - b))) * lit;
    }
    float mask = 1.0 - smoothstep(0.96, 1.0, r);
    float scan = 0.9 + 0.1 * sin(UV.y * 420.0 + Time * 30.0);
    Color = Tint.rgb * (trail * 0.85 + rings + cross + blips * 2.2 + 0.05 + Params.w) * mask * scan * Params.z;
}

// Bioluminescent glow: pulsing additive card, phase-shifted by position so neighbours don't blink in unison.
void Bioluminescence_float(float3 PositionWS, float4 UV, float Time, UnityTexture2D GlowTex, float4 Tint, float4 Params,
                           out float3 Color, out float Alpha)
{
    float phase = dot(PositionWS, float3(0.71, 1.37, 0.53)) * Params.w;
    float pulse = 0.5 + 0.5 * sin(Time * Params.y + phase);
    pulse = 1.0 - Params.z + Params.z * pulse * pulse;
    // T_FX_Glow keeps the falloff in alpha (RGB is white): sampling .r drew every card as a solid square.
    float mask = SAMPLE_TEXTURE2D(GlowTex.tex, GlowTex.samplerstate, UV.xy).a;
    Color = Tint.rgb * Params.x;
    Alpha = saturate(mask * pulse);
}

// Near-plane quad on the camera: tints whatever part of the view is below the water line and draws a thin wobbling
// meniscus where the line crosses the lens. WaterLevel comes from a global set by UnderwaterEnvironment.
void WaterlineOverlay_float(float3 PositionWS, float Time, float WaterLevel, float4 Tint, float4 LineColor, float4 Params,
                            out float3 Color, out float Alpha)
{
    float wobble = sin(PositionWS.x * Params.z + Time * 2.3) * Params.y + sin(PositionWS.z * Params.z * 0.7 - Time * 1.7) * Params.y * 0.6;
    float h = PositionWS.y - (WaterLevel + wobble);
    float below = 1.0 - smoothstep(-Params.w, Params.w, h);
    float lineMask = 1.0 - smoothstep(Params.x * 0.4, Params.x, abs(h));
    Color = lerp(Tint.rgb, LineColor.rgb, lineMask);
    Alpha = saturate(below * Tint.a + lineMask * LineColor.a);
}

#endif
