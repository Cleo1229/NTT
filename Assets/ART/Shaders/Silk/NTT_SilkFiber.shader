// 手指絲線（蜘蛛絲／蠶絲）用：很細的半透明細長條，寬度方向邊緣柔和淡出。
// 顏色與透明度來自頂點色（SilkBundle 每根絲各自隨機），疊在一起的地方自然比較白。
// 外圈有一圈很淡的深色外暈（使用者指示：在白色的繭前面看得到輪廓；在黑色的海前面外暈看不出來，絲還是白的）。
Shader "NTT/SilkFiber"
{
    Properties
    {
        _Color("Color (乘在頂點色上)", Color) = (1, 1, 1, 1)
        _EdgeSoftness("Edge Softness (0 = 硬邊，1 = 整條漸層)", Range(0.01, 1)) = 0.7
        _MinPixelWidth("Min Pixel Width (太細會斷成虛線)", Float) = 2

        [Header(Dark Halo)]
        _HaloColor("Halo Color (外暈顏色)", Color) = (0.05, 0.05, 0.06, 1)
        _HaloAlpha("Halo Alpha (外暈濃度，0 = 不要外暈)", Range(0, 1)) = 0.22
        _HaloScale("Halo Scale (外暈寬度 = 絲寬的幾倍)", Range(1, 8)) = 3.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SilkUnlit"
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
                half _EdgeSoftness;
                float _MinPixelWidth;
                half4 _HaloColor;
                half _HaloAlpha;
                float _HaloScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;   // 中心線上的點（世界座標，物件在原點）
                float3 side : NORMAL;           // 往這一側展開的方向（單位向量）
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 halfWidth : TEXCOORD1;   // x = 半寬（公尺）
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;            // a = 絲本身的透明度（未補償）
                float2 uv : TEXCOORD0;
                half coreAlpha : TEXCOORD1;     // 絲被加寬到最小像素時的調淡比例
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // 保證至少 _MinPixelWidth 個像素寬：算出這個深度一個像素有多大，太細就加寬、同比例調淡
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float depth = max(-TransformWorldToView(positionWS).z, 1e-3);
                // 渲染到貼圖或某些平台時投影矩陣會上下翻轉（_m11 變負數），取絕對值
                float pixel = 2.0 * depth / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y);
                float hw = input.halfWidth.x;
                float core = max(hw, pixel * _MinPixelWidth * 0.5);
                // 整條畫成外暈的寬度，中間 1/_HaloScale 是絲本身
                positionWS += TransformObjectToWorldDir(input.side) * core * max(_HaloScale, 1.0);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.color = input.color * _Color;
                output.coreAlpha = hw / core;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                // e：0 = 中心，1 = 外暈最外側
                half e = abs(input.uv.y * 2.0h - 1.0h);
                half coreW = 1.0h / max(_HaloScale, 1.0h);
                // 絲本身：中心到 coreW，邊緣柔和
                half coreMask = smoothstep(0.0h, _EdgeSoftness, 1.0h - saturate(e / coreW));
                // 外暈：絲外側到最外圈漸淡
                half haloMask = (1.0h - smoothstep(coreW, 1.0h, e)) * step(1.0001h, _HaloScale);
                half coreA = input.color.a * input.coreAlpha * coreMask;
                half haloA = input.color.a * _HaloAlpha * haloMask;
                // 絲疊在外暈上（over）
                half a = coreA + haloA * (1.0h - coreA);
                half3 rgb = (input.color.rgb * coreA + _HaloColor.rgb * haloA * (1.0h - coreA)) / max(a, 1e-4h);
                return half4(rgb, a);
            }
            ENDHLSL
        }
    }
}
