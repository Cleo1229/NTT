using System;
using NTT.Calibration;
using NTT.Cue;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class ShowStartUiGateConfig
    {
        // 「演出還沒開始」= CUE0 且已過時間小於這個值（Server 按開始前、重置後 CUE0 的時間都停在 0）
        public float notStartedElapsedSeconds = 0.05f;

        // 中途被跳回 CUE0 時時間會短暫是 0；要持續這麼久都是「還沒開始」才把 UI 叫回來，避免閃一下
        public float reshowHoldSeconds = 0.5f;
    }

    /// <summary>
    /// 演出開始（CUE0 時間開始走）後隱藏校準畫面（提示文字、QR 框等），直到操作員重置回演出前才再出現（盤點確認）。
    /// 只切顯示，不影響校準本身；判斷依據是 /cue/state 的 CUE 與已過時間，協定不變。
    /// </summary>
    public sealed class ShowStartUiGate : MonoBehaviour
    {
        public const string ConfigFileName = "show_start_ui_gate_config.json";

        [SerializeField] private CueDirector cueDirector;
        [SerializeField] private CalibrationService calibrationService;

        /// <summary>演出是否已經開始。</summary>
        public bool ShowStarted { get; private set; }

        /// <summary>開場畫面（校準提示、角色大字）要不要藏：演出開始，或體驗者頭盔被面板手動隱藏（還沒開始）。</summary>
        public bool StartUiHidden { get; private set; }

        private NetworkClient _networkClient;
        private bool _panelHidden; // 面板「隱藏體驗者開場畫面」（/ui/experiencer_hidden，只影響體驗者頭盔）

        private ShowStartUiGateConfig _config;
        private float _notStartedTime;

        private void Start()
        {
            _config = ContentConfigLoader.Load<ShowStartUiGateConfig>(ConfigFileName);
            _networkClient = FindFirstObjectByType<NetworkClient>();
            if (_networkClient != null)
            {
                _networkClient.ExperiencerUiHiddenReceived += OnPanelHidden;
            }
        }

        private void OnDestroy()
        {
            if (_networkClient != null)
            {
                _networkClient.ExperiencerUiHiddenReceived -= OnPanelHidden;
            }
        }

        private void OnPanelHidden(bool hidden)
        {
            if (hidden != _panelHidden)
            {
                Debug.Log($"[ShowStartUiGate] 面板{(hidden ? "隱藏" : "顯示")}體驗者開場畫面");
            }

            _panelHidden = hidden;
        }

        private void Update()
        {
            var notStarted = !cueDirector.HasReceivedCueState ||
                (cueDirector.CurrentCue == 0 && cueDirector.Elapsed < _config.notStartedElapsedSeconds);

            if (!notStarted)
            {
                ShowStarted = true;
                _notStartedTime = 0f;
            }
            else
            {
                _notStartedTime += Time.unscaledDeltaTime;
                if (_notStartedTime >= _config.reshowHoldSeconds)
                {
                    ShowStarted = false;
                }
            }

            var isExperiencer = _networkClient != null && _networkClient.LocalRole == Role.Experiencer;
            StartUiHidden = ShowStarted || (_panelHidden && isExperiencer);
            calibrationService.UiHidden = StartUiHidden;
        }
    }
}
