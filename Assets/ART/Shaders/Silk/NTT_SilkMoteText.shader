// 沿著絲流動的文字碎片（使用者想看：光點換成像繭那樣的文字）。每顆從繭的文字貼圖隨機取一小塊（uv1 = 貼圖座標）。
//   _Mode 0 = 碎紙片：白底黑字的小紙片，邊緣不規則撕痕
//   _Mode 1 = 只有墨字：去掉白底只留筆畫，外圍一圈淡亮邊（黑色的海前面才看得到）
// 頂點色 a = 這顆的透明度（SilkMotes 依強度、淡入淡出算好）。
Shader "NTT/SilkMoteText"
{
    Properties
    {
        _MainTex("Text Texture (繭的文字貼圖)", 2D) = "white" {}
        [Enum(Paper,0,Ink,1)] _Mode("Mode", Float) = 0
        _InkColor("Ink Color (墨字模式的字色)", Color) = (0.04, 0.04, 0.05, 1)
        _OutlineColor("Outline Color (墨字模式的外圈亮邊)", Color) = (0.85, 0.85, 0.85, 1)
        _OutlineAlpha("Outline Alpha", Range(0, 1)) = 0.6
        _OutlineTexels("Outline Width (貼圖像素)", Float) = 2.5
        _TornEdge("Torn Edge (碎紙片邊緣不規則程度)", Range(0, 0.5)) = 0.22
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SilkMoteText"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainTex_TexelSize;
                half _Mode;
                half4 _InkColor;
                half4 _OutlineColor;
                half _OutlineAlpha;
                float _OutlineTexels;
                half _TornEdge;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;      // 這顆碎片自己的 0..1
                float2 texUv : TEXCOORD1;   // 對應到文字貼圖的位置
                float2 seed : TEXCOORD2;    // x = 這顆的隨機值
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 texUv : TEXCOORD1;
                float seed : TEXCOORD2;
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
                output.texUv = input.texUv;
                output.seed = input.seed.x;
                return output;
            }

            half Ink(float2 uv)
            {
                half3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
                half lum = dot(c, half3(0.299h, 0.587h, 0.114h));
                return saturate((1.0h - lum - 0.25h) * 2.0h);   // 黑 = 1，白 = 0
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p = input.uv * 2.0 - 1.0;

                if (_Mode < 0.5)
                {
                    // 碎紙片：圓角方形，邊緣依角度加不規則撕痕
                    float ang = atan2(p.y, p.x);
                    float torn = 1.0 - _TornEdge * (0.5 + 0.5 * sin(ang * 7.0 + input.seed * 40.0) * sin(ang * 3.0 + input.seed * 17.0));
                    float d = max(abs(p.x), abs(p.y)) * 0.75 + length(p) * 0.25;
                    half mask = 1.0h - smoothstep(torn - 0.06, torn, d);
                    half3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.texUv).rgb;
                    return half4(c, input.color.a * mask);
                }

                // 只有墨字：筆畫本身＋外圈亮邊（周圍 8 點取最大值 = 往外擴一圈）
                half fade = 1.0h - smoothstep(0.7h, 1.0h, max(abs(p.x), abs(p.y)));   // 碎片外框淡出，不要切出方形
                half ink = Ink(input.texUv);
                float2 o = _MainTex_TexelSize.xy * _OutlineTexels;
                half around = max(max(max(Ink(input.texUv + float2(o.x, 0)), Ink(input.texUv - float2(o.x, 0))),
                                      max(Ink(input.texUv + float2(0, o.y)), Ink(input.texUv - float2(0, o.y)))),
                                  max(max(Ink(input.texUv + o), Ink(input.texUv - o)),
                                      max(Ink(input.texUv + float2(o.x, -o.y)), Ink(input.texUv + float2(-o.x, o.y)))));
                half outline = saturate(around - ink) * _OutlineAlpha;
                half a = ink + outline * (1.0h - ink);
                half3 rgb = (_InkColor.rgb * ink + _OutlineColor.rgb * outline * (1.0h - ink)) / max(a, 1e-4h);
                return half4(rgb, a * input.color.a * fade);
            }
            ENDHLSL
        }
    }
}
