// Underwater volume (playtest pass D1, GFX-001/003/004; WaterTechDecision.md). Two full-screen passes injected
// before transparents by URP's Full Screen Pass feature, no colour copy:
//   pass 0 "Absorb"    Blend DstColor Zero : scene × T, T = exp(-sigma_t · water path) per channel (red dies first)
//   pass 1 "Inscatter" Blend One One       : + in-scatter × (1 - T), the Snell's window and the sea seen from above
// The water path of each pixel's ray runs from the near plane to the scene depth, clipped to the sea (y < sea level)
// and minus the air boxes (the hangar's pocket above its pool, the sub's cabin), so the hangar, the cabin and the
// dome view all come out right and a camera on the surface splits along a per-pixel waterline with a dark meniscus.
// The flooded airlock (milestone 2) is water inside the cabin's air box: its box is added back.
// Parameters are globals set by UnderwaterEnvironment every frame.
Shader "SubGame/UnderwaterVolume"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        float4 _UW_SigmaT;      // xyz extinction per channel (1/m), w path scale (the lamps' light travels out and back)
        float4 _UW_Inscatter;   // rgb in-scatter radiance (HDR), a 1 when the pass is on
        float4 _UW_Params;      // x sea level (y), y max distance, z water level at the camera, w meniscus half-width (m)
        float4 _UW_Sky;         // rgb light just under the surface (Snell's window), a window edge softness
        float4 _UW_SkyAbove;    // rgb sky seen in the sea surface from above
        float4x4 _UW_AirBox[4]; // world -> unit box [-0.5, 0.5]^3
        float _UW_AirBoxCount;
        float4x4 _UW_WaterBox;  // the flooded airlock's water (inside the cabin's air box), world -> unit box
        float _UW_WaterBoxOn;

        static const float Far = 1e6;

        float2 BoxInterval(float4x4 m, float3 o, float3 d)
        {
            float3 lo = mul(m, float4(o, 1.0)).xyz;
            float3 ld = mul((float3x3)m, d);
            ld = (abs(ld) < 1e-7) ? (ld >= 0.0 ? 1e-7 : -1e-7) : ld;
            float3 inv = 1.0 / ld;
            float3 a = (-0.5 - lo) * inv;
            float3 b = (0.5 - lo) * inv;
            float3 tn = min(a, b), tf = max(a, b);
            return float2(max(max(tn.x, tn.y), tn.z), min(min(tf.x, tf.y), tf.z));
        }

        struct Ray
        {
            float3 o;      // camera
            float3 d;      // unit direction
            float t0;      // near plane along the ray
            float t1;      // scene hit along the ray
            bool sky;      // nothing hit
        };

        Ray BuildRay(float2 uv)
        {
            Ray r;
            float raw = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                r.sky = raw <= 1e-6;
            #else
                r.sky = raw >= 1.0 - 1e-6;
            #endif
            float3 p = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
            r.o = _WorldSpaceCameraPos;
            float3 v = p - r.o;
            float dist = length(v);
            r.d = v / max(dist, 1e-5);
            float3 fwd = -UNITY_MATRIX_V[2].xyz;
            r.t0 = _ProjectionParams.y / max(dot(r.d, fwd), 1e-3);
            r.t1 = r.sky ? _UW_Params.y : dist;
            return r;
        }

        // The flooded airlock (milestone 2): the ray's length inside its water, which the cabin's air box took away.
        float LockWater(Ray r)
        {
            if (_UW_WaterBoxOn < 0.5) return 0.0;
            float2 b = BoxInterval(_UW_WaterBox, r.o, r.d);
            return max(0.0, min(b.y, r.t1) - max(b.x, r.t0));
        }

        // Length of the ray inside water: below the sea level and outside every air box, plus the flooded airlock.
        float WaterPath(Ray r, out float tSurface)
        {
            float sea = _UW_Params.x;
            float w0 = r.t0, w1 = r.t1;
            float lockWater = LockWater(r);
            tSurface = Far;
            if (abs(r.d.y) > 1e-6)
            {
                float ts = (sea - r.o.y) / r.d.y;
                if (ts > 0.0) tSurface = ts;
                if (r.d.y > 0.0) w1 = min(w1, ts);
                else w0 = max(w0, ts);
            }
            else if (r.o.y >= sea)
            {
                return lockWater;
            }

            float len = max(0.0, w1 - w0);
            if (len <= 0.0) return lockWater;

            // Air boxes: clip each to [w0, w1], then subtract the union (insertion-sort the intervals, merge).
            float2 iv[4];
            int n = 0;
            int count = (int)_UW_AirBoxCount;
            [unroll] for (int i = 0; i < 4; i++)
            {
                iv[i] = float2(0, 0);
                if (i < count)
                {
                    float2 b = BoxInterval(_UW_AirBox[i], r.o, r.d);
                    b.x = max(b.x, w0);
                    b.y = min(b.y, w1);
                    if (b.y > b.x) { iv[n] = b; n++; }
                }
            }

            [unroll] for (int a = 1; a < 4; a++)
            {
                [unroll] for (int b2 = a; b2 > 0; b2--)
                {
                    if (b2 < n && iv[b2].x < iv[b2 - 1].x)
                    {
                        float2 tmp = iv[b2];
                        iv[b2] = iv[b2 - 1];
                        iv[b2 - 1] = tmp;
                    }
                }
            }

            float air = 0.0, end = -Far;
            [unroll] for (int k = 0; k < 4; k++)
            {
                if (k < n)
                {
                    float s = max(iv[k].x, end);
                    air += max(0.0, iv[k].y - s);
                    end = max(end, iv[k].y);
                }
            }

            return max(0.0, len - air) + lockWater;
        }

        float3 Transmittance(float path)
        {
            return exp(-_UW_SigmaT.xyz * path * _UW_SigmaT.w);
        }

        // Dark, slightly refracting line where the lens meets the water (camera on the surface).
        float Meniscus(Ray r)
        {
            float3 pn = r.o + r.d * r.t0;
            float h = pn.y - _UW_Params.z;
            float w = _UW_Params.w;
            return w > 0.0 ? 1.0 - smoothstep(0.0, w, abs(h)) : 0.0;
        }

        // Fresnel of the sea surface for a ray coming down onto it from above (0 when the ray doesn't).
        float FresnelAbove(Ray r, float tSurface)
        {
            if (r.o.y < _UW_Params.x || r.d.y >= 0.0 || tSurface >= r.t1) return 0.0;
            return 0.02 + 0.98 * pow(1.0 - saturate(-r.d.y), 5.0);
        }

        // A ray that reaches the sea level from below: the bright Snell's window inside the 97-degree cone, total
        // internal reflection (in-scatter) outside it; from above: the sky in the sea's Fresnel.
        float3 SurfaceLight(Ray r, float tSurface)
        {
            float sea = _UW_Params.x;
            float3 c = 0;
            if (r.o.y < sea && r.d.y > 0.0 && tSurface < r.t1 + 0.01)
            {
                float edge = 0.6613;    // cos(48.6 deg): the critical angle
                float soft = _UW_Sky.a;
                float wobble = sin(r.d.x * 23.0 + _TimeParameters.x * 0.9) * sin(r.d.z * 19.0 - _TimeParameters.x * 0.7) * 0.012;
                float inside = smoothstep(edge - soft, edge + soft, r.d.y + wobble);
                float3 t = Transmittance(tSurface - r.t0);
                c = _UW_Sky.rgb * t * inside * (0.35 + 0.65 * r.d.y * r.d.y);
            }
            else
            {
                c = _UW_SkyAbove.rgb * FresnelAbove(r, tSurface);
            }

            return c;
        }
        ENDHLSL

        Pass
        {
            Name "Absorb"
            Blend DstColor Zero
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_UW_Inscatter.a < 0.5) return half4(1, 1, 1, 1);
                Ray r = BuildRay(input.texcoord);
                float tSurface;
                float path = WaterPath(r, tSurface);
                float3 t = Transmittance(path) * (1.0 - FresnelAbove(r, tSurface));
                t *= 1.0 - 0.75 * Meniscus(r);
                return half4(t, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Inscatter"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_UW_Inscatter.a < 0.5) return half4(0, 0, 0, 0);
                Ray r = BuildRay(input.texcoord);
                float tSurface;
                float path = WaterPath(r, tSurface);
                float3 t = Transmittance(path);
                float3 c = _UW_Inscatter.rgb * (1.0 - t) * (1.0 - FresnelAbove(r, tSurface)) + SurfaceLight(r, tSurface);
                c *= 1.0 - Meniscus(r);
                return half4(c, 0.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
