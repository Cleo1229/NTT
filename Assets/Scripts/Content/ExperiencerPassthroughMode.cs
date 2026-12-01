using System;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class ExperiencerPassthroughModeConfig
    {
        // 體驗者在這些 CUE 是純 VR（Passthrough 關掉）。CUE0 另外看 vrAfterCue0Dissolve。
        // CUE8→9 回到現實時 Passthrough 回來（之後實作 CUE8 時再調整）。
        public int[] vrCues = { 1, 2, 3, 4, 5, 6, 7 };

        // CUE0 有機空間溶解完成（轉場進度到 1）之後就轉成純 VR（盤點確認）
        public bool vrAfterCue0Dissolve = true;

        // CUE8 回到現實（盤點確認）：繭溶解消失 → 純黑空間停留 blackHoldSeconds → Passthrough 在
        // passthroughFadeInSeconds 內從透明漸漸浮現（OVRPassthroughLayer.textureOpacity 0→1）
        public int returnToRealityCue = 8;
        public float blackHoldSeconds = 2f;
        public float passthroughFadeInSeconds = 6f;

        // 使用者指示（2026-11-14）：繭出現後背景是白色（原本是黑色）。CUE2 開頭（有機空間正在溶解消失時）
        // 從黑漸漸變白，維持到 CUE7；CUE8 跟繭一起（繭溶解的時間內）變回黑色，
        // 之後的純黑停留＋Passthrough 浮現照舊（Passthrough 要背景是透明黑才透得出來）
        public bool whiteBackground = true;
        public Color whiteBackgroundColor = new(240f / 255f, 240f / 255f, 240f / 255f, 1f); // 使用者指示：#F0F0F0
        public int[] whiteBackgroundCues = { 2, 3, 4, 5, 6, 7 };
        public float whiteFadeInStartSeconds = 0f;
        public float whiteFadeInSeconds = 3f;
    }

    /// <summary>
    /// 體驗者的 Passthrough 開關：Passthrough 溶解成有機空間後就是純 VR，看不到真實空間（盤點確認）。
    /// 用 OVRPassthroughLayer.hidden 隱藏，不關掉 Passthrough 功能本身。
    /// CUE8 回到現實：繭溶解完先停在純黑空間，再讓 Passthrough 不透明度慢慢從 0 到 1，真實空間漸漸浮現。
    /// 表演者全程維持 Passthrough。
    /// </summary>
    public sealed class ExperiencerPassthroughMode : MonoBehaviour
    {
        public const string ConfigFileName = "experiencer_passthrough_mode_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private Cue0Warmup cue0Warmup;

        [Tooltip("繭在 CUE8 溶解消失的進度來源。")]
        [SerializeField] private Cue5Content cocoonDissolve;

        [Tooltip("OVRCameraRig/CenterEyeAnchor 上的 OVRPassthroughLayer。")]
        [SerializeField] private OVRPassthroughLayer passthroughLayer;

        [Tooltip("要改背景顏色的相機（CenterEyeAnchor）；空的話用 Camera.main。")]
        [SerializeField] private Camera backgroundCamera;

        /// <summary>目前是否為純 VR（Passthrough 隱藏）。</summary>
        public bool IsPureVr { get; private set; }

        /// <summary>CUE8 真實空間浮現的進度 0–1（給之後 credit 等效果用）。</summary>
        public float RealityFadeIn { get; private set; }

        /// <summary>背景白色的程度 0–1（0 = 原本的透明黑）。</summary>
        public float WhiteBackground { get; private set; }

        private ExperiencerPassthroughModeConfig _config;
        private Color _originalBackground;
        private bool _hasOriginalBackground;

        private void Start()
        {
            _config = ContentConfigLoader.Load<ExperiencerPassthroughModeConfig>(ConfigFileName);
            if (backgroundCamera == null)
            {
                backgroundCamera = Camera.main;
            }

            if (backgroundCamera != null)
            {
                _originalBackground = backgroundCamera.backgroundColor;
                _hasOriginalBackground = true;
            }
        }

        private void UpdateBackground(bool isExperiencer, bool returning)
        {
            var white = 0f;
            if (_config.whiteBackground && isExperiencer && cueClock.HasCue)
            {
                var cue = cueClock.CurrentCue;
                if (Array.IndexOf(_config.whiteBackgroundCues, cue) >= 0)
                {
                    // 前一段已經是白的（例如中途跳段）就不重新淡入
                    var fadesIn = Array.IndexOf(_config.whiteBackgroundCues, cue - 1) < 0;
                    white = fadesIn ? cueClock.Progress(_config.whiteFadeInStartSeconds, _config.whiteFadeInSeconds) : 1f;
                }
                else if (returning && cocoonDissolve != null)
                {
                    // CUE8：繭溶解的那幾秒內一起變回黑（分身放大期間維持白）
                    white = 1f - cueClock.Progress(cocoonDissolve.FadeOutStartSeconds,
                        cocoonDissolve.FadeOutEndSeconds - cocoonDissolve.FadeOutStartSeconds);
                }
            }

            white = white * white * (3f - 2f * white);
            WhiteBackground = white;
            if (!_hasOriginalBackground)
            {
                return;
            }

            var color = white > 0f ? Color.Lerp(_originalBackground, _config.whiteBackgroundColor, white) : _originalBackground;
            if (backgroundCamera.backgroundColor != color)
            {
                backgroundCamera.backgroundColor = color;
            }
        }

        private void Update()
        {
            var isExperiencer = networkClient.HasStarted && networkClient.LocalRole == Role.Experiencer;
            var cue = cueClock.CurrentCue;
            var returning = isExperiencer && cueClock.HasCue && cue == _config.returnToRealityCue;
            var opacity = 1f;
            if (returning)
            {
                var fadeInStart = (cocoonDissolve != null ? cocoonDissolve.FadeOutEndSeconds : 0f) + _config.blackHoldSeconds;
                RealityFadeIn = cueClock.Progress(fadeInStart, _config.passthroughFadeInSeconds);
                opacity = RealityFadeIn * RealityFadeIn * (3f - 2f * RealityFadeIn);
            }
            else
            {
                RealityFadeIn = 0f;
            }

            var pureVr = isExperiencer && cueClock.HasCue &&
                (Array.IndexOf(_config.vrCues, cue) >= 0 ||
                 (cue == 0 && _config.vrAfterCue0Dissolve && cue0Warmup != null && cue0Warmup.DissolveProgress >= 1f) ||
                 (returning && opacity <= 0f));

            IsPureVr = pureVr;
            UpdateBackground(isExperiencer, returning);
            if (passthroughLayer == null)
            {
                return;
            }

            if (passthroughLayer.hidden != pureVr)
            {
                passthroughLayer.hidden = pureVr;
            }

            if (!Mathf.Approximately(passthroughLayer.textureOpacity, opacity))
            {
                passthroughLayer.textureOpacity = opacity;
            }
        }
    }
}
