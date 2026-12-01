// 沿著絲流動的細小光點：圓形柔邊的亮點，外圈一圈淡淡的深色外暈（白色的繭前面才看得到，黑色的海前面看不出外暈）。
// 顏色與透明度來自頂點色（SilkMotes 每顆各自計算）。
Shader "NTT/SilkMote"
{
    Properties
    {
        _Color("Color (乘在頂點色上)", Color) = (1, 1, 1, 1)
        _CoreRadius("Core Radius (亮點佔幾成，0~1)", Range(0.05, 1)) = 0.4
        _HaloColor("Halo Color (外暈顏色)", Color) = (0.05, 0.05, 0.06, 1)
        _HaloAlpha("Halo Alpha (外暈濃度，0 = 不要外暈)", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SilkMote"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _CoreRadius;
                half4 _HaloColor;
                half _HaloAlpha;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color * _Color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half r = length(input.uv * 2.0h - 1.0h);   // 0 = 中心，1 = 邊
                half coreA = input.color.a * (1.0h - smoothstep(_CoreRadius * 0.4h, _CoreRadius, r));
                half haloA = input.color.a * _HaloAlpha * (1.0h - smoothstep(_CoreRadius, 1.0h, r));
                half a = coreA + haloA * (1.0h - coreA);
                half3 rgb = (input.color.rgb * coreA + _HaloColor.rgb * haloA * (1.0h - coreA)) / max(a, 1e-4h);
                return half4(rgb, a);
            }
            ENDHLSL
        }
    }
}
