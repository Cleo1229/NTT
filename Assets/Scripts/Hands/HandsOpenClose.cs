using NTT.Cue;
using NTT.Network;
using UnityEngine;

namespace NTT.Hands
{
    /// <summary>
    /// 對應 docs/04 第三節第 1 小節（HandsOpenClose），體驗者專屬：
    /// 雙手各一個標記，兩手之間一條連線（只在 S0 暖身、CUE7→8 關掉一切時顯示）。
    /// 只有雙手都在追蹤中、且距離小於門檻時才算「合」，送 /hands/closed；
    /// 任一手不在視線內（未追蹤）一律視為開啟,只有成功偵測到關閉才算關閉。
    ///
    /// 這裡只回報狀態,「合」之後要不要推進 CUE 是 Server 的事（CLAUDE.md：
    /// Server 是唯一的狀態來源，頭盔不自己推進 CUE）。
    ///
    /// 同一個 build 兩種角色都有這支腳本，但只有體驗者會真的顯示/送出——
    /// 角色還沒決定（RoleSelector 選單還在跑）或角色是表演者時都保持隱藏。
    /// </summary>
    public sealed class HandsOpenClose : MonoBehaviour
    {
        [Tooltip("用來判斷目前角色、送 /hands/closed 的對象。")]
        [SerializeField] private NetworkClient networkClient;

        [Tooltip("判斷連線要不要顯示的 CUE 來源（只在下面 lineVisibleCues 列出的 CUE 顯示連線）。")]
        [SerializeField] private CueDirector cueDirector;

        [Tooltip("左手位置來源,用 OVRCameraRig 的 LeftHandAnchorDetached。")]
        [SerializeField] private Transform leftHandAnchor;

        [Tooltip("右手位置來源,用 OVRCameraRig 的 RightHandAnchorDetached。")]
        [SerializeField] private Transform rightHandAnchor;

        [Tooltip("左手是否在追蹤中的判定來源。")]
        [SerializeField] private OVRHand leftHand;

        [Tooltip("右手是否在追蹤中的判定來源。")]
        [SerializeField] private OVRHand rightHand;

        [Tooltip("手部標記的邊長（公尺）。")]
        [SerializeField] private float markerSize = 0.06f;

        [Tooltip("手部標記的顏色。")]
        [SerializeField] private Color markerColor = Color.white;

        [Tooltip("兩手連線的粗細（公尺）。")]
        [SerializeField] private float lineWidth = 0.004f;

        [Tooltip("兩手連線的顏色（開啟時）。")]
        [SerializeField] private Color lineColorOpen = Color.white;

        [Tooltip("兩手連線的顏色（合起時）。")]
        [SerializeField] private Color lineColorClosed = Color.green;

        [Tooltip("連線只在哪些 CUE 顯示（對應 docs：S0 暖身、CUE7→8 關掉一切，預設 [0, 7]）。")]
        [SerializeField] private int[] lineVisibleCues = { 0, 7 };

        private HandsOpenCloseConfig _config;
        private Transform _leftMarker;
        private Transform _rightMarker;
        private LineRenderer _line;

        private bool _closed;
        private bool _hasSentOnce;
        private float _resendTimer;

        private void Start()
        {
            _config = HandsOpenCloseConfigLoader.Load();
            CreateVisuals();
            SetVisible(false);
        }

        private void Update()
        {
            // 角色還沒決定、或決定是表演者,這支就不該動作——這個功能是體驗者專屬的。
            if (!networkClient.HasStarted || networkClient.LocalRole != Role.Experiencer)
            {
                SetVisible(false);
                return;
            }

            if (leftHandAnchor == null || rightHandAnchor == null)
            {
                SetVisible(false);
                return;
            }

            SetVisible(true);
            UpdateMarkers();
            UpdateClosedState();
        }

        private void UpdateMarkers()
        {
            _leftMarker.position = leftHandAnchor.position;
            _rightMarker.position = rightHandAnchor.position;

            var lineVisible = IsLineVisibleForCurrentCue();
            _line.enabled = lineVisible;
            if (!lineVisible)
            {
                return;
            }

            _line.SetPosition(0, leftHandAnchor.position);
            _line.SetPosition(1, rightHandAnchor.position);
            var color = _closed ? lineColorClosed : lineColorOpen;
            _line.startColor = color;
            _line.endColor = color;
        }

        private bool IsLineVisibleForCurrentCue()
        {
            if (cueDirector == null || !cueDirector.HasReceivedCueState)
            {
                return false;
            }

            foreach (var cue in lineVisibleCues)
            {
                if (cue == cueDirector.CurrentCue)
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdateClosedState()
        {
            var bothTracked = leftHand != null && leftHand.IsTracked && rightHand != null && rightHand.IsTracked;

            // 任一手不在視線內（未追蹤）一律視為開啟——只有成功偵測到關閉才算關閉。
            var closedNow = bothTracked &&
                Vector3.Distance(leftHandAnchor.position, rightHandAnchor.position) < _config.closeThresholdMeters;

            _resendTimer += Time.unscaledDeltaTime;

            var changed = !_hasSentOnce || closedNow != _closed;
            var dueForResend = _resendTimer >= _config.resendIntervalSeconds;

            if (!changed && !dueForResend)
            {
                return;
            }

            _closed = closedNow;
            _hasSentOnce = true;
            _resendTimer = 0f;
            networkClient.SendHandsClosed(_closed);
        }

        private void SetVisible(bool visible)
        {
            if (_leftMarker != null)
            {
                _leftMarker.gameObject.SetActive(visible);
            }

            if (_rightMarker != null)
            {
                _rightMarker.gameObject.SetActive(visible);
            }

            if (!visible && _line != null)
            {
                _line.enabled = false;
            }
        }

        private void CreateVisuals()
        {
            _leftMarker = CreateMarker("LeftHandMarker");
            _rightMarker = CreateMarker("RightHandMarker");

            var lineGo = new GameObject("HandsLine");
            lineGo.transform.SetParent(transform, false);
            _line = lineGo.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.positionCount = 2;
            _line.startWidth = lineWidth;
            _line.endWidth = lineWidth;
            _line.material = new Material(Shader.Find("Sprites/Default"));
            _line.enabled = false;
        }

        private Transform CreateMarker(string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * markerSize;
            Destroy(go.GetComponent<Collider>());

            var markerRenderer = go.GetComponent<Renderer>();
            markerRenderer.material = new Material(Shader.Find("Sprites/Default")) { color = markerColor };

            return go.transform;
        }
    }
}
