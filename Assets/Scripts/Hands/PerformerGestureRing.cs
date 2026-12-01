using System.Collections;
using NTT.Common;
using NTT.Network;
using TMPro;
using UnityEngine;

namespace NTT.Hands
{
    /// <summary>
    /// 對應 docs/04 第四節第 1、2 小節，表演者專屬：
    /// 視線中心前方的圓環（僅表演者頭盔顯示），手進入圓內停留夠久就觸發「顯示/隱藏波形」
    /// （送 /event waveform_toggle）。觸發後要先離開圓環才能再次觸發。
    ///
    /// SCENE3 的物件搬移也用這個圓環（盤點確認）：觸發時先問 <see cref="TriggerOverride"/>，
    /// 物件模組接手（抓起/放下物件）就不切換波形；沒有接手才照原本切換波形。
    /// </summary>
    public sealed class PerformerGestureRing : MonoBehaviour
    {
        [Tooltip("用來判斷角色、送 waveform_toggle 事件、取得目前波形狀態的對象。")]
        [SerializeField] private NetworkClient networkClient;

        [Tooltip("頭部來源，通常是 OVRCameraRig 的 CenterEyeAnchor。")]
        [SerializeField] private Transform head;

        [Tooltip("左手位置來源，用 OVRCameraRig 的 LeftHandAnchorDetached。")]
        [SerializeField] private Transform leftHandAnchor;

        [Tooltip("右手位置來源，用 OVRCameraRig 的 RightHandAnchorDetached。")]
        [SerializeField] private Transform rightHandAnchor;

        [Tooltip("圓環線條粗細（公尺）。")]
        [SerializeField] private float ringLineWidth = 0.004f;

        [Tooltip("圓環線段數（越多越圓）。")]
        [SerializeField] private int ringSegments = 48;

        [Tooltip("手不在圓內時的淡顏色。")]
        [SerializeField] private Color dimColor = new(1f, 1f, 1f, 0.25f);

        [Tooltip("手進入圓內時的高亮顏色。")]
        [SerializeField] private Color highlightColor = Color.cyan;

        [Tooltip("手勢成功觸發時短暫閃一下的顏色。")]
        [SerializeField] private Color flashColor = Color.white;

        [Tooltip("觸發閃爍持續時間（秒）。")]
        [SerializeField] private float flashSeconds = 0.15f;

        [Tooltip("目前波形顯示/隱藏狀態文字跟圓環的垂直間距（公尺），正式演出也會用到,不是開發用 HUD——" +
                 "表演者實際操作時記不住現在是哪個狀態，才加這個（跟 docs/04 其他開發用 HUD 不同,不會在最終build被拿掉）。")]
        [SerializeField] private float stateTextVerticalOffset = 0.05f;

        /// <summary>
        /// 手勢觸發時先呼叫（參數＝觸發的那隻手）。回傳 true 表示已經被別的功能用掉（例如 SCENE3 抓物件），
        /// 這次就不切換波形。
        /// </summary>
        public System.Func<Transform, bool> TriggerOverride { get; set; }

        /// <summary>表演者的頭（視線中心），給物件模組判斷「物件在不在圈圈視線內」。</summary>
        public Transform Head => head;

        /// <summary>從眼睛看出去，這個位置是不是落在圓環圈住的範圍（視角）內。</summary>
        public bool IsInRingView(Vector3 worldPosition)
        {
            if (head == null || _config == null)
            {
                return false;
            }

            var toTarget = worldPosition - head.position;
            if (Vector3.Dot(toTarget, head.forward) <= 0f)
            {
                return false;
            }

            var ringHalfAngle = Mathf.Atan2(_config.radiusMeters, _config.ringDistanceMeters) * Mathf.Rad2Deg;
            return Vector3.Angle(head.forward, toTarget) <= ringHalfAngle;
        }

        private PerformerGestureConfig _config;
        private LineRenderer _ring;
        private PinchHoldTracker _dwellTracker;
        private bool _requireExit;
        private bool _lastKnownWaveformVisible;
        private Coroutine _flashRoutine;
        private TextMeshPro _stateText;

        private void Start()
        {
            _config = PerformerGestureConfigLoader.Load();
            _dwellTracker = new PinchHoldTracker(_config.dwellSeconds, 0f);
            CreateRing();
            CreateStateText();
            SetVisible(false);
        }

        private void OnEnable() => networkClient.WaveformVisibleReceived += OnWaveformVisibleReceived;

        private void OnDisable() => networkClient.WaveformVisibleReceived -= OnWaveformVisibleReceived;

        private void OnWaveformVisibleReceived(bool visible)
        {
            _lastKnownWaveformVisible = visible;
            UpdateStateText();
        }

