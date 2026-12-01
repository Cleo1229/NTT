// SCENE1 中心那盞大燈：像深海裡從水面打下來的光——很多道細光束從頭頂往下散開，慢慢搖晃、亮度像水面晃動一樣閃。
// 所有光束合在一個網格（Scene1Atmosphere 產生），一次繪製。每道光束是一張「繞自己軸線轉向相機」的長條：
//   POSITION  = 底端（模型座標）
//   TEXCOORD0 = (左右 0~1, 下→上 0~1)
//   TEXCOORD1 = (寬度公尺, 相位 0~1, 亮度倍率, 0)
//   TEXCOORD2 = 頂端（模型座標）
// 疊加發光，不需要深度貼圖；離相機太近的光束淡掉（不會有一道光糊在臉上）。
Shader "NTT/LightRays"
{
    Properties
    {
        _Color("Color (光的顏色，A = 亮度)", Color) = (0.82, 0.92, 1, 0.22)
        _NoiseTex("Noise (可重複的雜訊，閃動用)", 2D) = "gray" {}
        _Sway("Sway (頂端左右搖晃幅度，公尺)", Float) = 0.12
        _SwaySpeed("Sway Speed", Float) = 0.3
        _FlickerSpeed("Flicker Speed (亮度閃動速度)", Float) = 0.8
        _FlickerAmount("Flicker Amount (0~1)", Range(0, 1)) = 0.7
        _TopWidthScale("Top Width Scale (頂端寬度比例)", Float) = 0.5
        _BottomFade("Bottom Fade (下端淡掉的比例)", Range(0.01, 1)) = 0.45
        _TopFade("Top Fade (上端淡掉的比例)", Range(0.01, 1)) = 0.12
        _BottomBrightness("Bottom Brightness (下端相對上端的亮度)", Range(0, 1)) = 0.45
        _NearFade("Near Fade (x: 這麼近全透明, y: 這麼遠正常，公尺)", Vector) = (0.25, 0.7, 0, 0)
        _Fade("Fade (程式控制 0~1)", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "LightRays"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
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
                float _Sway;
                float _SwaySpeed;
                float _FlickerSpeed;
                half _FlickerAmount;
                float _TopWidthScale;
                half _BottomFade;
                half _TopFade;
                half _BottomBrightness;
                float4 _NearFade;
                half _Fade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 data : TEXCOORD1;
                float3 topOS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 data : TEXCOORD1;   // x = 相位, y = 亮度倍率, z = 離相機距離
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float phase = input.data.y;
                float t = _Time.y * _SwaySpeed + phase * 6.2831;
                float3 bottom = TransformObjectToWorld(input.positionOS.xyz);
                float3 top = TransformObjectToWorld(input.topOS);
                // 頂端搖晃大、底端小一點（像水面晃動帶著光束擺）
                float2 sway = float2(sin(t), cos(t * 0.77 + phase * 3.1)) * _Sway;
                top.xz += sway;
                bottom.xz += sway * 0.35;

                float v = input.uv.y;
                float3 p = lerp(bottom, top, v);
                float3 axis = normalize(top - bottom);
                float3 toCam = _WorldSpaceCameraPos - p;
                float3 right = normalize(cross(axis, toCam) + float3(1e-5, 0, 0));
                float width = input.data.x * lerp(1.0, _TopWidthScale, v);
                p += right * (input.uv.x - 0.5) * width;

                output.positionCS = TransformWorldToHClip(p);
                output.uv = input.uv;
                // 相機到光束軸線的距離（太近就淡掉）
                float3 d = toCam - axis * dot(toCam, axis);
                output.data = float4(phase, input.data.z, length(d), 0);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half v = input.uv.y;
                half across = 1.0h - abs(input.uv.x * 2.0h - 1.0h);
                across = across * across * (3.0h - 2.0h * across);
                half ends = smoothstep(0.0h, _BottomFade, v) * (1.0h - smoothstep(1.0h - _TopFade, 1.0h, v));
                half grad = lerp(_BottomBrightness, 1.0h, v);

                // 水面晃動造成的閃：沿著光束往下流動的雜訊＋整道光的緩慢明暗
                float t = _Time.y * _FlickerSpeed;
                float phase = input.data.x;
                half n = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(phase * 3.7 + t * 0.03, v * 0.6 + t * 0.05)).r;
                half pulse = 0.5h + 0.5h * sin(t * 1.3 + phase * 40.0);
                half flicker = lerp(1.0h, saturate(n * 1.6h) * (0.4h + 0.6h * pulse), _FlickerAmount);

                half nearFade = smoothstep(_NearFade.x, _NearFade.y, input.data.z);
                half a = _Color.a * input.data.y * across * ends * grad * flicker * nearFade * _Fade;
                return half4(_Color.rgb, saturate(a));
            }
            ENDHLSL
        }
    }
}
