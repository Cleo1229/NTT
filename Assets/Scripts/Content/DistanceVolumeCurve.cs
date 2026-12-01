using System;
using UnityEngine;

namespace NTT.Content
{
    /// <summary>
    /// 距離 → 音量 0–1 的換算，跟 Server 的 app/volume.py `_apply_curve` 同一套規則
    /// （min 以內＝重疊＝0，max 以上＝1，中間 linear 或 exponential(t²)），數值放各自的設定檔。
    /// </summary>
    [Serializable]
    public class DistanceVolumeCurve
    {
        public float minDist = 0f;
        public float maxDist = 0.6f;
        // "linear" | "exponential"
        public string curve = "linear";

        public float Evaluate(float distance)
        {
            if (distance <= minDist)
            {
                return 0f;
            }

            if (distance >= maxDist)
            {
                return 1f;
            }

            var t = (distance - minDist) / Mathf.Max(maxDist - minDist, 1e-5f);
            return curve == "exponential" ? t * t : t;
        }
    }
}
