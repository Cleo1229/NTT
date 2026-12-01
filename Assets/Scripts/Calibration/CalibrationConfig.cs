using System;

namespace NTT.Calibration
{
    /// <summary>
    /// 對應 doc/04 第二節的可調數值，不寫死在程式裡。
    /// </summary>
    [Serializable]
    public class CalibrationConfig
    {
        // 要跟實際印出來、貼在地上的 QR code 內容一字不差（含大小寫）。
        public string anchorAPayload = "Anchor1";
        public string anchorBPayload = "Anchor2";

        // 模式 A：每個標記收集這麼長時間的位置樣本取平均；期間晃動超過門檻就重新收集。
        public float sampleDurationSeconds = 1f;
        public float shakeThresholdMeters = 0.03f;

        // 模式 C：在每個標記點，捏著食指不放這麼久才算確認。
        public float pinchHoldSeconds = 0.3f;

        // 雙手同時捏著食指這麼久 = 人工介入手勢：模式 A 時手動切換成模式 C；
        // 校準完成後則是強制重新校準（進模式 A）。不用時間限制自動切模式。
        public float overrideGestureHoldSeconds = 1.5f;

        // 捏合中途短暫斷開（手指互相遮擋造成的追蹤雜訊）可以容忍幾秒不整個重算，
        // 用在上面兩個「捏著不放」的判定上，提升觸發穩定度。
        public float pinchGraceSeconds = 0.15f;

        // 開發用：顯示錨點座標軸、A/B 取樣點、右手即時錨點座標（給兩台對齊驗收用）。
        public bool showDevGizmos = true;

        // 校準完成後每隔幾秒重送一次 /calib/done（doc/02），Server 重開也知道這台已校準（面板演出前檢查用）
        public float calibDoneRepeatSeconds = 2f;
    }
}
