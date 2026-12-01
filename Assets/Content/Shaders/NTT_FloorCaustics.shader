// SCENE1 大燈照在地上的水波光紋（深海光線穿過水面的焦散）：兩張反方向流動的焦散紋取較小值（只剩交會的亮線，
// 會不斷變形），外圈淡掉，疊加發光。貼圖用 Content/Textures/Cocoon_Ripple_Noise.png（焦散灰階圖）。
Shader "NTT/FloorCaustics"
{
    Properties
    {
        _Color("Color (光紋顏色，A = 亮度)", Color) = (0.8, 0.92, 1, 0.5)
        _CausticTex("Caustic (焦散灰階圖，可重複)", 2D) = "black" {}
        _Scale("Scale (每公尺重複幾次)", Float) = 0.6
        _Speed("Speed (流動速度)", Float) = 0.05
        _Sharpness("Sharpness (越大線越細)", Range(0.5, 6)) = 2.5
        _Radius("Radius (公尺，外面淡掉)", Float) = 1.8
        _EdgeSoftness("Edge Softness (0~1)", Range(0.05, 1)) = 0.7
        _Fade("Fade (程式控制 0~1)", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "FloorCaustics"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_CausticTex);
            SAMPLER(sampler_CausticTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _CausticTex_ST;
                float _Scale;
                float _Speed;
                half _Sharpness;
                float _Radius;
                half _EdgeSoftness;
                half _Fade;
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
                float t = _Time.y * _Speed;
                output.uvA = ws.xz * _Scale + float2(t, t * 0.7);
                output.uvB = ws.xz * _Scale * 1.27 + float2(-t * 0.8, t * 0.45) + 0.41;
                output.local = input.positionOS.xz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half a = SAMPLE_TEXTURE2D(_CausticTex, sampler_CausticTex, input.uvA).r;
                half b = SAMPLE_TEXTURE2D(_CausticTex, sampler_CausticTex, input.uvB).r;
                half c = pow(saturate(min(a, b) * 1.4h), _Sharpness);
                half r = length(input.local) / max(_Radius, 1e-3);
                half edge = 1.0h - smoothstep(1.0h - _EdgeSoftness, 1.0h, r);
                return half4(_Color.rgb, saturate(_Color.a * c * edge * _Fade));
            }
            ENDHLSL
        }
    }
}
