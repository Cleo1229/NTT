// credit 影片去背（使用者：「把黑色部分消失，在 Unity 裡面去背」）。
// 亮度去背：像素的最大色彩分量 < _KeyLow 完全透明、> _KeyHigh 完全不透明，中間平滑過渡；
// 再乘上影片本身的 alpha（VP8 有透明通道時兩者都生效）。
// 黑底上的發光內容通常是「加在黑色上」，所以去背後顏色除以 alpha 還原（_Unpremultiply），邊緣才不會發灰。
Shader "NTT/CreditKey"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "black" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _KeyLow("Key Low (以下全透明)", Range(0, 1)) = 0.05
        _KeyHigh("Key High (以上不透明)", Range(0, 1)) = 0.2
        [Toggle] _Unpremultiply("Unpremultiply (邊緣還原顏色)", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Unlit"
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _KeyLow;
                half _KeyHigh;
                half _Unpremultiply;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                half luma = max(tex.r, max(tex.g, tex.b));
                half key = smoothstep(_KeyLow, max(_KeyHigh, _KeyLow + 1e-3), luma);
                half alpha = tex.a * key;
                half3 color = tex.rgb;
                if (_Unpremultiply > 0.5)
                {
                    color = saturate(tex.rgb / max(key, 1e-3));
                }
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
