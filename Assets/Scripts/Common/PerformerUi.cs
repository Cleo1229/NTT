using System;
using NTT.Content;

namespace NTT.Common
{
    [Serializable]
    public class PerformerUiConfig
    {
        // 使用者指示（2026-11-15）：表演者頭盔上的 UI（CUE 顯示、波形圓環＋狀態字、海的四個圈圈＋字）比原本更明顯。
        // 乘在各自的不透明度上（上限 1）：1 = 原本，大於 1 更不透明（4：圓環原本 0.25 → 1、海圈圈 0.6 → 1、文字背板 0.55 → 1），
        // 小於 1 更透明。注意表演者頭盔整體還會再乘 PerformerVirtualOpacity（預設 0.5）
        public float uiAlpha = 4f;

        // 線條（圓環、海的圈圈）粗細倍數，1 = 原本
        public float lineWidthScale = 2f;
    }

    /// <summary>表演者 UI 的透明度（設定檔 performer_ui_config.json，第一次用到時讀）。</summary>
    public static class PerformerUi
    {
        public const string ConfigFileName = "performer_ui_config.json";

        private static PerformerUiConfig _config;

        private static PerformerUiConfig Config => _config ??= ContentConfigLoader.Load<PerformerUiConfig>(ConfigFileName);

        public static float Alpha => Config.uiAlpha;

        public static float LineWidthScale => Config.lineWidthScale;

        public static UnityEngine.Color Apply(UnityEngine.Color c) => new(c.r, c.g, c.b, UnityEngine.Mathf.Clamp01(c.a * Alpha));
    }
}
