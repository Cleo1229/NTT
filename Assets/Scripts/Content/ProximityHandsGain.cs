using System;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class ProximityHandsGainConfig
    {
        // 體驗者（頭）跟發聲對象的水平距離小於這個值（公尺），聲音改由雙手距離控制大小
        public float triggerDistanceMeters = 1.5f;

        // 進出觸發範圍時音量增益的過渡時間（秒），避免一跨過邊界音量瞬間跳變
        public float gainSmoothingSeconds = 0.3f;

        // 雙手音量（0–1，雙手距離的比例）換成實際增益時用分貝換算（使用者回報：線性的話大小聲聽不太出來）：
        // 0 → 靜音，極小 → -這個值 dB，1 → 0 dB。數字越大，雙手開合的大小聲差越明顯；0 = 改回線性
        public float handsVolumeRangeDb = 40f;
    }

    /// <summary>
    /// 「靠近發聲對象後，用雙手距離控制它的聲音」的增益計算（盤點確認的互動邏輯，SCENE1 表演者、之後的發聲物件共用）：
    /// 觸發距離外增益 = 1（音量只有 Unity 3D 音效的距離衰減）；觸發距離內增益 = 雙手距離音量。
    /// 實際音量 = 基本音量 × 這個增益，3D 衰減由 AudioSource 自己處理。
    /// </summary>
    public sealed class ProximityHandsGain
    {
        private readonly ProximityHandsGainConfig _config;

        public ProximityHandsGain(ProximityHandsGainConfig config)
        {
            _config = config;
        }

        /// <summary>雙手音量比例 → 增益：分貝換算，聽起來的大小聲變化比較平均。</summary>
        private float Perceptual(float volume)
        {
            if (_config.handsVolumeRangeDb <= 0f)
            {
                return volume;
            }

            return volume <= 0f ? 0f : Mathf.Pow(10f, (volume - 1f) * _config.handsVolumeRangeDb / 20f);
        }

        /// <summary>目前的增益 0–1。</summary>
        public float Gain { get; private set; } = 1f;

        /// <summary>體驗者目前是否在觸發距離內（雙手正在控制音量）。</summary>
        public bool InRange { get; private set; }

        // 0 = 完全在範圍外（增益 1），1 = 完全在範圍內（增益 = 雙手音量）。只有跨邊界時平滑，
        // 範圍內雙手的變化直接反映，手感才不會拖。
        private float _blend;

        public float Update(Vector3 listenerHead, Vector3 target, float handsVolume, float deltaTime)
        {
            InRange = new Vector2(listenerHead.x - target.x, listenerHead.z - target.z).magnitude < _config.triggerDistanceMeters;
            var targetBlend = InRange ? 1f : 0f;
            _blend = _config.gainSmoothingSeconds > 0f
                ? Mathf.MoveTowards(_blend, targetBlend, deltaTime / _config.gainSmoothingSeconds)
                : targetBlend;
            Gain = Mathf.Lerp(1f, Perceptual(Mathf.Clamp01(handsVolume)), _blend);
            return Gain;
        }
    }
}
