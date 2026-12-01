using System;
using System.Collections;
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using NTT.Common;
using NTT.Network;
using TMPro;
using UnityEngine;

namespace NTT.Calibration
{
    /// <summary>
    /// 對應 docs/04 第二節：錨點校準。三種模式共用同一個結果——建立一個本機空間錨點
    /// （OVRSpatialAnchor），之後所有模組都透過 <see cref="WorldToAnchorSpace"/> /
    /// <see cref="AnchorSpaceToWorld"/> 在「本機座標」跟「錨點座標系」之間轉換，不受模式影響。
    ///
    /// 流程：模式 B（載入已存錨點）失敗 → 模式 A（QR 自動）。模式 A 沒有時間限制，
    /// QR 偵測不到時由人判斷要不要雙手同時捏住食指切換到模式 C（手動兩點）；
    /// 校準完成後同一個手勢改為強制重新校準（見 UpdateOverrideGesture）。
    /// </summary>
    public sealed class CalibrationService : MonoBehaviour
    {
        public static CalibrationService Instance { get; private set; }

        [Tooltip("送 /calib/done、/anchor/reset 的對象。")]
        [SerializeField] private NetworkClient networkClient;

        [Tooltip("提供 centerEyeAnchor（HUD 文字用）跟 rightHandAnchorDetached（模式 C 取點用）的攝影機 rig。")]
        [SerializeField] private OVRCameraRig cameraRig;

        [Tooltip("捏合判定用的右手 OVRHand（模式 C 確認點位、強制重新校準手勢）。")]
        [SerializeField] private OVRHand rightHand;

        [Tooltip("捏合判定用的左手 OVRHand（強制重新校準手勢）。")]
        [SerializeField] private OVRHand leftHand;

        [Tooltip("模式 A 取樣中、尚未穩定時，QR code 外框的顏色。")]
        [SerializeField] private Color samplingFrameColor = Color.yellow;

        [Tooltip("模式 A 取樣完成、已鎖定時，QR code 外框的顏色。")]
        [SerializeField] private Color capturedFrameColor = Color.green;

        [Tooltip("QR code 外框、開發用座標軸/標記點的線條粗細（公尺）。")]
        [SerializeField] private float frameLineWidth = 0.005f;

        [Tooltip("QR code trackable 沒有 PlaneRect 資料時，框要畫多大（正方形邊長，公尺）。")]
        [SerializeField] private float fallbackFrameSize = 0.15f;

        public Transform AnchorTransform { get; private set; }

        /// <summary>校準是否已完成（錨點已建立/載入）。姿態送出／遠端顯示要等這個是 true 才能用
        /// <see cref="WorldToAnchorSpace"/> 等轉換，否則 AnchorTransform 還是 null,算出來的座標沒意義。</summary>
        public bool IsCalibrated => _state == State.Done;

        private enum State
        {
            LoadingSaved,
            QrAuto,
            ManualTwoPoint,
            Done,
        }

        private CalibrationConfig _config;
        private State _state;
        private PinchHoldTracker _overrideGestureTracker;
        private bool _calibDonePending;
        private float _calibDoneRepeatTimer;

        private readonly Dictionary<string, MarkerSampler> _samplers = new();
        private readonly Dictionary<string, MRUKTrackable> _activeTrackables = new();
        private readonly Dictionary<string, GameObject> _markerFrames = new();

        private OVRSpatialAnchor _anchorComponent;
        private TextMeshPro _instructionText;
        private GameObject _gizmoRoot;
        private TextMeshPro _handReadoutText;

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Start()
        {
            _config = CalibrationConfigLoader.Load();
            _overrideGestureTracker = new PinchHoldTracker(_config.overrideGestureHoldSeconds, _config.pinchGraceSeconds);

            // 校準本身不依賴角色/網路——不等 RoleSelector 選完就直接開始找錨點，
            // 避免角色選單卡住時連帶卡死校準。/calib/done 需要角色，那一步單獨處理
            // （見 OnCalibrationSucceeded／Update 裡的 _calibDonePending）。
            BeginModeB();
        }

