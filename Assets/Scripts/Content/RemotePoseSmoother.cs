using System;
using System.Collections.Generic;
using NTT.Calibration;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class RemotePoseSmootherConfig
    {
        // 往回看多久的姿態來內插（秒）。/remote/pose 是 30Hz（約 0.033 秒一包），Wi-Fi 上常一次來好幾包,
        // 延遲 2~3 包的時間才能每一幀都夾在兩包之間內插。越大越平滑、但對方動作看起來越慢。
        public float interpolationDelaySeconds = 0.1f;

        // 對方送 /pose 的間隔（doc/02：30Hz）。一次湧進好幾包時，用這個間隔把它們的時間戳攤開,
        // 不然好幾包擠在同一時間點，內插等於沒做。
        public float expectedSendIntervalSeconds = 1f / 30f;

        // 超過這麼久沒收到對方姿態就視為不在（跟系統 RemoteAvatar 的預設一樣）
        public float staleTimeoutSeconds = 2f;
    }

    /// <summary>
    /// 對方頭與雙手的平滑版本。系統的 RemoteAvatar 收到一包就直接設位置（30Hz、封包抖動，
    /// 在 72–90Hz 的畫面上會一格一格跳），這裡另外訂閱 /remote/pose，把收到的姿態放進緩衝，
    /// 延遲 <see cref="RemotePoseSmootherConfig.interpolationDelaySeconds"/> 後在相鄰兩包之間內插。
    /// 不改系統模組；內容層要對方位置（波形 avatar、雙人連線）一律讀這裡。
    /// </summary>
    public sealed class RemotePoseSmoother : MonoBehaviour
    {
        public const string ConfigFileName = "remote_pose_smoother_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CalibrationService calibrationService;

        public Transform Head { get; private set; }
        public Transform LeftHand { get; private set; }
        public Transform RightHand { get; private set; }

        /// <summary>有沒有對方的有效姿態（收過、而且沒有逾時）。</summary>
        public bool HasPose { get; private set; }

        /// <summary>對方最新一包的雙手是否在追蹤中（/pose 的追蹤旗標）。</summary>
        public bool LeftHandTracked { get; private set; }
        public bool RightHandTracked { get; private set; }

        private readonly struct Snapshot
        {
            public readonly float Time;
            public readonly Vector3 HeadPos, LeftPos, RightPos;
            public readonly Quaternion HeadRot, LeftRot, RightRot;

            public Snapshot(float time, Vector3 headPos, Quaternion headRot, Vector3 leftPos, Quaternion leftRot,
                Vector3 rightPos, Quaternion rightRot)
            {
                Time = time;
                HeadPos = headPos; HeadRot = headRot;
                LeftPos = leftPos; LeftRot = leftRot;
                RightPos = rightPos; RightRot = rightRot;
            }
        }

        private const int MaxSnapshots = 32;
        private readonly List<Snapshot> _snapshots = new();
        private RemotePoseSmootherConfig _config;

        private void Awake()
        {
            _config = ContentConfigLoader.Load<RemotePoseSmootherConfig>(ConfigFileName);
            Head = CreatePoint("Head");
            LeftHand = CreatePoint("LeftHand");
            RightHand = CreatePoint("RightHand");
        }

        private void OnEnable() => networkClient.RemotePoseReceived += OnRemotePose;

        private void OnDisable() => networkClient.RemotePoseReceived -= OnRemotePose;

        private void OnRemotePose(PoseData pose)
        {
            // 跟 RemoteAvatar 同樣的過濾：只要對方的、校準完成後才有意義
            if (pose.Role == networkClient.LocalRole || !calibrationService.IsCalibrated)
            {
                return;
            }

            // 時間戳：正常到達＝收到的時間；擠在一起到達＝往後攤開一個送出間隔（最多攤到延遲的一半，避免越積越遠）
            var now = Time.time;
            var stamp = now;
            if (_snapshots.Count > 0)
            {
                var spaced = _snapshots[^1].Time + _config.expectedSendIntervalSeconds;
                stamp = Mathf.Clamp(spaced, now, now + _config.interpolationDelaySeconds * 0.5f);
            }

            LeftHandTracked = pose.LeftHandTracked;
            RightHandTracked = pose.RightHandTracked;

            _snapshots.Add(new Snapshot(
                stamp,
                calibrationService.AnchorSpaceToWorld(pose.HeadPosition),
                calibrationService.AnchorToWorldRotation(pose.HeadRotation),
                calibrationService.AnchorSpaceToWorld(pose.LeftHandPosition),
                calibrationService.AnchorToWorldRotation(pose.LeftHandRotation),
                calibrationService.AnchorSpaceToWorld(pose.RightHandPosition),
                calibrationService.AnchorToWorldRotation(pose.RightHandRotation)));

            if (_snapshots.Count > MaxSnapshots)
            {
                _snapshots.RemoveAt(0);
            }
        }

        private void Update()
        {
            if (_snapshots.Count == 0 || Time.time - _snapshots[^1].Time > _config.staleTimeoutSeconds)
            {
                HasPose = false;
                return;
            }

            HasPose = true;
            var renderTime = Time.time - _config.interpolationDelaySeconds;

            // 找夾住 renderTime 的兩包；比最舊的還早就用最舊的，比最新的還晚（封包延遲）就停在最新的，不外插。
            var from = _snapshots[0];
            var to = _snapshots[^1];
            for (var i = 0; i < _snapshots.Count - 1; i++)
            {
                if (_snapshots[i + 1].Time >= renderTime)
                {
                    from = _snapshots[i];
                    to = _snapshots[i + 1];
                    break;
                }
            }

            var span = to.Time - from.Time;
            var t = span > 1e-5f ? Mathf.Clamp01((renderTime - from.Time) / span) : 1f;

            Head.SetPositionAndRotation(Vector3.Lerp(from.HeadPos, to.HeadPos, t), Quaternion.Slerp(from.HeadRot, to.HeadRot, t));
            LeftHand.SetPositionAndRotation(Vector3.Lerp(from.LeftPos, to.LeftPos, t), Quaternion.Slerp(from.LeftRot, to.LeftRot, t));
            RightHand.SetPositionAndRotation(Vector3.Lerp(from.RightPos, to.RightPos, t), Quaternion.Slerp(from.RightRot, to.RightRot, t));

            // 已經用不到的舊包丟掉（保留 from 當下一幀的起點）
            while (_snapshots.Count > 2 && _snapshots[1].Time < renderTime)
            {
                _snapshots.RemoveAt(0);
            }
        }

        private Transform CreatePoint(string pointName)
        {
            var go = new GameObject(pointName);
            go.transform.SetParent(transform, false);
            return go.transform;
        }
    }
}
