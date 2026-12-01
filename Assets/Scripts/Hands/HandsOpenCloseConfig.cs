using System;

namespace NTT.Hands
{
    /// <summary>
    /// 對應 docs/04 第三節第 1 小節（HandsOpenClose）的可調數值，不寫死在程式裡——
    /// 關閉門檻要「現場調整」，寫在設定檔符合這個需求。
    /// </summary>
    [Serializable]
    public class HandsOpenCloseConfig
    {
        // 雙手距離小於這個值（公尺）才算「合」。別設太小——合掌時手勢追蹤容易遺失，
        // 必須在雙手靠近、仍在追蹤的瞬間就判定成功，門檻太小等於永遠追不到那一瞬間。
        public float closeThresholdMeters = 0.15f;

        // /hands/closed 狀態沒變時，仍然每隔這麼多秒重送一次（心跳,比照 /hello 的做法）。
        public float resendIntervalSeconds = 0.5f;
    }
}