        private void Update()
        {
            UpdateOverrideGesture();

            switch (_state)
            {
                case State.QrAuto:
                    UpdateModeA();
                    break;
            }

            if (_calibDonePending && networkClient.HasStarted)
            {
                _calibDonePending = false;
                _calibDoneRepeatTimer = 0f;
                networkClient.SendCalibDone();
            }

            // 已校準時持續重送，Server 超過幾秒沒收到就在面板顯示「未校準」（重新校準中也會停送）
            if (_state == State.Done && networkClient.HasStarted)
            {
                _calibDoneRepeatTimer += Time.unscaledDeltaTime;
                if (_calibDoneRepeatTimer >= _config.calibDoneRepeatSeconds)
                {
                    _calibDoneRepeatTimer = 0f;
                    networkClient.SendCalibDone();
                }
            }
        }

        private void LateUpdate()
        {
            UpdateHandReadout();
            ApplyUiVisibility();
        }

        /// <summary>
        /// 隱藏所有校準相關的畫面（提示文字、QR 框、座標軸、手部座標），校準邏輯照常運作。
        /// 演出開始後由內容層設成 true，重置回演出前再設回 false（盤點確認）。
        /// </summary>
        public bool UiHidden { get; set; }

        private void ApplyUiVisibility()
        {
            var visible = !UiHidden;
            if (_instructionText != null && _instructionText.gameObject.activeSelf != visible)
            {
                _instructionText.gameObject.SetActive(visible);
            }

            if (_handReadoutText != null && _handReadoutText.gameObject.activeSelf != visible)
            {
                _handReadoutText.gameObject.SetActive(visible);
            }

            if (_gizmoRoot != null && _gizmoRoot.activeSelf != visible)
            {
                _gizmoRoot.SetActive(visible);
            }

            foreach (var frame in _markerFrames.Values)
            {
                if (frame != null && frame.activeSelf != visible)
                {
                    frame.SetActive(visible);
                }
            }
        }

        // ---------- 模式 B：載入已存錨點 ----------

        private async void BeginModeB()
        {
            _state = State.LoadingSaved;

            if (!AnchorStore.TryLoad(out var uuid))
            {
                BeginModeA();
                return;
            }

            var buffer = new List<OVRSpatialAnchor.UnboundAnchor>();
            var fetchResult = await OVRSpatialAnchor.LoadUnboundAnchorsAsync(new[] { uuid }, buffer);

            if (!fetchResult.Success || buffer.Count == 0)
            {
                Debug.LogWarning($"{nameof(CalibrationService)}：載入已存錨點失敗，改用模式 A。");
                BeginModeA();
                return;
            }

            var unbound = buffer[0];
            var localized = await unbound.LocalizeAsync();
            if (!localized)
            {
                Debug.LogWarning($"{nameof(CalibrationService)}：已存錨點定位失敗，改用模式 A。");
                BeginModeA();
                return;
            }

            var anchorGo = new GameObject("AnchorOrigin");
            var anchorComponent = anchorGo.AddComponent<OVRSpatialAnchor>();
            unbound.BindTo(anchorComponent);

            _anchorComponent = anchorComponent;
            AnchorTransform = anchorGo.transform;

            OnCalibrationSucceeded();
        }

        // ---------- 模式 A：QR code 自動校準 ----------

        private void BeginModeA()
        {
            _state = State.QrAuto;

            _samplers.Clear();
            _samplers[_config.anchorAPayload] = new MarkerSampler();
            _samplers[_config.anchorBPayload] = new MarkerSampler();
            _activeTrackables.Clear();
            ClearMarkerFrames();

            ShowInstruction(
                $"請看向地上兩張 QR code\n{_config.anchorAPayload} / {_config.anchorBPayload}\n" +
                "(偵測不到時，雙手同時捏住食指可切換成手動校準)");

            if (MRUK.Instance == null)
            {
                Debug.LogWarning($"{nameof(CalibrationService)}：場景中找不到 MRUK.Instance，直接改用模式 C。");
                BeginModeC();
                return;
            }

            MRUK.Instance.SceneSettings.TrackableAdded.AddListener(OnTrackableAdded);
            MRUK.Instance.SceneSettings.TrackableRemoved.AddListener(OnTrackableRemoved);

            var trackerConfig = MRUK.Instance.SceneSettings.TrackerConfiguration;
            trackerConfig.QRCodeTrackingEnabled = true;
            MRUK.Instance.SceneSettings.TrackerConfiguration = trackerConfig;
        }

