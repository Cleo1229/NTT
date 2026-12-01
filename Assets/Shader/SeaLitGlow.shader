Shader "Custom/SeaLitGlow"
{
    // 完整連續的海面 (無格子) + URP Lit 光照 + 物件接觸時的「藍眼淚」光暈
    // 浪的公式與 SeaFloater.cs 相同: 物件空間 xz → y
    Properties
    {
        [Header(Wave  (same formula as SeaFloater))]
        _GeneralWaveSpeed("General Wave Speed", Float) = 1.5
        _WaveSpeedA("Wave Speed A", Float) = 1
        _WaveSpeedB("Wave Speed B", Float) = 0.7
        _WaveHeight("Wave Height", Float) = 0.3
        _WaveFrequency("Wave Frequency", Float) = 1.5
        _SeaLevel("Sea Level", Float) = 0

        [Header(Water Look)]
        _DeepColor("Deep Color", Color) = (0.02, 0.07, 0.22, 1)
        _ShallowColor("Crest / Shallow Color", Color) = (0.08, 0.45, 0.65, 1)
        _CrestMix("Crest Mix", Range(0, 1)) = 0.6
        _Smoothness("Smoothness", Range(0, 1)) = 0.9
        _DetailNormal("Detail Ripple Strength", Range(0, 1)) = 0.25
        _DetailScale("Detail Ripple Scale", Float) = 3
        _DetailSpeed("Detail Ripple Speed", Float) = 0.6

        [Header(Dreamy Rim)]
        _RimColor("Rim Color", Color) = (0.55, 0.45, 1.0, 1)
        _RimPower("Rim Power", Range(0.5, 8)) = 3
        _RimIntensity("Rim Intensity", Range(0, 3)) = 0.6

        [Header(Dissolve)]
        _Dissolve("Dissolve (0 = full sea, 1 = gone)", Range(0, 1)) = 0
        _DissolveSweep("Sweep (0 = random noise, 1 = from center)", Range(0, 1)) = 0.35
        _DissolveCenter("Dissolve Center (object space XZ)", Vector) = (0, 0, 0, 0)
        _DissolveRadius("Dissolve Radius (object space)", Float) = 12
        _DissolveNoiseScale("Dissolve Noise Scale", Float) = 0.6
        _DissolveSoft("Dissolve Edge Width", Range(0.01, 0.5)) = 0.12
        [HDR] _DissolveEdgeColor("Dissolve Edge Color", Color) = (0.2, 0.9, 1.6, 1)
        _DissolveEdgeIntensity("Dissolve Edge Intensity", Range(0, 6)) = 2

        [Header(Contact Glow  (Blue Tears))]
        [HDR] _GlowColor("Glow Color", Color) = (0.1, 0.8, 1.6, 1)
        [HDR] _GlowColor2("Glow Edge Color", Color) = (0.35, 0.2, 1.2, 1)
        _GlowIntensity("Glow Intensity", Range(0, 10)) = 2.5
        _GlowRadiusMul("Glow Radius Multiplier", Range(0.1, 5)) = 1.2
        _GlowSpread("Glow Extra Spread (world)", Range(0, 5)) = 0.6
        _GlowFalloff("Glow Falloff", Range(0.2, 6)) = 2
        _CoreGlow("Core Glow", Range(0, 3)) = 1
        _RingGlow("Ripple Ring Glow", Range(0, 3)) = 0.8
        _RingFrequency("Ripple Ring Frequency", Float) = 9
        _RingSpeed("Ripple Ring Speed", Float) = 1.6
        _SparkleScale("Sparkle Scale", Float) = 9
        _SparkleThreshold("Sparkle Threshold", Range(0, 0.99)) = 0.62
        _SparkleGlow("Sparkle Glow", Range(0, 6)) = 2.5
        _SparkleSpeed("Sparkle Drift Speed", Float) = 0.25
        _IdleSparkle("Idle Sparkle (no objects)", Range(0, 1)) = 0.04
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "SeaWaves.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _GeneralWaveSpeed, _WaveSpeedA, _WaveSpeedB, _WaveHeight, _WaveFrequency, _SeaLevel;
            half4 _DeepColor, _ShallowColor;
            float _CrestMix, _Smoothness, _DetailNormal, _DetailScale, _DetailSpeed;
            half4 _RimColor;
            float _RimPower, _RimIntensity;
            half4 _GlowColor, _GlowColor2;
            float _GlowIntensity, _GlowRadiusMul, _GlowSpread, _GlowFalloff, _CoreGlow, _RingGlow;
            float _RingFrequency, _RingSpeed, _SparkleScale, _SparkleThreshold, _SparkleGlow, _SparkleSpeed, _IdleSparkle;
            float _Dissolve, _DissolveSweep, _DissolveRadius, _DissolveNoiseScale, _DissolveSoft, _DissolveEdgeIntensity;
            float4 _DissolveCenter;
            half4 _DissolveEdgeColor;
        CBUFFER_END

        // Set by SeaGlowController.cs (global)
        float4 _SeaGlowA[32];   // x = world X, y = world Z, z = radius, w = strength
        float _SeaGlowCount;

        // Wave: same formula as SeaWaveMath.cs (SeaWaves.hlsl).  p = object space position
        // NTT 改：原本兩道垂直的正弦波會形成規則格子，改成 SeaWaves.hlsl 的 5 道多方向波
        float3 SeaDisplace(float3 p, out float3 nOS, out float h01)
        {
            float t = _Time.y * _GeneralWaveSpeed;
            float3 w = SeaWaveHeight(p.xz, t, _WaveFrequency, _WaveHeight, _WaveSpeedA, _WaveSpeedB);
            p.y = w.x + _SeaLevel;
            nOS = normalize(float3(-w.y, 1.0, -w.z));
            h01 = saturate(w.x / max(_WaveHeight, 1e-4) * 0.5 + 0.5);   // 0 trough .. 1 crest
            return p;
        }
        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float ValueNoise(float2 uv)
        {
            float2 i = floor(uv);
            float2 f = frac(uv);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash21(i);
            float b = Hash21(i + float2(1, 0));
            float c = Hash21(i + float2(0, 1));
            float d = Hash21(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        // NTT 加：閃點用的平滑雜訊。原本的 ValueNoise 是在方格格點放隨機值再內插，看得出一格一格的方塊。
        // 格點的隨機方向用整數雜湊：Hash21 是浮點乘法，GPU 編譯器重排運算時相鄰三角形算同一個格點會差一點點，
        // 結果就完全不同，出現接縫和三角形；整數運算沒有這個問題
        uint HashU(int2 c)
        {
            uint2 v = uint2(c) * 1664525u + 1013904223u;
            v.x += v.y * 1664525u;
            v.y += v.x * 1664525u;
            v ^= v >> 16u;
            v.x += v.y * 1664525u;
            v.y += v.x * 1664525u;
            v ^= v >> 16u;
            return v.x ^ v.y;
        }

        float2 GradDir(int2 c)
        {
            float a = (HashU(c) & 0xFFFFFFu) * (6.2831853 / 16777216.0);
            return float2(cos(a), sin(a));
        }

        // Simplex noise（三角形格子，看不出方向性的格線）。回傳約 -1..1
        float SimplexNoise(float2 p)
        {
            const float K1 = 0.366025404;   // (√3 - 1) / 2
            const float K2 = 0.211324865;   // (3 - √3) / 6
            float2 i = floor(p + (p.x + p.y) * K1);
            float2 a = p - i + (i.x + i.y) * K2;
            float m = step(a.y, a.x);
            float2 o = float2(m, 1.0 - m);
            float2 b = a - o + K2;
            float2 c = a - 1.0 + 2.0 * K2;
            float3 h = max(0.5 - float3(dot(a, a), dot(b, b), dot(c, c)), 0.0);
            int2 ii = int2(i);
            int2 io = int2(o);
            float3 n = h * h * h * h * float3(dot(a, GradDir(ii)), dot(b, GradDir(ii + io)), dot(c, GradDir(ii + int2(1, 1))));
            return dot(n, 70.0);
        }

        // 兩層錯開的 simplex 疊起來，對應到 0..1
        float SmoothSparkleNoise(float2 p)
        {
            float2 q = float2(dot(p, float2(0.80, 0.60)), dot(p, float2(-0.60, 0.80))) * 1.93 + 31.7;
            float n = SimplexNoise(p) * 0.65 + SimplexNoise(q) * 0.35;
            return saturate(0.5 + n * 0.55);
        }

        // Dissolve threshold: returns (T - D). < 0 means dissolved (clip).
        // outputs edge = 0..1 glow amount right at the dissolve border.
        float DissolveValue(float2 xzOS, out float edge)
        {
            float n = ValueNoise(xzOS * _DissolveNoiseScale) * 0.55
                    + ValueNoise(xzOS * _DissolveNoiseScale * 2.3 + 17.3) * 0.30
                    + ValueNoise(xzOS * _DissolveNoiseScale * 5.1 + 71.9) * 0.15;
            float d = saturate(distance(xzOS, _DissolveCenter.xz) / max(_DissolveRadius, 0.001));
            float T = lerp(n, d, _DissolveSweep);
            float D = lerp(-_DissolveSoft, 1.0, _Dissolve);
            float g = saturate((T - D) / _DissolveSoft);   // 1 = intact, 0 = about to vanish
            edge = (1.0 - g) * step(0.0001, _Dissolve);
            return T - D - 0.0001;
        }
        ENDHLSL

        // ------------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float  h01        : TEXCOORD2;
                half   fogFactor  : TEXCOORD3;
                float2 xzOS       : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 nOS; float h01;
                float3 pOS = SeaDisplace(IN.positionOS.xyz, nOS, h01);

                OUT.positionWS = TransformObjectToWorld(pOS);
                OUT.normalWS = TransformObjectToWorldNormal(nOS);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.h01 = h01;
                OUT.xzOS = IN.positionOS.xz;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            // Blue-tears glow at world xz. returns (glow amount)
            float GlowAt(float2 xz)
            {
                float t = _Time.y;
                // NTT 改：ValueNoise → SmoothSparkleNoise（原本的方塊紋路看起來「一塊一塊」）
                float sparkleNoise = SmoothSparkleNoise(xz * _SparkleScale + float2(t * _SparkleSpeed, -t * _SparkleSpeed * 0.7));
                float sparkle = smoothstep(_SparkleThreshold, 1.0, sparkleNoise);

                float glow = sparkle * _IdleSparkle;

                int n = (int)min(_SeaGlowCount, 32.0);
                for (int i = 0; i < n; i++)
                {
                    float4 g = _SeaGlowA[i];
                    float d = distance(xz, g.xy);
                    float r = max(g.z, 0.01) * _GlowRadiusMul;
                    float R = r + _GlowSpread;

                    float core = pow(saturate(1.0 - d / R), _GlowFalloff);
                    float wave = 0.5 + 0.5 * sin(d * _RingFrequency - t * _RingSpeed);
                    float ring = pow(wave, 4.0) * saturate(1.0 - d / (R * 1.8));
                    float sp = sparkle * saturate(1.0 - d / (R * 1.5));

                    glow += g.w * (core * _CoreGlow + ring * _RingGlow + sp * _SparkleGlow);
                }
                return glow * _GlowIntensity;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float dissolveEdge;
                clip(DissolveValue(IN.xzOS, dissolveEdge));

                float3 posWS = IN.positionWS;
                float3 V = GetWorldSpaceNormalizeViewDir(posWS);
                float3 N = normalize(IN.normalWS);

                // fine ripples (cheap, scrolling)
                float t = _Time.y * _DetailSpeed;
                // NTT 改：細部漣漪也改成斜向（原本沿 x/z 軸，同樣有格子感）
                float2 q = posWS.xz * _DetailScale;
                float2 q1 = float2(dot(q, float2(0.80, 0.60)), dot(q, float2(-0.60, 0.80)));
                float2 q2 = float2(dot(q, float2(0.28, -0.96)), dot(q, float2(0.96, 0.28)));
                float2 rip = float2(sin(q1.x + t) + sin(q2.y * 1.3 - t * 1.2),
                                    sin(q1.y + t * 0.8) + sin(q2.x * 1.7 + t * 0.6));
                N = normalize(N + float3(rip.x, 0, rip.y) * 0.05 * _DetailNormal);

                float fres = pow(1.0 - saturate(dot(N, V)), _RimPower);
                float3 albedo = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(IN.h01 * _CrestMix + fres * 0.3));

                float glow = GlowAt(posWS.xz);
                float3 glowCol = lerp(_GlowColor2.rgb, _GlowColor.rgb, saturate(glow * 0.5));

                float3 emission = glowCol * glow + _RimColor.rgb * fres * _RimIntensity
                                + _DissolveEdgeColor.rgb * (dissolveEdge * _DissolveEdgeIntensity);

                // Unlit: base color + emission (rim / blue-tears glow / dissolve edge)
                half4 col = half4(albedo + emission, 1);
                col.rgb = MixFog(col.rgb, IN.fogFactor);
                // NTT 加：抖色。黑到灰的暗部漸層在 8-bit 畫面（Quest 沒開 HDR）會出現一階一階的色帶，
                // 每個像素加減不到 1 階的隨機值，色帶就會變成連續的漸層（肉眼看不到雜點）
                float dither = Hash21(IN.positionCS.xy + frac(_Time.y) * 17.0) - 0.5;
                col.rgb = max(col.rgb + dither / 255.0, 0.0);
                return col;
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 xzOS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 nOS; float h01;
                float3 pOS = SeaDisplace(IN.positionOS.xyz, nOS, h01);
                float3 posWS = TransformObjectToWorld(pOS);
                float3 nWS = TransformObjectToWorldNormal(nOS);

            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDir = normalize(_LightPosition - posWS);
            #else
                float3 lightDir = _LightDirection;
            #endif
                float4 posCS = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, lightDir));
            #if UNITY_REVERSED_Z
                posCS.z = min(posCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                posCS.z = max(posCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                OUT.positionCS = posCS;
                OUT.xzOS = IN.positionOS.xz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float e;
                clip(DissolveValue(IN.xzOS, e));
                return 0;
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 xzOS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                float3 nOS; float h01;
                float3 pOS = SeaDisplace(IN.positionOS.xyz, nOS, h01);
                OUT.positionCS = TransformObjectToHClip(pOS);
                OUT.xzOS = IN.positionOS.xz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float e;
                clip(DissolveValue(IN.xzOS, e));
                return 0;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
