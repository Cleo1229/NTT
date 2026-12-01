// 海面的浪（SeaLitGlow 的頂點波浪、NTT/Dissolve 繭上的水線共用）。
// 公式必須跟 C# 的 SeaWaveMath.cs 完全一樣（物件漂浮、海面光暈判定用 C# 算同一個浪高）。
//
// NTT 改：美術原版只有兩道互相垂直的正弦波（sin(x) + sin(0.8z)），疊起來是規則的蛋盒格子，
// 看起來「一格一格」。改成 5 道不同方向、波長、速度的波，振幅總和 = 1，所以高度範圍仍是 ±_WaveHeight，
// 材質原本的參數（頻率、高度、速度 A/B、海平面）意義不變。
#ifndef NTT_SEA_WAVES_INCLUDED
#define NTT_SEA_WAVES_INCLUDED

#define NTT_SEA_WAVE_COUNT 5

// 每道波：x, y = 方向（單位向量），z = 頻率倍率，w = 振幅（總和 1）
static const float4 kSeaWaves[NTT_SEA_WAVE_COUNT] =
{
    float4( 0.956,  0.292, 1.00, 0.32),   //  17°
    float4(-0.225,  0.974, 0.83, 0.26),   // 103°
    float4( 0.485,  0.875, 1.37, 0.18),   //  61°
    float4(-0.875,  0.485, 1.71, 0.13),   // 151°
    float4(-0.857, -0.515, 2.30, 0.11),   // 211°
};

// 每道波：x = 用速度 A（0）還是 B（1），y = 速度倍率（約 √頻率倍率，短波走得慢一點），z = 相位
static const float3 kSeaWaveSpeed[NTT_SEA_WAVE_COUNT] =
{
    float3(0, 1.00, 0.0),
    float3(1, 0.91, 1.7),
    float3(0, 1.17, 3.1),
    float3(1, 1.31, 4.6),
    float3(0, 1.52, 5.9),
};

// xz = 海面模型空間座標；t = _Time.y × _GeneralWaveSpeed。
// 回傳 x = 高度（不含海平面），y = ∂h/∂x，z = ∂h/∂z
float3 SeaWaveHeight(float2 xz, float t, float frequency, float height, float speedA, float speedB)
{
    float3 r = 0;
    [unroll]
    for (int i = 0; i < NTT_SEA_WAVE_COUNT; i++)
    {
        float4 w = kSeaWaves[i];
        float3 s = kSeaWaveSpeed[i];
        float k = frequency * w.z;
        float speed = lerp(speedA, speedB, s.x) * s.y;
        float a = dot(w.xy, xz) * k + t * speed + s.z;
        float amp = height * w.w;
        r.x += amp * sin(a);
        float c = amp * k * cos(a);
        r.y += c * w.x;
        r.z += c * w.y;
    }
    return r;
}

#endif
