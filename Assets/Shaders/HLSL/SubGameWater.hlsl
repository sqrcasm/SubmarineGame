// Water surface for SG_WaterSurface (URP Lit, transparent, both faces). Cheap by design: two scrolling normal maps,
// depth-faded colour and opacity from the scene depth (no opaque texture / refraction grab), view fresnel, and a
// contact foam band where the surface meets hulls and walls. Seen from below it turns into a darker, mirror-like lid.
#ifndef SUBGAME_WATER_INCLUDED
#define SUBGAME_WATER_INCLUDED

void WaterSurface_float(float3 PositionWS, float4 ScreenPos, float SceneEye, float Time,
                        UnityTexture2D NormalA, UnityTexture2D NormalB,
                        float4 ShallowColor, float4 DeepColor, float4 FoamColor, float4 Params, float4 Scroll, float4 Optics,
                        out float3 BaseColor, out float3 NormalTS, out float Smoothness, out float Alpha, out float3 Emission)
{
    // Two normal layers in world XZ at different scales and directions; whiteout blend.
    float2 uvA = PositionWS.xz * Params.x + Time * Scroll.xy;
    float2 uvB = PositionWS.xz * (Params.x * 1.73) + Time * Scroll.zw;
    float3 nA = UnpackNormal(SAMPLE_TEXTURE2D(NormalA.tex, NormalA.samplerstate, uvA));
    float3 nB = UnpackNormal(SAMPLE_TEXTURE2D(NormalB.tex, NormalB.samplerstate, uvB));
    float3 n = normalize(float3(nA.xy + nB.xy, nA.z * nB.z));
    n.xy *= Params.y;
    NormalTS = normalize(n);

    // Water thickness behind this pixel (eye-space metres): drives colour, opacity and foam.
    float surfaceEye = ScreenPos.w;
    float thickness = max(0.0, SceneEye - surfaceEye);
    float fade = saturate(thickness / max(0.01, Params.z));
    float3 col = lerp(ShallowColor.rgb, DeepColor.rgb, fade);

    float3 toCam = _WorldSpaceCameraPos - PositionWS;
    float3 V = normalize(toCam);
    float fresnel = pow(1.0 - saturate(abs(V.y)), Optics.y);

    // Contact foam, broken up by the ripples so it never reads as a clean outline.
    float foam = 1.0 - saturate(thickness / max(0.01, Params.w));
    float breakup = saturate(0.55 + (nA.x - nB.y) * 1.6 + 0.25 * sin(Time * 1.3 + dot(PositionWS.xz, float2(2.7, 3.1))));
    foam = smoothstep(0.3, 0.85, foam * breakup) * FoamColor.a;

    Alpha = saturate(lerp(Optics.w, Optics.z, fade) + fresnel * 0.4 + foam);
    BaseColor = lerp(col, FoamColor.rgb, foam);
    Smoothness = lerp(Optics.x, 0.35, foam);
    Emission = ShallowColor.rgb * 0.06 * (1.0 - fade);

    // Underside (camera below the surface): darker lid that brightens toward grazing angles (total internal reflection).
    if (toCam.y < 0.0)
    {
        BaseColor = DeepColor.rgb * 0.7 + ShallowColor.rgb * 0.25 * fresnel;
        Alpha = saturate(0.45 + fresnel * 0.5);
        Emission = ShallowColor.rgb * 0.12 * (1.0 - fresnel);
        Smoothness = Optics.x;
    }
}

#endif
