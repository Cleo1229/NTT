// SCENE1 高度霧的一層霧片（Scene1Atmosphere 疊好幾層水平面片做出貼地的霧）。
// 不用深度貼圖也不做光線步進（Quest 上太貴）：每層只是一張半透明面片，霧的紋理用兩張反方向流動的雜訊相乘，
// 離中心越遠越淡（_Radius），整體濃度由程式每幀設 _Fade（CUE 淡入淡出）。
Shader "NTT/FogSheet"
{
    Properties
    {
        _Color("Color (霧的顏色，A = 濃度)", Color) = (1, 1, 1, 0.15)
        _NoiseTex("Noise (可重複的雜訊)", 2D) = "gray" {}
        _NoiseScale("Noise Scale (每公尺重複幾次)", Float) = 0.35
        _FlowSpeed("Flow Speed (公尺/秒)", Float) = 0.04
        _Contrast("Contrast (雜訊對比，越大越一團一團)", Range(0.5, 4)) = 1.6
        _Radius("Radius (公尺，外面淡掉)", Float) = 4
        _EdgeSoftness("Edge Softness (外圈多寬淡掉，0~1)", Range(0.05, 1)) = 0.6
        _Fade("Fade (程式控制 0~1)", Range(0, 1)) = 1
        _LayerPhase("Layer Phase (每層錯開的雜訊位置)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "FogSheet"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _NoiseTex_ST;
                float _NoiseScale;
                float _FlowSpeed;
                half _Contrast;
                float _Radius;
                half _EdgeSoftness;
                half _Fade;
                float _LayerPhase;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uvA : TEXCOORD0;
                float2 uvB : TEXCOORD1;
                float2 local : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 ws = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(ws);
                float t = _Time.y * _FlowSpeed;
                float2 p = ws.xz * _NoiseScale + _LayerPhase;
                output.uvA = p + float2(t, t * 0.6);
                output.uvB = p * 1.7 + float2(-t * 0.8, t * 0.3) + 0.37;
                // 面片本身是以中心為原點的模型座標，外圈淡掉用它算（不受錨點位置影響）
                output.local = input.positionOS.xz * length(UNITY_MATRIX_M._m00_m10_m20);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half a = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, input.uvA).r;
                half b = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, input.uvB).r;
                half n = saturate(pow(saturate(a * b * 2.0h), _Contrast) * 1.6h);
                half r = length(input.local) / max(_Radius, 1e-3);
                half edge = 1.0h - smoothstep(1.0h - _EdgeSoftness, 1.0h, r);
                return half4(_Color.rgb, _Color.a * n * edge * _Fade);
            }
            ENDHLSL
        }
    }
}