        private void EndModeA()
        {
            if (MRUK.Instance != null)
            {
                MRUK.Instance.SceneSettings.TrackableAdded.RemoveListener(OnTrackableAdded);
                MRUK.Instance.SceneSettings.TrackableRemoved.RemoveListener(OnTrackableRemoved);

                var trackerConfig = MRUK.Instance.SceneSettings.TrackerConfiguration;
                trackerConfig.QRCodeTrackingEnabled = false;
                MRUK.Instance.SceneSettings.TrackerConfiguration = trackerConfig;
            }

            ClearMarkerFrames();
            _activeTrackables.Clear();
        }

        private void OnTrackableAdded(MRUKTrackable trackable)
        {
            if (_state != State.QrAuto || trackable.TrackableType != OVRAnchor.TrackableType.QRCode)
            {
                return;
            }

            var payload = trackable.MarkerPayloadString;
            if (!_samplers.ContainsKey(payload))
            {
                return;
            }

            _activeTrackables[payload] = trackable;
            CreateMarkerFrame(payload, trackable);
        }

        private void OnTrackableRemoved(MRUKTrackable trackable)
        {
            var payload = trackable.MarkerPayloadString;
            if (payload != null && _activeTrackables.TryGetValue(payload, out var current) && current == trackable)
            {
                _activeTrackables.Remove(payload);
            }
        }

        private void UpdateModeA()
        {
            var now = Time.unscaledTime;

            foreach (var kvp in _activeTrackables)
            {
                var payload = kvp.Key;
                var trackable = kvp.Value;
                if (trackable == null || !trackable.IsTracked)
                {
                    continue;
                }

                var sampler = _samplers[payload];
                sampler.AddSample(trackable.transform.position, now, _config.sampleDurationSeconds, _config.shakeThresholdMeters);
                SetMarkerFrameColor(payload, sampler.Captured ? capturedFrameColor : samplingFrameColor);
            }

            var samplerA = _samplers[_config.anchorAPayload];
            var samplerB = _samplers[_config.anchorBPayload];
            if (samplerA.Captured && samplerB.Captured)
            {
                var pointA = samplerA.CapturedPosition;
                var pointB = samplerB.CapturedPosition;
                EndModeA();
                FinishCalibration(pointA, pointB);
            }
        }

        // ---------- 模式 C：手動兩點校準 ----------

        private void BeginModeC()
        {
            _state = State.ManualTwoPoint;
            StartCoroutine(ManualTwoPointRoutine());
        }

        private IEnumerator ManualTwoPointRoutine()
        {
            ShowInstruction($"手動校準\n走到標記 {_config.anchorAPayload}，捏右手食指確認");
            yield return WaitForPinchHold(rightHand);
            var pointA = cameraRig.rightHandAnchorDetached.position;

            ShowInstruction($"走到標記 {_config.anchorBPayload}，捏右手食指確認");
            yield return WaitForPinchHold(rightHand);
            var pointB = cameraRig.rightHandAnchorDetached.position;

            FinishCalibration(pointA, pointB);
        }

        private IEnumerator WaitForPinchHold(OVRHand hand)
        {
            var tracker = new PinchHoldTracker(_config.pinchHoldSeconds, _config.pinchGraceSeconds);
            while (true)
            {
                var pinching = hand != null && hand.GetFingerIsPinching(OVRHand.HandFinger.Index);
                if (tracker.Update(pinching, Time.unscaledDeltaTime))
                {
                    yield break;
                }

                yield return null;
            }
        }