        private void Update()
        {
            if (!networkClient.HasStarted || networkClient.LocalRole != Role.Performer || head == null)
            {
                SetVisible(false);
                return;
            }

            SetVisible(true);
            PositionRing();

            var rightIn = IsHandInCircle(rightHandAnchor);
            var leftIn = IsHandInCircle(leftHandAnchor);
            var inCircle = rightIn || leftIn;
            UpdateRingColor(inCircle);
            UpdateDwell(inCircle, rightIn ? rightHandAnchor : leftHandAnchor);
        }

        private bool IsHandInCircle(Transform handAnchor)
        {
            if (handAnchor == null)
            {
                return false;
            }

            var toHand = handAnchor.position - head.position;
            var forwardDistance = Vector3.Dot(toHand, head.forward);
            if (forwardDistance <= 0f)
            {
                return false; // 手要在頭部前方。
            }

            // 手的位置到頭部前方射線的垂直距離。
            var closestPointOnRay = head.position + head.forward * forwardDistance;
            var perpendicularDistance = Vector3.Distance(handAnchor.position, closestPointOnRay);
            return perpendicularDistance <= _config.radiusMeters;
        }

        private void UpdateDwell(bool inCircle, Transform triggeringHand)
        {
            if (_requireExit)
            {
                if (!inCircle)
                {
                    _requireExit = false;
                }

                return;
            }

            if (_dwellTracker.Update(inCircle, Time.unscaledDeltaTime))
            {
                _requireExit = true;
                if (TriggerOverride != null && TriggerOverride(triggeringHand))
                {
                    Flash();
                    return;
                }

                TriggerWaveformToggle();
            }
        }

        private void TriggerWaveformToggle()
        {
            networkClient.SendWaveformToggle(!_lastKnownWaveformVisible);
            Flash();
        }

        private void Flash()
        {
            if (_flashRoutine != null)
            {
                StopCoroutine(_flashRoutine);
            }

            _flashRoutine = StartCoroutine(FlashRing());
        }

        private IEnumerator FlashRing()
        {
            _ring.startColor = PerformerUi.Apply(flashColor);
            _ring.endColor = PerformerUi.Apply(flashColor);
            yield return new WaitForSecondsRealtime(flashSeconds);
            _flashRoutine = null;
        }

        private void UpdateRingColor(bool inCircle)
        {
            if (_flashRoutine != null)
            {
                return; // 閃爍中,不要被一般的淡/高亮顏色蓋過去。
            }

            var color = PerformerUi.Apply(inCircle ? highlightColor : dimColor);
            _ring.startColor = color;
            _ring.endColor = color;
        }

        private void PositionRing()
        {
            var center = head.position + head.forward * _config.ringDistanceMeters;
            for (var i = 0; i < ringSegments; i++)
            {
                var angle = i / (float)ringSegments * Mathf.PI * 2f;
                var offset = head.right * Mathf.Cos(angle) * _config.radiusMeters +
                             head.up * Mathf.Sin(angle) * _config.radiusMeters;
                _ring.SetPosition(i, center + offset);
            }
        }

        private void CreateRing()
        {
            var go = new GameObject("GestureRing");
            go.transform.SetParent(transform, false);

            _ring = go.AddComponent<LineRenderer>();
            _ring.useWorldSpace = true;
            _ring.loop = true;
            _ring.positionCount = ringSegments;
            _ring.startWidth = ringLineWidth * PerformerUi.LineWidthScale;
            _ring.endWidth = ringLineWidth * PerformerUi.LineWidthScale;
            _ring.material = new Material(Shader.Find("Sprites/Default"));
        }

        /// <summary>
        /// 顯示目前波形是「顯現」還是「隱藏」，掛在圓環正上方、跟著頭部走（跟圓環本身
        /// 一樣用 head-local 座標,圓環用世界座標逐幀算是因為它是 LineRenderer 的多個頂點,
        /// 這塊文字只是單一個 transform,直接掛在 head 下面用本地座標就會自動跟著轉動)。
        /// </summary>
        private void CreateStateText()
        {
            var localPosition = new Vector3(0f, _config.radiusMeters + stateTextVerticalOffset, _config.ringDistanceMeters);
            _stateText = HudTextFactory.Create(head, WaveformStateText(), localPosition, 0.03f, Color.white);
            HudTextFactory.SetAlpha(_stateText, PerformerUi.Alpha);
        }

        private void UpdateStateText()
        {
            if (_stateText != null)
            {
                _stateText.text = WaveformStateText();
            }
        }

        private string WaveformStateText() => _lastKnownWaveformVisible ? "波形：顯現" : "波形：隱藏";

        private void SetVisible(bool visible)
        {
            if (_ring != null)
            {
                _ring.enabled = visible;
            }

            if (_stateText != null)
            {
                _stateText.gameObject.SetActive(visible);
            }
        }
    }
}
