using System;
using NTT.Common;
using NTT.Network;
using TMPro;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class PerformerSeaCirclesConfig
    {
        // 只在這些 CUE 出現（使用者指示：SCENE2 = CUE3–5）
        public int[] visibleCues = { 3, 4, 5 };

        // 四個圈圈在表演者眼前的位置（頭部座標，公尺；x 右、y 上、z 前）：上方左右 = 讓海上升，下方左右 = 讓海下降
        public Vector3 upperLeft = new(-0.22f, 0.12f, 0.5f);
        public Vector3 upperRight = new(0.22f, 0.12f, 0.5f);
        public Vector3 lowerLeft = new(-0.22f, -0.28f, 0.5f);
        public Vector3 lowerRight = new(0.22f, -0.28f, 0.5f);
        public float radiusMeters = 0.1f;

        // 手（手掌中心）離圈圈平面前後多遠內都算在圈裡
        public float depthToleranceMeters = 0.15f;

        public float lineWidthMeters = 0.004f;
        public Color raiseColor = new(0.55f, 0.85f, 1f, 0.6f);
        public Color lowerColor = new(0.2f, 0.4f, 1f, 0.6f);
        public Color activeColor = new(1f, 1f, 1f, 1f);

        // 狀態改變時立刻送 /sea/move，之後持續升降中每隔這麼久補送一次（Server 太久沒收到就自動停）
        public float resendSeconds = 1f;

        // 文字提示（使用者指示）：上方圈圈上面、下方圈圈下面各一行，中間顯示目前海平面
        public string raiseLabel = "海上升";
        public string lowerLabel = "海下降";
        public string levelLabelFormat = "海平面 {0}%";
        public float labelHeightMeters = 0.025f;
        public float labelGapMeters = 0.03f;
    }

    /// <summary>
    /// 表演者控制海平面的四個圈圈（只有表演者看得到、跟著表演者頭部，像波形圓環）：
    /// 手停在上方左右任一個圈裡 → 海持續上升；停在下方左右任一個 → 持續下降；手移開 → 停。
    /// 這裡只送 /sea/move（+1/-1/0），海平面高度由 Server 計算並廣播（Server 是唯一狀態來源）。
    /// </summary>
    public sealed class PerformerSeaCircles : MonoBehaviour
    {
        public const string ConfigFileName = "performer_sea_circles_config.json";
        private const int Segments = 48;

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;

        [Tooltip("表演者的 CenterEyeAnchor。")]
        [SerializeField] private Transform head;

        [SerializeField] private OVRHand leftHand;
        [SerializeField] private OVRHand rightHand;

        /// <summary>目前送出的方向：+1 上升、-1 下降、0 停止。</summary>
        public int Direction { get; private set; }

        private PerformerSeaCirclesConfig _config;
        private LineRenderer[] _rings;
        private Vector3[] _centers;
        private float _resendTimer;
        private TextMeshPro[] _labels;
        private TextMeshPro _levelLabel;
        private float _seaLevel;

        private void Start()
        {
            _config = ContentConfigLoader.Load<PerformerSeaCirclesConfig>(ConfigFileName);
            _centers = new[] { _config.upperLeft, _config.upperRight, _config.lowerLeft, _config.lowerRight };
            _rings = new LineRenderer[_centers.Length];
            var material = new Material(Shader.Find("Sprites/Default"));
            for (var i = 0; i < _rings.Length; i++)
            {
                var go = new GameObject($"SeaCircle{i}");
                go.transform.SetParent(transform, false);
                var ring = go.AddComponent<LineRenderer>();
                ring.useWorldSpace = true;
                ring.loop = true;
                ring.positionCount = Segments;
                ring.startWidth = ring.endWidth = _config.lineWidthMeters * PerformerUi.LineWidthScale;
                ring.sharedMaterial = material;
                ring.enabled = false;
                _rings[i] = ring;
            }

            networkClient.SeaStateReceived += OnSeaState;
        }

        private void OnDestroy()
        {
            if (networkClient != null)
            {
                networkClient.SeaStateReceived -= OnSeaState;
            }
        }

        private void OnSeaState(float level) => _seaLevel = level;

        // 文字掛在頭上（跟圈圈一樣跟著表演者轉頭）：上方圈圈的上面、下方圈圈的下面，中間顯示海平面
        private void CreateLabels()
        {
            _labels = new TextMeshPro[_centers.Length];
            for (var i = 0; i < _centers.Length; i++)
            {
                var isRaise = i < 2;
                var offset = (_config.radiusMeters + _config.labelGapMeters) * (isRaise ? 1f : -1f);
                var position = _centers[i] + new Vector3(0f, offset, 0f);
                _labels[i] = HudTextFactory.Create(head, isRaise ? _config.raiseLabel : _config.lowerLabel, position,
                    _config.labelHeightMeters, Color.white);
                HudTextFactory.SetAlpha(_labels[i], PerformerUi.Alpha);
            }

            var middle = (_config.upperLeft + _config.upperRight + _config.lowerLeft + _config.lowerRight) / 4f;
            _levelLabel = HudTextFactory.Create(head, string.Format(_config.levelLabelFormat, 0), middle,
                _config.labelHeightMeters, Color.white);
            HudTextFactory.SetAlpha(_levelLabel, PerformerUi.Alpha);
        }

        private void UpdateLabels(bool active)
        {
            if (_labels == null)
            {
                if (!active)
                {
                    return;
                }

                CreateLabels();
            }

            foreach (var label in _labels)
            {
                label.gameObject.SetActive(active);
            }

            _levelLabel.gameObject.SetActive(active);
            if (active)
            {
                _levelLabel.text = string.Format(_config.levelLabelFormat, Mathf.RoundToInt(_seaLevel * 100f));
            }
        }

        private void Update()
        {
            var active = networkClient.HasStarted && networkClient.LocalRole == Role.Performer && head != null &&
                cueClock.HasCue && Array.IndexOf(_config.visibleCues, cueClock.CurrentCue) >= 0;

            UpdateLabels(active);
            var direction = 0;
            for (var i = 0; i < _rings.Length; i++)
            {
                _rings[i].enabled = active;
                if (!active)
                {
                    continue;
                }

                var inside = IsHandIn(_centers[i]);
                var isRaise = i < 2;
                if (inside)
                {
                    direction += isRaise ? 1 : -1;
                }

                var color = PerformerUi.Apply(inside ? _config.activeColor : isRaise ? _config.raiseColor : _config.lowerColor);
                _rings[i].startColor = _rings[i].endColor = color;
                DrawRing(_rings[i], _centers[i]);
            }

            // 上下同時按（兩隻手各在上、下）就互相抵消 → 停
            SetDirection(active ? Math.Sign(direction) : 0);
        }

        private void SetDirection(int direction)
        {
            _resendTimer += Time.deltaTime;
            if (direction != Direction || (direction != 0 && _resendTimer >= _config.resendSeconds))
            {
                Direction = direction;
                _resendTimer = 0f;
                networkClient.SendSeaMove(direction);
            }
        }

        private bool IsHandIn(Vector3 localCenter)
        {
            foreach (var hand in new[] { leftHand, rightHand })
            {
                if (hand == null || !hand.IsTracked)
                {
                    continue;
                }

                var palm = HandJoints.Find(hand, OVRSkeleton.BoneId.XRHand_Palm);
                if (palm == null)
                {
                    continue;
                }

                var local = head.InverseTransformPoint(palm.position);
                if (Mathf.Abs(local.z - localCenter.z) <= _config.depthToleranceMeters &&
                    new Vector2(local.x - localCenter.x, local.y - localCenter.y).magnitude <= _config.radiusMeters)
                {
                    return true;
                }
            }

            return false;
        }

        private void DrawRing(LineRenderer ring, Vector3 localCenter)
        {
            for (var s = 0; s < Segments; s++)
            {
                var a = s * Mathf.PI * 2f / Segments;
                var local = localCenter + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * _config.radiusMeters;
                ring.SetPosition(s, head.TransformPoint(local));
            }
        }
    }
}