        // ---------- 共通：建立並儲存錨點 ----------

        private async void FinishCalibration(Vector3 pointA, Vector3 pointB)
        {
            HideInstruction();

            var forward = HorizontalDirection(pointA, pointB);
            var rotation = Quaternion.LookRotation(forward, Vector3.up);

            var anchorGo = new GameObject("AnchorOrigin");
            anchorGo.transform.SetPositionAndRotation(pointA, rotation);

            var anchorComponent = anchorGo.AddComponent<OVRSpatialAnchor>();
            var localized = await anchorComponent.WhenLocalizedAsync();
            if (!localized)
            {
                Debug.LogError($"{nameof(CalibrationService)}：新錨點定位失敗，重新進入模式 A。");
                Destroy(anchorGo);
                BeginModeA();
                return;
            }

            var saveResult = await anchorComponent.SaveAnchorAsync();
            if (saveResult.Success)
            {
                AnchorStore.Save(anchorComponent.Uuid);
            }
            else
            {
                Debug.LogError($"{nameof(CalibrationService)}：錨點儲存失敗：{saveResult.Status}");
            }

            _anchorComponent = anchorComponent;
            AnchorTransform = anchorGo.transform;

            if (_config.showDevGizmos)
            {
                ShowDevGizmo(pointA, pointB);
            }

            OnCalibrationSucceeded();
        }

        private void OnCalibrationSucceeded()
        {
            _state = State.Done;

            // 角色可能還沒選好（RoleSelector 選單還在跑），這時候先記著，
            // 等 NetworkClient 啟動後 Update() 會自動補送，不會漏掉也不會卡住這裡。
            if (networkClient.HasStarted)
            {
                networkClient.SendCalibDone();
            }
            else
            {
                _calibDonePending = true;
            }
        }

        private static Vector3 HorizontalDirection(Vector3 a, Vector3 b)
        {
            var diff = b - a;
            diff.y = 0f;
            return diff.sqrMagnitude < 1e-6f ? Vector3.forward : diff.normalized;
        }

        // ---------- 開發用：強制重新校準 ----------

        // 雙手同時捏住食指是「人工介入」手勢，意義依目前狀態而定：
        // 模式 A 時 = 手動放棄 QR、改用手動校準；校準完成後 = 強制重新校準。
        // 不用時間限制自動切模式，全部交給人判斷。
        private void UpdateOverrideGesture()
        {
            var bothPinching =
                rightHand != null && rightHand.GetFingerIsPinching(OVRHand.HandFinger.Index) &&
                leftHand != null && leftHand.GetFingerIsPinching(OVRHand.HandFinger.Index);

            if (!_overrideGestureTracker.Update(bothPinching, Time.unscaledDeltaTime))
            {
                return;
            }

            switch (_state)
            {
                case State.QrAuto:
                    EndModeA();
                    BeginModeC();
                    break;
                case State.Done:
                    // 演出進行中（校準畫面被隱藏）不接受強制重新校準：體驗者合掌、表演者抓物件等手勢
                    // 可能被誤判成雙手捏食指，一觸發就會清掉錨點，分身與物件全部失效（使用者回報重置後失效）。
                    // 要重新校準請在演出開始前（重置回 CUE0、校準畫面出現時）做這個手勢
                    if (!UiHidden)
                    {
                        ForceRecalibrate();
                    }

                    break;
            }
        }

        public async void ForceRecalibrate()
        {
            networkClient.SendAnchorReset();
            AnchorStore.Clear();
            ClearGizmo();

            if (_anchorComponent != null)
            {
                var anchorToErase = _anchorComponent;
                _ = anchorToErase.EraseAnchorAsync();
                _anchorComponent = null;
                AnchorTransform = null;
                await System.Threading.Tasks.Task.Yield();
                if (anchorToErase != null)
                {
                    Destroy(anchorToErase.gameObject);
                }
            }

            BeginModeA();
        }

