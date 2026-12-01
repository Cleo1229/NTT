using NTT.Calibration;
using NTT.Network;
using UnityEngine;

namespace NTT.Pose
{
    /// <summary>
    /// 對應 docs/04 第二節第 5 小節（RemoteAvatar）:顯示對方的頭與手,姿態來自 /remote/pose。
    /// 目前先用方塊佔位（docs/04 開發順序第 3 項:「先用方塊代替 avatar」）。
    ///
    /// <see cref="Head"/>/<see cref="LeftHand"/>/<see cref="RightHand"/> 這三個 Transform
    /// 公開出去,之後美術接 Mixamo 骨架時,把這三個點當 IK 目標（例如 VRIK 的 head/leftHand/
    /// rightHand target）去驅動全身動畫即可,不用改這支腳本的邏輯——邏輯只負責把網路收到的
    /// 姿態寫進這三個 Transform。下半身姿態（mocopi／Body Tracking,見 /body、/mocopi/tracker）、
    /// CUE 控制的顯現/溶解動畫都是之後模組 7 的範圍,這裡先不做。
    /// </summary>
    public sealed class RemoteAvatar : MonoBehaviour
    {
        [Tooltip("訂閱 RemotePoseReceived 的對象。")]
        [SerializeField] private NetworkClient networkClient;

        [Tooltip("把收到的錨點座標系姿態轉回本機世界座標的對象。")]
        [SerializeField] private CalibrationService calibrationService;

        [Tooltip("頭的佔位方塊邊長（公尺）。")]
        [SerializeField] private float headMarkerSize = 0.2f;

        [Tooltip("手的佔位方塊邊長（公尺）。")]
        [SerializeField] private float handMarkerSize = 0.08f;

        [Tooltip("頭的佔位方塊顏色。")]
        [SerializeField] private Color headColor = Color.white;

        [Tooltip("手在追蹤中的佔位方塊顏色。")]
        [SerializeField] private Color handTrackedColor = Color.cyan;

        [Tooltip("手不在追蹤中的佔位方塊顏色（仍顯示最後已知位置,變暗提示資料可能不準）。")]
        [SerializeField] private Color handUntrackedColor = new(0.3f, 0.3f, 0.3f);

        [Tooltip("超過幾秒沒收到對方姿態就整個隱藏（對方可能斷線/還沒校準完成）。")]
        [SerializeField] private float staleTimeoutSeconds = 2f;

        /// <summary>對方頭的世界座標 Transform,之後可當 Mixamo 骨架 IK 目標用。</summary>
        public Transform Head { get; private set; }

        /// <summary>對方左手的世界座標 Transform,之後可當 Mixamo 骨架 IK 目標用。</summary>
        public Transform LeftHand { get; private set; }

        /// <summary>對方右手的世界座標 Transform,之後可當 Mixamo 骨架 IK 目標用。</summary>
        public Transform RightHand { get; private set; }

        private Renderer _leftHandRenderer;
        private Renderer _rightHandRenderer;
        private float _lastPoseTime = float.NegativeInfinity;
        private bool _hasPose;

        private void Awake()
        {
            Head = CreateMarker("Head", headMarkerSize, headColor, out _);
            LeftHand = CreateMarker("LeftHand", handMarkerSize, handTrackedColor, out _leftHandRenderer);
            RightHand = CreateMarker("RightHand", handMarkerSize, handTrackedColor, out _rightHandRenderer);
            SetVisible(false);
        }

        private void OnEnable() => networkClient.RemotePoseReceived += OnRemotePose;

        private void OnDisable() => networkClient.RemotePoseReceived -= OnRemotePose;

        private void Update()
        {
            if (_hasPose && Time.unscaledTime - _lastPoseTime > staleTimeoutSeconds)
            {
                _hasPose = false;
                SetVisible(false);
            }
        }

        private void OnRemotePose(PoseData pose)
        {
            // 只顯示「對方」的姿態——自己送出去的 /pose 不會被 Server 轉發回自己
            // （見 docs/03),但保險起見角色一樣就不處理,避免萬一自己收到自己的回音。
            if (pose.Role == networkClient.LocalRole)
            {
                return;
            }

            // 校準還沒完成時 AnchorTransform 是 null,AnchorSpaceToWorld 會直接把錨點座標
            // 當世界座標用,位置會是錯的,所以這時候先不顯示。
            if (!calibrationService.IsCalibrated)
            {
                return;
            }

            _hasPose = true;
            _lastPoseTime = Time.unscaledTime;
            SetVisible(true);

            Head.SetPositionAndRotation(
                calibrationService.AnchorSpaceToWorld(pose.HeadPosition),
                calibrationService.AnchorToWorldRotation(pose.HeadRotation));

            LeftHand.SetPositionAndRotation(
                calibrationService.AnchorSpaceToWorld(pose.LeftHandPosition),
                calibrationService.AnchorToWorldRotation(pose.LeftHandRotation));

            RightHand.SetPositionAndRotation(
                calibrationService.AnchorSpaceToWorld(pose.RightHandPosition),
                calibrationService.AnchorToWorldRotation(pose.RightHandRotation));

            _leftHandRenderer.material.color = pose.LeftHandTracked ? handTrackedColor : handUntrackedColor;
            _rightHandRenderer.material.color = pose.RightHandTracked ? handTrackedColor : handUntrackedColor;
        }

        private void SetVisible(bool visible)
        {
            Head.gameObject.SetActive(visible);
            LeftHand.gameObject.SetActive(visible);
            RightHand.gameObject.SetActive(visible);
        }

        private Transform CreateMarker(string name, float size, Color color, out Renderer renderer)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * size;
            Destroy(go.GetComponent<Collider>());

            renderer = go.GetComponent<Renderer>();
            renderer.material = new Material(Shader.Find("Sprites/Default")) { color = color };

            return go.transform;
        }
    }
}
