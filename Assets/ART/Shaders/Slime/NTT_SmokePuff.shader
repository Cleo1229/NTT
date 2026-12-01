// 手部 slime 在 CUE7 合掌時化成的黑煙：面向相機的煙團，邊緣柔、用雜訊貼圖侵蝕（隨壽命越來越破碎、越淡）。
// 頂點色：rgb = 顏色，a = 不透明度；uv2.x = 這團煙的壽命進度 0..1，uv2.y = 隨機種子
Shader "NTT/SmokePuff"
{
    Properties
    {
        _Noise("Noise (侵蝕用雜訊)", 2D) = "gray" {}
        _NoiseScale("Noise Scale", Float) = 0.35
        _NoiseMin("Noise Min (拉回 0..1 用)", Range(0, 1)) = 0.1
        _NoiseMax("Noise Max", Range(0, 1)) = 0.8
        _Softness("Edge Softness", Range(0.05, 1)) = 0.45
        _Erode("Erode (壽命結束時被侵蝕多少)", Range(0, 1)) = 0.75
        _ErodeStart("Erode Start (壽命多少之後才開始散掉)", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SmokePuff"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial)
                float4 _Noise_ST;
                float _NoiseScale;
                half _NoiseMin, _NoiseMax;
                half _Softness, _Erode, _ErodeStart;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 life : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 life : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                output.life = input.life;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p = input.uv * 2 - 1;
                half r = length(p);
                half body = 1 - smoothstep(1 - _Softness, 1, r);

                // 兩層雜訊（各自往不同方向慢慢轉），壽命越後面門檻越高 → 煙團一塊塊散掉
                float life = input.life.x;
                float seed = input.life.y;
                float a1 = seed * 6.28 + life * 1.5;
                float2 q1 = float2(p.x * cos(a1) - p.y * sin(a1), p.x * sin(a1) + p.y * cos(a1));
                half n1 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, q1 * 0.5 * _NoiseScale + seed * 3.1).r;
                half n2 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, p * 0.9 * _NoiseScale - seed * 1.7 + life * 0.3).r;
                half n = saturate(((n1 * 0.6 + n2 * 0.4) - _NoiseMin) / max(_NoiseMax - _NoiseMin, 1e-3));
                // 前段不侵蝕（煙先完整冒出來），_ErodeStart 之後才一塊塊散掉。
                // 每團煙只取到貼圖的一小塊，那一塊的數值可能比整張平均低很多，太早侵蝕會整團消失
                half th = saturate((life - _ErodeStart) / max(1 - _ErodeStart, 1e-3)) * _Erode;
                half erode = smoothstep(th, th + 0.3, n);

                half a = body * erode * input.color.a;
                return half4(input.color.rgb, a);
            }
            ENDHLSL
        }
    }
}
