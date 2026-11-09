// CRT screen for the Company terminals and the helm's dash CRT (playtest pass C).
// Samples the terminal's UI render texture through curved glass: barrel distortion, scanlines, a glass vignette,
// optional flicker and colour fringing (global toggles from the Comfort settings), a boot line, and a phosphor that
// is never quite black. Output is HDR so the text blooms faintly.
Shader "SubGame/CrtScreen"
{
    Properties
    {
        _MainTex ("Screen", 2D) = "black" {}
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Brightness ("Brightness", Float) = 1.7
        _Black ("Black level", Color) = (0.018, 0.024, 0.024, 1)
        _Power ("Power", Range(0, 1)) = 1
        _BootLine ("Boot line", Range(0, 1)) = 1
        _ScanCount ("Scanline count", Float) = 240
        _Bulge ("Curvature", Range(0, 0.3)) = 0.09
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Unlit"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Tint;
                float _Brightness;
                float4 _Black;
                float _Power;
                float _BootLine;
                float _ScanCount;
                float _Bulge;
            CBUFFER_END

            // Comfort toggles (GameSettings): 0 or 1.
            float _CrtScanlines;
            float _CrtCurvature;
            float _CrtFlicker;
            float _CrtChroma;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float2 Barrel(float2 uv, float k)
            {
                float2 c = uv * 2.0 - 1.0;
                c *= 1.0 + k * dot(c, c);
                return c * 0.5 + 0.5;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = Barrel(i.uv, _Bulge * _CrtCurvature);
                float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);

                half3 col;
                if (_CrtChroma > 0.5)
                {
                    float2 d = (uv - 0.5) * 0.0045;
                    col.r = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + d).r;
                    col.g = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).g;
                    col.b = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv - d).b;
                }
                else
                {
                    col = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
                }

                // Scanlines: a soft dark line between phosphor rows.
                float s = 0.5 + 0.5 * cos(uv.y * _ScanCount * 6.2831853);
                col *= lerp(1.0, 0.70 + 0.30 * s, _CrtScanlines);

                // Glass vignette (always: it is the tube, not an effect).
                float2 v = uv * (1.0 - uv);
                col *= pow(saturate(v.x * v.y * 18.0), 0.22);

                // Flutter (off by default).
                col *= 1.0 - 0.05 * _CrtFlicker * (0.5 + 0.5 * sin(_Time.y * 59.0) * sin(_Time.y * 7.3));

                // Boot: a bright line that opens vertically, then the picture.
                float open = step(abs(uv.y - 0.5) * 2.0, _BootLine);
                float bootGlow = (1.0 - saturate(abs(uv.y - 0.5) * 220.0)) * (1.0 - _BootLine) * 4.0;
                col = col * open + bootGlow * half3(1.0, 0.85, 0.65);

                half3 outc = max(col * _Tint.rgb * _Brightness, _Black.rgb) * _Power * inside;
                outc = MixFog(outc, i.fog);
                return half4(outc, 1.0);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Unlit/DEPTHONLY"
        UsePass "Universal Render Pipeline/Unlit/DEPTHNORMALSONLY"
    }

    Fallback Off
}
