// 手部 slime 泡泡（美術 E:\unityFile\!Virtual\Assets\_Art\Effect\slime 的 slime_new.shadergraph 改寫成 Quest 版）。
// 跟原版一樣的部分：
//   - 形狀：頂點 = 世界法線 × 往上流動的漸變雜訊（以世界座標取樣，泡泡移動時蠕動跟著變），一直在蠕動
//   - 顏色 = 背景 ×（紋路貼圖 _Pattern（Tiling 5、隨時間捲動）×（Fresnel 邊緣發光 + 亮邊）+ _Fill）
// 跟原版不同（Quest 沒開 Opaque/Depth Texture）：
//   - 「背景」原版讀畫面後方的顏色並用旋轉 voronoi 扭曲（假折射），這裡改成 _BackColor，voronoi 扭曲改成讓背景色亮度起伏
//   - 原版「碰到後方物體的亮邊」要深度貼圖，拿掉
//   - 中間半透明（_InteriorAlpha），比較像泡泡；原版是不透明的深色
// _Reveal：0 = 看不見，1 = 完整（小泡泡出現／消失用）
Shader "NTT/Slime"
{
    Properties
    {
        [Header(Shape)]
        _NoiseScale("Noise Scale (原版 2.29)", Float) = 2.29
        _NoiseFlow("Noise Flow (雜訊往上流的速度，原版 0.6)", Float) = 0.6
        _ShapeMin("Shape Min (雜訊 0 時的半徑倍率)", Float) = 0.8
        _ShapeMax("Shape Max (雜訊 1 時的半徑倍率)", Float) = 1.2
        _ShapeAmount("Shape Amount (1 = 頂點重組成球形泡泡，原本做法；0 = 保留模型原本形狀，給手部引導動畫等非球形模型用)", Range(0, 1)) = 1

        [Header(Look)]
        _Pattern("Pattern (原版 noise2)", 2D) = "white" {}
        _PatternTiling("Pattern Tiling (原版 5)", Float) = 5
        _RollSpeed("Roll Speed (紋路捲動，原版 0.33)", Float) = 0.33
        _FresnelPower("Fresnel Power (原版 7.8)", Float) = 3.5
        _Fill("Fill (原版 0.09)", Float) = 0.09
        [HDR] _BackColor("Back Color (取代畫面後方的顏色)", Color) = (2.2, 2.4, 2.6, 1)
        _WaveStrength("Wave Strength (voronoi 起伏，原版 0.03 是扭曲量)", Range(0, 1)) = 0.35
        _InteriorAlpha("Interior Alpha (中間的透明度)", Range(0, 1)) = 0.18
        _Reveal("Reveal", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Slime"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Pattern); SAMPLER(sampler_Pattern);
            CBUFFER_START(UnityPerMaterial)
                float4 _Pattern_ST;
                float _NoiseScale, _NoiseFlow, _ShapeMin, _ShapeMax, _ShapeAmount;
                float _PatternTiling, _RollSpeed, _FresnelPower, _Fill;
                half4 _BackColor;
                half _WaveStrength, _InteriorAlpha, _Reveal;
            CBUFFER_END

            // Shader Graph 的 Gradient Noise（同一套公式，結果約 0..1）
            float2 GradDir(float2 p)
            {
                p = p % 289;
                float x = (34 * p.x + 1) * p.x % 289 + p.y;
                x = (34 * x + 1) * x % 289;
                x = frac(x / 41) * 2 - 1;
                return normalize(float2(x - floor(x + 0.5), abs(x) - 0.5));
            }

            float GradientNoise(float2 uv, float scale)
            {
                float2 p = uv * scale;
                float2 ip = floor(p);
                float2 fp = frac(p);
                float d00 = dot(GradDir(ip), fp);
                float d01 = dot(GradDir(ip + float2(0, 1)), fp - float2(0, 1));
                float d10 = dot(GradDir(ip + float2(1, 0)), fp - float2(1, 0));
                float d11 = dot(GradDir(ip + float2(1, 1)), fp - float2(1, 1));
                fp = fp * fp * fp * (fp * (fp * 6 - 15) + 10);
                return lerp(lerp(d00, d01, fp.y), lerp(d10, d11, fp.y), fp.x) + 0.5;
            }

            // Shader Graph 的 Voronoi（Angle Offset 動畫、Cell Density）
            float2 VoronoiHash(float2 uv, float offset)
            {
                float2x2 m = float2x2(15.27, 47.63, 99.41, 89.98);
                uv = frac(sin(mul(uv, m)) * 46839.32);
                return float2(sin(uv.y * offset) * 0.5 + 0.5, cos(uv.x * offset) * 0.5 + 0.5);
            }

            float Voronoi(float2 uv, float angleOffset, float density)
            {
                float2 g = floor(uv * density);
                float2 f = frac(uv * density);
                float best = 8;
                [unroll] for (int y = -1; y <= 1; y++)
                [unroll] for (int x = -1; x <= 1; x++)
                {
                    float2 lattice = float2(x, y);
                    float2 o = VoronoiHash(lattice + g, angleOffset);
                    best = min(best, distance(lattice + o, f));
                }
                return best;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                // 原版：Position(世界).xy + Time × (0, -0.6) → Gradient Noise → 法線方向推出去。
                // NTT 改：用物件自己的座標取雜訊（原版尺度約半公尺一個起伏，手上 20cm 的泡泡整顆落在同一個起伏裡，看不出蠕動），
                // 再加一點世界位置，泡泡移動時蠕動也跟著變
                float3 baseWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(input.normalOS);
                float3 po = input.positionOS.xyz;
                float2 nuv = float2(po.x + po.z * 0.71, po.y - po.z * 0.43) + UNITY_MATRIX_M._m03_m13 * 0.5;
                float n = GradientNoise(nuv + _Time.y * float2(0, -_NoiseFlow), _NoiseScale);
                float r = lerp(_ShapeMin, _ShapeMax, saturate(n));
                // 方向用物件自己的法線（等比縮放時跟世界法線同向），長度 = 模型原本半徑 × r，泡泡大小跟著物件縮放走
                float3 posOS = normalize(input.normalOS) * length(input.positionOS.xyz) * r;
                // 非球形模型（例如 CUE0 手部引導動畫）：保留原本的頂點位置，不然整個模型會被重組成一顆球
                posOS = lerp(input.positionOS.xyz, posOS, _ShapeAmount);

                float3 positionWS = TransformObjectToWorld(posOS);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = nWS;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 N = normalize(input.normalWS);
                float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half fresnel = pow(1 - saturate(dot(N, V)), _FresnelPower);

                // 原版：UV 旋轉（Time × 2）→ Twirl(10) → Voronoi(角度 Time × 2，密度 5) → 起伏
                float t = _Time.y;
                float2 uv = input.uv - 0.5;
                float cr = cos(t * 2), sr = sin(t * 2);
                uv = float2(uv.x * cr - uv.y * sr, uv.x * sr + uv.y * cr);
                float tw = 10 * length(uv);
                float ct = cos(tw), st = sin(tw);
                uv = float2(ct * uv.x - st * uv.y, st * uv.x + ct * uv.y) + 0.5;
                float vor = Voronoi(uv, t * 2, 5);
                half wave = lerp(1 - _WaveStrength, 1 + _WaveStrength, saturate(vor));

                // 紋路：Tiling 5、Offset = Time × RollSpeed
                half4 pattern = SAMPLE_TEXTURE2D(_Pattern, sampler_Pattern, input.uv * _PatternTiling + t * _RollSpeed);
                half k = pattern.r * fresnel + _Fill;

                half3 rgb = _BackColor.rgb * wave * k;
                half a = lerp(_InteriorAlpha, 1, saturate(k * 1.5)) * _Reveal;
                return half4(rgb, a);
            }
            ENDHLSL
        }
    }
}