        // ---------- 視覺：QR 框、指示文字、開發用座標軸、手部座標讀出 ----------

        private void CreateMarkerFrame(string payload, MRUKTrackable trackable)
        {
            if (_markerFrames.ContainsKey(payload))
            {
                return;
            }

            var size = trackable.PlaneRect.HasValue ? trackable.PlaneRect.Value.size : new Vector2(fallbackFrameSize, fallbackFrameSize);
            var frameGo = new GameObject($"MarkerFrame_{payload}");
            frameGo.transform.SetParent(trackable.transform, false);

            var lineRenderer = frameGo.AddComponent<LineRenderer>();
            lineRenderer.useWorldSpace = false;
            lineRenderer.loop = true;
            lineRenderer.positionCount = 4;
            lineRenderer.startWidth = frameLineWidth;
            lineRenderer.endWidth = frameLineWidth;
            lineRenderer.material = new Material(Shader.Find("Sprites/Default"));
            lineRenderer.startColor = samplingFrameColor;
            lineRenderer.endColor = samplingFrameColor;

            var halfX = size.x * 0.5f;
            var halfY = size.y * 0.5f;
            lineRenderer.SetPositions(new[]
            {
                new Vector3(-halfX, -halfY, 0f),
                new Vector3(halfX, -halfY, 0f),
                new Vector3(halfX, halfY, 0f),
                new Vector3(-halfX, halfY, 0f),
            });

            _markerFrames[payload] = frameGo;
        }

        private void SetMarkerFrameColor(string payload, Color color)
        {
            if (!_markerFrames.TryGetValue(payload, out var frameGo) || frameGo == null)
            {
                return;
            }

            var lineRenderer = frameGo.GetComponent<LineRenderer>();
            lineRenderer.startColor = color;
            lineRenderer.endColor = color;
        }

        private void ClearMarkerFrames()
        {
            foreach (var frameGo in _markerFrames.Values)
            {
                if (frameGo != null)
                {
                    Destroy(frameGo);
                }
            }

            _markerFrames.Clear();
        }

        private void ShowInstruction(string text)
        {
            if (_instructionText == null)
            {
                _instructionText = HudTextFactory.Create(
                    cameraRig.centerEyeAnchor, text, HudLayout.CalibrationInstruction, 0.04f, Color.white);
            }
            else
            {
                _instructionText.text = text;
            }
        }

        private void HideInstruction()
        {
            if (_instructionText != null)
            {
                Destroy(_instructionText.gameObject);
                _instructionText = null;
            }
        }

        private void ShowDevGizmo(Vector3 pointA, Vector3 pointB)
        {
            ClearGizmo();

            _gizmoRoot = new GameObject("CalibrationGizmo");

            CreateAxisLine(_gizmoRoot.transform, AnchorTransform.position, AnchorTransform.position + AnchorTransform.right * 0.3f, Color.red);
            CreateAxisLine(_gizmoRoot.transform, AnchorTransform.position, AnchorTransform.position + AnchorTransform.up * 0.3f, Color.green);
            CreateAxisLine(_gizmoRoot.transform, AnchorTransform.position, AnchorTransform.position + AnchorTransform.forward * 0.3f, Color.blue);

            CreateCrossMarker(_gizmoRoot.transform, pointA, Color.red);
            CreateCrossMarker(_gizmoRoot.transform, pointB, Color.blue);
        }

        private void ClearGizmo()
        {
            if (_gizmoRoot != null)
            {
                Destroy(_gizmoRoot);
                _gizmoRoot = null;
            }
        }

        private static void CreateAxisLine(Transform parent, Vector3 from, Vector3 to, Color color)
        {
            var go = new GameObject("Axis");
            go.transform.SetParent(parent, true);
            var lineRenderer = go.AddComponent<LineRenderer>();
            lineRenderer.useWorldSpace = true;
            lineRenderer.positionCount = 2;
            lineRenderer.startWidth = 0.004f;
            lineRenderer.endWidth = 0.004f;
            lineRenderer.material = new Material(Shader.Find("Sprites/Default"));
            lineRenderer.startColor = color;
            lineRenderer.endColor = color;
            lineRenderer.SetPosition(0, from);
            lineRenderer.SetPosition(1, to);
        }

