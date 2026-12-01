using UnityEngine;

/// <summary>
/// 海面浪高（NTT 加的，跟 Assets/Shader/SeaWaves.hlsl 完全一樣的公式）。
/// SeaLitGlow shader 的頂點波浪、SeaFloater、SeaGlowController、NTT 的 SeaVisual（物件漂浮）都用這一份，
/// 改公式時兩邊要一起改。5 道不同方向的波（美術原版兩道互相垂直的波會變成規則的格子）。
/// </summary>
public static class SeaWaveMath
{
    // x, y = 方向，z = 頻率倍率，w = 振幅（總和 1）
    static readonly Vector4[] Waves =
    {
        new Vector4( 0.956f,  0.292f, 1.00f, 0.32f),
        new Vector4(-0.225f,  0.974f, 0.83f, 0.26f),
        new Vector4( 0.485f,  0.875f, 1.37f, 0.18f),
        new Vector4(-0.875f,  0.485f, 1.71f, 0.13f),
        new Vector4(-0.857f, -0.515f, 2.30f, 0.11f),
    };

    // x = 用速度 A（0）還是 B（1），y = 速度倍率，z = 相位
    static readonly Vector3[] Speeds =
    {
        new Vector3(0, 1.00f, 0.0f),
        new Vector3(1, 0.91f, 1.7f),
        new Vector3(0, 1.17f, 3.1f),
        new Vector3(1, 1.31f, 4.6f),
        new Vector3(0, 1.52f, 5.9f),
    };

    /// <summary>
    /// 模型空間 (x, z) 的浪高（不含海平面）。t = 時間 × _GeneralWaveSpeed（對應 shader 的 _Time.y × _GeneralWaveSpeed）。
    /// </summary>
    public static float Height(float x, float z, float t, float frequency, float height, float speedA, float speedB)
    {
        float h = 0f;
        for (int i = 0; i < Waves.Length; i++)
        {
            Vector4 w = Waves[i];
            Vector3 s = Speeds[i];
            float k = frequency * w.z;
            float speed = Mathf.Lerp(speedA, speedB, s.x) * s.y;
            h += height * w.w * Mathf.Sin((w.x * x + w.y * z) * k + t * speed + s.z);
        }
        return h;
    }

    /// <summary>用材質上的參數算浪面高度（含海平面，模型空間）。</summary>
    public static float SurfaceY(Material mat, float x, float z, float time)
    {
        float t = time * mat.GetFloat("_GeneralWaveSpeed");
        return Height(x, z, t, mat.GetFloat("_WaveFrequency"), mat.GetFloat("_WaveHeight"),
                   mat.GetFloat("_WaveSpeedA"), mat.GetFloat("_WaveSpeedB"))
               + mat.GetFloat("_SeaLevel");
    }
}
