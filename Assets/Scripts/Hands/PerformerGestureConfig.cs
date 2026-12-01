using System;

namespace NTT.Hands
{
    /// <summary>
    /// 對應 docs/04 第四節第 1、2 小節的可調數值（視線中心圓環＋波形顯示/隱藏手勢）。
    /// </summary>
    [Serializable]
    public class PerformerGestureConfig
    {
        // 手要進到視線中心前方這個半徑（公尺）內，手勢才算有效。
        public float radiusMeters = 0.15f;

        // 圓環視覺化要放在視線前方多遠（公尺，約一個手臂距離）。
        public float ringDistanceMeters = 0.5f;

        // 手要在圓內停留這麼久（秒）才算觸發顯示/隱藏波形，避免手只是經過就誤觸。
        public float dwellSeconds = 0.5f;
    }
}
