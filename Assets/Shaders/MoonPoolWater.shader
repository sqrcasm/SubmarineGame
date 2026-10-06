// The moon pool's surface (playtest pass D1, GFX-002; WaterTechDecision.md). A transparent, premultiplied surface over
// the scene the UnderwaterVolume pass has already absorbed:
//   - four Gerstner waves in the vertex stage (analytic normals), faded out at the pool walls, plus two scrolling
//     detail normals;
//   - from above: Schlick Fresnel (F0 0.02), the box-projected hangar probe, GGX glints from every hangar light
//     (Forward+ loop), a faint lit body, and contact foam where the water meets the hull and the walls;
//   - from below: Snell's window (the hangar shows through inside 48.6 degrees), total internal reflection outside it.
Shader "SubGame/MoonPoolWater"
{
    Properties
    {
        _NormalA ("Detail normal A", 2D) = "bump" {}
        _NormalB ("Detail normal B", 2D) = "bump" {}
        _Detail ("Detail: tiling A, tiling B, strength, far fade (m)", Vector) = (0.35, 0.6, 0.35, 30)
        _Scroll ("Scroll A xy, B zw (m/s)", Vector) = (0.035, 0.02, -0.025, 0.03)
        _WaveA ("Wave A: dir xz, wavelength, amplitude", Vector) = (1, 0.15, 4.0, 0.03)
        _WaveB ("Wave B", Vector) = (-0.35, 1, 2.3, 0.015)
        _WaveC ("Wave C", Vector) = (0.7, -0.6, 1.3, 0.008)
        _WaveD ("Wave D", Vector) = (-0.8, -0.45, 0.7, 0.004)
        _Steepness ("Steepness Q", Range(0, 1)) = 0.55
        _Grid ("Grid size (m) xz, edge fade (m)", Vector) = (8, 28, 0.6, 0)
        _PerceptualRoughness ("Perceptual roughness", Range(0.01, 0.5)) = 0.07
        _BodyColor ("Lit body (linear)", Color) = (0.004, 0.018, 0.02, 1)
        _UnderColor ("Underside, total internal reflection (linear)", Color) = (0.003, 0.014, 0.016, 1)
        _FoamColor ("Foam", Color) = (0.62, 0.66, 0.64, 1)
        _Foam ("Foam: contact distance (m), strength", Vector) = (0.35, 0.7, 0, 0)
        _GlintClamp ("Glint clamp", Float) = 30
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_NormalA); SAMPLER(sampler_NormalA);
            TEXTURE2D(_NormalB); SAMPLER(sampler_NormalB);

            CBUFFER_START(UnityPerMaterial)
                float4 _NormalA_ST;
                float4 _NormalB_ST;
                float4 _Detail;
                float4 _Scroll;
                float4 _WaveA;
                float4 _WaveB;
                float4 _WaveC;
                float4 _WaveD;
                float _Steepness;
                float4 _Grid;
                float _PerceptualRoughness;
                float4 _BodyColor;
                float4 _UnderColor;
                float4 _FoamColor;
                float4 _Foam;
                float _GlintClamp;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float crest : TEXCOORD3;
                float fogFactor : TEXCOORD4;
            };

            // One Gerstner wave: w = (dir.x, dir.z, wavelength, amplitude). c = sqrt(g/k).
            void Gerstner(float4 w, float2 xz, float q, float amp, inout float3 offset, inout float3 dn, inout float crest)
            {
                float2 d = normalize(w.xy);
                float k = 6.2831853 / max(w.z, 0.01);
                float c = sqrt(9.81 / k);
                float a = w.w * amp;
                float th = k * (dot(d, xz) - c * _TimeParameters.x);
                float s, co;
                sincos(th, s, co);
                float qa = q * a;
                offset += float3(d.x * qa * co, a * s, d.y * qa * co);
                dn += float3(d.x * k * a * co, q * k * a * s, d.y * k * a * co);
                crest += a * s;
            }

            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(input.positionOS.xyz);
                // Fade the waves at the pool walls so the surface never pulls away from them.
                float2 edge = min(input.uv, 1.0 - input.uv) * _Grid.xy;
                float amp = saturate(min(edge.x, edge.y) / max(_Grid.z, 0.01));
                float3 offset = 0, dn = 0;
                float crest = 0;
                float q = _Steepness / 4.0;
                Gerstner(_WaveA, p.xz, q, amp, offset, dn, crest);
                Gerstner(_WaveB, p.xz, q, amp, offset, dn, crest);
                Gerstner(_WaveC, p.xz, q, amp, offset, dn, crest);
                Gerstner(_WaveD, p.xz, q, amp, offset, dn, crest);
                p += offset;
                o.positionWS = p;
                o.normalWS = normalize(float3(-dn.x, 1.0 - dn.y, -dn.z));
                o.positionCS = TransformWorldToHClip(p);
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.crest = crest;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float3 DetailNormal(float3 n, float3 p, float fade)
            {
                float2 uvA = p.xz * _Detail.x + _TimeParameters.x * _Scroll.xy;
                float2 uvB = p.xz * _Detail.y + _TimeParameters.x * _Scroll.zw;
                float3 a = UnpackNormal(SAMPLE_TEXTURE2D(_NormalA, sampler_NormalA, uvA));
                float3 b = UnpackNormal(SAMPLE_TEXTURE2D(_NormalB, sampler_NormalB, uvB));
                float2 slope = (a.xy + b.xy) * _Detail.z * fade;
                return normalize(n + float3(slope.x, 0.0, slope.y));
            }

            float GGX(float nh, float roughness)
            {
                float a2 = roughness * roughness * roughness * roughness;
                float d = nh * nh * (a2 - 1.0) + 1.0;
                return a2 / (PI * d * d + 1e-6);
            }

            float3 Glint(Light light, float3 n, float3 v, float roughness)
            {
                float3 l = light.direction;
                float nl = saturate(dot(n, l));
                if (nl <= 0.0) return 0;
                float3 h = normalize(l + v);
                float nh = saturate(dot(n, h));
                float vh = saturate(dot(v, h));
                float f = 0.02 + 0.98 * pow(1.0 - vh, 5.0);
                float nv = max(saturate(dot(n, v)), 0.05);
                float spec = GGX(nh, roughness) * f / (4.0 * nv);
                return light.color * light.distanceAttenuation * light.shadowAttenuation * spec * nl;
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 p = i.positionWS;
                float3 toCam = _WorldSpaceCameraPos - p;
                float dist = length(toCam);
                float3 v = toCam / max(dist, 1e-4);
                float fade = saturate(1.0 - dist / max(_Detail.w, 1.0));
                float3 n = DetailNormal(normalize(i.normalWS), p, 0.35 + 0.65 * fade);
                float2 screenUV = i.screenPos.xy / i.screenPos.w;

                bool below = _WorldSpaceCameraPos.y < p.y;
                if (below)
                {
                    // Looking up from inside the water: Snell's window, TIR outside it.
                    float3 inc = -v;                               // incident direction, going up
                    float cosI = dot(inc, n);
                    float window = smoothstep(0.62, 0.70, cosI);
                    float fw = 0.02 + 0.98 * pow(1.0 - saturate(cosI), 5.0);
                    float transmit = window * (1.0 - fw);
                    float3 under = _UnderColor.rgb * (0.6 + 0.4 * saturate(1.0 - cosI));
                    float a = 1.0 - transmit;
                    return half4(under * a, a);
                }

                float nv = saturate(dot(n, v));
                float fresnel = 0.02 + 0.98 * pow(1.0 - nv, 5.0);
                float roughness = _PerceptualRoughness;

                // Environment: the hangar's box-projected probe.
                float3 r = reflect(-v, n);
                float3 env = GlossyEnvironmentReflection(r, p, roughness, 1.0, screenUV);

                // Glints from every light that reaches the pool (Forward+ cluster loop, as URP Lit does).
                float3 glints = 0;
                InputData inputData = (InputData)0;
                inputData.positionWS = p;
                inputData.normalizedScreenSpaceUV = screenUV;
                Light mainLight = GetMainLight();
                glints += Glint(mainLight, n, v, roughness);
                #if defined(_ADDITIONAL_LIGHTS)
                    uint count = GetAdditionalLightsCount();
                    #if USE_CLUSTER_LIGHT_LOOP
                        [loop] for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
                        {
                            Light dl = GetAdditionalLight(li, p, half4(1, 1, 1, 1));
                            glints += Glint(dl, n, v, roughness);
                        }
                    #endif
                    LIGHT_LOOP_BEGIN(count)
                        Light light = GetAdditionalLight(lightIndex, p, half4(1, 1, 1, 1));
                        glints += Glint(light, n, v, roughness);
                    LIGHT_LOOP_END
                #endif
                glints = min(glints, _GlintClamp);

                // Contact foam: thin water over something solid, broken up by the ripples.
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float surfaceEye = i.screenPos.w;
                float thickness = max(0.0, sceneEye - surfaceEye);
                float foam = 1.0 - saturate(thickness / max(_Foam.x, 0.01));
                float breakup = saturate(0.5 + (n.x - n.z) * 6.0 + 0.3 * sin(_TimeParameters.x * 1.2 + dot(p.xz, float2(3.1, 2.3))));
                foam = smoothstep(0.35, 0.9, foam * breakup) * _Foam.y;
                float3 ambient = SampleSH(float3(0, 1, 0));
                float3 foamLit = _FoamColor.rgb * (ambient + 0.15);

                // A faint body: light scattered back up out of the top of the water.
                float3 body = _BodyColor.rgb * (1.0 - fresnel) * (1.0 + 0.6 * saturate(i.crest * 20.0));

                float alpha = saturate(fresnel + foam);
                float3 col = env * fresnel + glints + body;
                col = lerp(col, foamLit, foam);
                col = MixFog(col, i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