        private static void CreateCrossMarker(Transform parent, Vector3 position, Color color)
        {
            const float halfSize = 0.05f;

            var go = new GameObject("Marker");
            go.transform.SetParent(parent, true);
            var lineRenderer = go.AddComponent<LineRenderer>();
            lineRenderer.useWorldSpace = true;
            lineRenderer.positionCount = 4;
            lineRenderer.numCapVertices = 0;
            lineRenderer.startWidth = 0.004f;
            lineRenderer.endWidth = 0.004f;
            lineRenderer.material = new Material(Shader.Find("Sprites/Default"));
            lineRenderer.startColor = color;
            lineRenderer.endColor = color;
            lineRenderer.SetPositions(new[]
            {
                position + new Vector3(-halfSize, 0f, 0f),
                position + new Vector3(halfSize, 0f, 0f),
                position + new Vector3(0f, 0f, -halfSize),
                position + new Vector3(0f, 0f, halfSize),
            });
        }

        private void UpdateHandReadout()
        {
            var shouldShow = _state == State.Done && _config.showDevGizmos;

            if (!shouldShow)
            {
                if (_handReadoutText != null)
                {
                    Destroy(_handReadoutText.gameObject);
                    _handReadoutText = null;
                }

                return;
            }

            var anchorSpacePosition = WorldToAnchorSpace(cameraRig.rightHandAnchorDetached.position);
            var text = $"右手(錨點座標)\n{anchorSpacePosition.x:F2}, {anchorSpacePosition.y:F2}, {anchorSpacePosition.z:F2}";

            if (_handReadoutText == null)
            {
                _handReadoutText = HudTextFactory.Create(
                    cameraRig.centerEyeAnchor, text, HudLayout.HandReadout, 0.03f, Color.cyan);
            }
            else
            {
                _handReadoutText.text = text;
            }
        }

        // ---------- 公開給其他模組用的座標轉換（之後姿態送出／顯示都要透過這裡） ----------

        public Vector3 WorldToAnchorSpace(Vector3 worldPosition) =>
            AnchorTransform != null ? AnchorTransform.InverseTransformPoint(worldPosition) : worldPosition;

        public Vector3 AnchorSpaceToWorld(Vector3 anchorPosition) =>
            AnchorTransform != null ? AnchorTransform.TransformPoint(anchorPosition) : anchorPosition;

        public Quaternion WorldToAnchorRotation(Quaternion worldRotation) =>
            AnchorTransform != null ? Quaternion.Inverse(AnchorTransform.rotation) * worldRotation : worldRotation;

        public Quaternion AnchorToWorldRotation(Quaternion anchorRotation) =>
            AnchorTransform != null ? AnchorTransform.rotation * anchorRotation : anchorRotation;

        // ---------- 取樣輔助 ----------

        private sealed class MarkerSampler
        {
            public bool Captured { get; private set; }
            public Vector3 CapturedPosition { get; private set; }

            private readonly List<Vector3> _samples = new();
            private float _windowStartTime;

            public void AddSample(Vector3 position, float now, float sampleDurationSeconds, float shakeThresholdMeters)
            {
                if (Captured)
                {
                    return;
                }

                if (_samples.Count == 0)
                {
                    _windowStartTime = now;
                }
                else if (Vector3.Distance(position, Mean()) > shakeThresholdMeters)
                {
                    _samples.Clear();
                    _windowStartTime = now;
                }

                _samples.Add(position);

                if (now - _windowStartTime >= sampleDurationSeconds)
                {
                    CapturedPosition = Mean();
                    Captured = true;
                }
            }

            private Vector3 Mean()
            {
                var sum = Vector3.zero;
                foreach (var sample in _samples)
                {
                    sum += sample;
                }

                return sum / _samples.Count;
            }
        }
    }
}
