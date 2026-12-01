// 內容層用的溶解 shader（doc/06 第五節第 5 點的回覆：直接寫新的 shader）。
// 同一個 shader 涵蓋規格裡四個溶解場景，差別只在材質參數：
//   - CUE0→1 有機空間從腳下往外出現：_RadialWeight = 1，_Center = 體驗者腳下，_Reveal 0→1
//   - CUE5→6 繭溶出破洞：            _RadialWeight = 0，_Reveal 1→(例如 0.6)，停在有洞的狀態
//   - CUE7→8 繭與 avatar 溶解消失：   _Reveal 1→0（_RadialWeight 依效果決定）
//   - CUE8→9 反向回 Passthrough：     CUE0 的反向，_Reveal 1→0
// _Reveal 一律是「看得見的程度」：0 = 完全不見，1 = 完整顯示，直接綁 CueDirector 的轉場進度 0–1。
// 噪聲用世界座標三平面投影取樣，所以沒有 UV 的網格（房間掃描、骨架模型）也能用。
Shader "NTT/Dissolve"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Cutoff("Base Alpha Cutoff", Range(0, 1)) = 0.5
        _LightingAmount("Lighting Amount (0 = 純色)", Range(0, 1)) = 0

        [Header(Dissolve)]
        _NoiseTex("Noise Texture", 2D) = "gray" {}
        _NoiseScale("Noise Scale (每公尺重複次數)", Float) = 1
        _Reveal("Reveal (0 = 不見, 1 = 完整)", Range(0, 1)) = 1

        [Header(Radial From Center)]
        _RadialWeight("Radial Weight (0 = 純噪聲破洞, 1 = 從中心往外)", Range(0, 1)) = 0
        _Center("Center (世界座標)", Vector) = (0, 0, 0, 0)
        _MinRadius("Min Radius (公尺，這個距離內一開始就出現)", Float) = 0
        _MaxRadius("Max Radius (公尺)", Float) = 10
        _EdgeNoise("Edge Noise (邊界不規則程度)", Range(0, 1)) = 0.3

        [Header(Edge Glow)]
        _EdgeWidth("Edge Width", Range(0, 0.3)) = 0.05
        [HDR] _EdgeColor("Edge Color", Color) = (1, 1, 1, 1)

        [Header(Vertex Wave)]
        _WaveAmplitude("Wave Amplitude (公尺，0 = 不波動)", Float) = 0
        _WaveFrequency("Wave Frequency (每公尺幾個波)", Float) = 2.5
        _WaveSpeed("Wave Speed", Float) = 1.2

        [Header(Waterline)]
        _WaterlineAmount("Waterline Amount (碰到海面的水線／濕痕，0 = 關)", Range(0, 1)) = 1

        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/Shader/SeaWaves.hlsl"

        TEXTURE2D(_BaseMap);  SAMPLER(sampler_BaseMap);
        TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            half _LightingAmount;
            float4 _NoiseTex_ST;
            float _NoiseScale;
            half _Reveal;
            half _RadialWeight;
            float4 _Center;
            float _MinRadius;
            float _MaxRadius;
            half _EdgeNoise;
            half _EdgeWidth;
            half4 _EdgeColor;
            half _Cull;
            float _WaveAmplitude;
            float _WaveFrequency;
            float _WaveSpeed;
            half _WaterlineAmount;
        CBUFFER_END

        // 海面（SeaVisual 每幀設定的全域變數）。_NttSeaOn = 0 時完全不算水線
        float _NttSeaOn;            // 0~1（海溶解出現的程度）
        float4 _NttSeaOrigin;       // xyz = 海面物件的世界座標，w = 縮放（等比）
        float4 _NttSeaWave;         // x = 頻率，y = 浪高，z = 速度 A，w = 速度 B（都是海面模型空間）
        float4 _NttSeaWave2;        // x = 總速度，y = 海平面（模型空間）
        float4 _NttWaterlineA;      // x = 水沿壁爬升高度（公尺），y = 濕痕高度（公尺），z = 濕的地方變多暗（乘數），w = 水線亮度
        float4 _NttWaterlineB;      // x = 水線粗細（公尺），y = 爬升邊緣的波動尺度（每公尺），z = 濕痕流下條紋的尺度（每公尺），w = 爬升邊緣柔和度（公尺）
        half4 _NttWaterColor;       // 海的深色（浪谷）
        half4 _NttWaterColor2;      // 海的淺色（浪峰）；rgb，a = 浪峰混入比例（SeaLitGlow 的 _CrestMix）
        half4 _NttWaterlineColor;   // 水線反光的顏色
        // 海面光暈（跟 SeaLitGlow 同一組資料：SeaGlowController 設的全域陣列＋海材質的參數）
        float4 _SeaGlowA[32];       // x = 世界 X，y = 世界 Z，z = 半徑，w = 強度
        float _SeaGlowCount;
        float4 _NttSeaGlow;         // x = 半徑倍率，y = 額外擴散（公尺），z = 衰減次方，w = 核心亮度 × 整體強度
        half4 _NttSeaGlowColor;     // 光暈中心顏色
        half4 _NttSeaGlowColor2;    // 光暈邊緣顏色

        // 牆邊那一點的海面顏色：浪峰/浪谷底色＋物件光暈（只算光暈的主體，外圈漣漪和閃點在牆上太碎，不算）
        half3 NttSeaColorAt(float2 xzWS, float h01)
        {
            half3 albedo = lerp(_NttWaterColor.rgb, _NttWaterColor2.rgb, saturate(h01 * _NttWaterColor2.a));
            float glow = 0;
            int n = (int)min(_SeaGlowCount, 32.0);
            for (int i = 0; i < n; i++)
            {
                float4 g = _SeaGlowA[i];
                float R = max(g.z, 0.01) * _NttSeaGlow.x + _NttSeaGlow.y;
                glow += g.w * pow(saturate(1.0 - distance(xzWS, g.xy) / R), _NttSeaGlow.z);
            }
            glow *= _NttSeaGlow.w;
            half3 glowCol = lerp(_NttSeaGlowColor2.rgb, _NttSeaGlowColor.rgb, saturate(glow * 0.5));
            return saturate(albedo + glowCol * glow);
        }

        float NttHash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float NttValueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(NttHash21(i), NttHash21(i + float2(1, 0)), u.x),
                        lerp(NttHash21(i + float2(0, 1)), NttHash21(i + float2(1, 1)), u.x), u.y);
        }

        // 碰到海面的地方像真的水：浪面以上一小段是爬上牆的水（海的顏色，邊緣跟著浪與雜訊起伏），
        // 邊緣一條細的反光水線，再往上是濕痕（變暗，有往下流的條紋）。
        // 濕痕的上緣抓「浪峰最高會到的位置」，所以浪退下去時牆上會留著濕的痕跡。
        half3 ApplyWaterline(half3 col, float3 positionWS)
        {
            float on = _NttSeaOn * _WaterlineAmount;
            if (on <= 0.001)
            {
                return col;
            }

            float scale = max(_NttSeaOrigin.w, 1e-4);
            float2 xzOS = (positionWS.xz - _NttSeaOrigin.xz) / scale;
            float t = _Time.y * _NttSeaWave2.x;
            float h = SeaWaveHeight(xzOS, t, _NttSeaWave.x, _NttSeaWave.y, _NttSeaWave.z, _NttSeaWave.w).x;
            float surfaceY = _NttSeaOrigin.y + (h + _NttSeaWave2.y) * scale;
            float crestY = _NttSeaOrigin.y + (_NttSeaWave.y + _NttSeaWave2.y) * scale;   // 浪峰最高的位置
            float d = positionWS.y - surfaceY;

            // 爬升的水：高度帶一點雜訊（隨時間慢慢變），邊緣柔和
            float n = NttValueNoise(positionWS.xz * _NttWaterlineB.y + float2(_Time.y * 0.3, -_Time.y * 0.2));
            float climb = _NttWaterlineA.x * (0.5 + n);
            float water = 1.0 - smoothstep(climb - _NttWaterlineB.w, climb, d);

            // 水線：爬升邊緣一條細亮線
            float lineD = (d - climb) / max(_NttWaterlineB.x, 1e-4);
            float glint = exp(-lineD * lineD) * _NttWaterlineA.w;

            // 濕痕：從水線往上柔和漸淡到「浪峰 + 濕痕高度」。漸層以浪峰（固定）為準，浪打高時不會被擠成一條硬邊；
            // 上緣用低頻雜訊稍微高低起伏（只看水平位置 → 像往下流的痕跡），不做鋸齒
            float drip = NttValueNoise(positionWS.xz * _NttWaterlineB.z);
            float wetTop = crestY + _NttWaterlineA.y * (0.75 + 0.25 * drip);
            float x = saturate((positionWS.y - (surfaceY + climb)) / max(wetTop - (surfaceY + climb), _NttWaterlineA.y * 0.5));
            float wet = 1.0 - smoothstep(0.0, 1.0, x);
            wet = wet * wet;   // 靠近水線最濕，往上拖出長長的淡尾巴

            // 濕痕最深的顏色 = 這一點的海面顏色（海黑的地方從黑漸層出去，被光暈照白的地方從白漸層出去）；
            // 爬上牆的水也用同一個顏色，兩段接在一起
            half3 edgeCol = NttSeaColorAt(positionWS.xz, saturate(h / max(_NttSeaWave.y, 1e-4) * 0.5 + 0.5));
            half3 result = lerp(col, edgeCol, wet * _NttWaterlineA.z);
            result = lerp(result, edgeCol, water);
            result += _NttWaterlineColor.rgb * glint * (1.0 - water);
            return lerp(col, result, on);
        }

        // 頂點沿法線方向做會移動的正弦波（兩個方向疊加，比較不規則），讓布條/文字繭像在水裡飄動。
        // 用世界座標算，同一個空間位置的波一致，縮放時不會整體被拉伸。
        float3 ApplyWave(float3 positionWS, float3 normalWS)
        {
            if (_WaveAmplitude <= 0.0)
            {
                return positionWS;
            }

            float t = _Time.y * _WaveSpeed;
            float w = sin(positionWS.y * _WaveFrequency + t) * 0.6
                    + sin(dot(positionWS.xz, float2(0.7, 0.7)) * _WaveFrequency * 1.3 - t * 0.8) * 0.4;
            return positionWS + normalWS * (w * _WaveAmplitude);
        }

        // 世界座標三平面投影：依法線決定三個方向的權重
        half SampleNoiseTriplanar(float3 positionWS, half3 normalWS)
        {
            float3 p = positionWS * _NoiseScale;
            half3 w = pow(abs(normalWS), 4);
            w /= max(w.x + w.y + w.z, 1e-4);
            half nx = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p.zy).r;
            half ny = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p.xz).r;
            half nz = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p.xy).r;
            return nx * w.x + ny * w.y + nz * w.z;
        }

        // 回傳「離可見邊界多遠」：< 0 要裁掉，0~_EdgeWidth 是發光邊。
        half DissolveDistance(float3 positionWS, half3 normalWS)
        {
            half noise = SampleNoiseTriplanar(positionWS, normalWS);
            half dist01 = saturate((distance(positionWS, _Center.xyz) - _MinRadius) / max(_MaxRadius - _MinRadius, 1e-3));
            half radialValue = dist01 + (noise - 0.5h) * _EdgeNoise;
            half value = lerp(noise, radialValue, _RadialWeight);

            // 把 _Reveal 0..1 撐開到涵蓋 value 的完整範圍，確保 0 時全不見、1 時全看得見
            half margin = _EdgeWidth + 0.5h * _EdgeNoise * _RadialWeight;
            half threshold = lerp(-margin, 1.0h + margin, _Reveal);
            return threshold - value;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3  normalWS   : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 positionWS = ApplyWave(TransformObjectToWorld(input.positionOS.xyz), normalWS);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 baseCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                clip(baseCol.a - _Cutoff);

                half3 normalWS = normalize(input.normalWS);
                half d = DissolveDistance(input.positionWS, normalWS);
                clip(d);

                Light mainLight = GetMainLight();
                half ndl = dot(normalWS, mainLight.direction) * 0.5h + 0.5h;
                half3 lit = baseCol.rgb * (ndl * mainLight.color + SampleSH(normalWS));
                half3 col = lerp(baseCol.rgb, lit, _LightingAmount);

                col = ApplyWaterline(col, input.positionWS);

                half edge = 1.0h - saturate(d / max(_EdgeWidth, 1e-4));
                col = lerp(col, _EdgeColor.rgb, edge * step(1e-4, _EdgeWidth));
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3  normalWS   : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 positionWS = ApplyWave(TransformObjectToWorld(input.positionOS.xyz), normalWS);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a;
                clip(a - _Cutoff);
                clip(DissolveDistance(input.positionWS, normalize(input.normalWS)));
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }
}
