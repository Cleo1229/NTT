using NTT.Common;
using TMPro;
using UnityEngine;

namespace NTT.Network
{
    /// <summary>
    /// 對應 docs/04 第一節：超過 cueTimeoutSeconds 沒收到 /cue/state 就在畫面角落顯示斷線提示。
    /// 開發用，演出時把 NetworkConfig.showDisconnectWarning 關掉就不會顯示。
    /// </summary>
    public sealed class DisconnectIndicator : MonoBehaviour
    {
        [Tooltip("要監看連線狀態（IsConnected）的對象。")]
        [SerializeField] private NetworkClient networkClient;

        [Tooltip("警告文字要掛在哪個攝影機下面，通常是 CenterEyeAnchor。")]
        [SerializeField] private Transform cameraTransform;

        [Tooltip("警告文字的世界座標高度（公尺）。")]
        [SerializeField] private float hudTextHeight = 0.03f;

        private TextMeshPro _warningText;
        private bool _visible;
        private NetworkConfig _config;

        private void Start()
        {
            // 只在啟動時讀一次，避免每個 frame 都讀磁碟；要關閉警告就改設定檔後重啟。
            _config = NetworkConfigLoader.Load();
        }

        private void LateUpdate()
        {
            var shouldShow = _config.showDisconnectWarning && !networkClient.IsConnected;

            if (shouldShow == _visible)
            {
                return;
            }

            _visible = shouldShow;

            if (_visible)
            {
                _warningText = HudTextFactory.Create(
                    cameraTransform, "Server 斷線", HudLayout.DisconnectWarning, hudTextHeight, Color.red);
            }
            else if (_warningText != null)
            {
                Destroy(_warningText.gameObject);
                _warningText = null;
            }
        }
    }
}
