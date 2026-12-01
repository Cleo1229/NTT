using NTT.Calibration;
using NTT.Network;
using UnityEngine;

namespace NTT.Pose
{
    /// <summary>
    /// 對應 docs/04 第二節第 3 小節（PoseSender）：定頻送出本機頭、左右手姿態（錨點座標系）。
    /// 校準完成前（<see cref="CalibrationService.IsCalibrated"/> 為 false）不送——這時候
    /// AnchorTransform 還不存在,算出來的錨點座標沒有意義,送出去對方只會看到亂跳的 avatar。
    /// </summary>
    public sealed class PoseSender : MonoBehaviour
    {
        [Tooltip("姿態要送給誰、用哪個角色,從這裡的 LocalRole/HasStarted 取得。")]
        [SerializeField] private NetworkClient networkClient;

        [Tooltip("提供本機 ↔ 錨點座標轉換,以及校準是否已完成。")]
        [SerializeField] private CalibrationService calibrationService;

        [Tooltip("頭的姿態來源,通常是 OVRCameraRig 的 CenterEyeAnchor。")]
        [SerializeField] private Transform head;

        [Tooltip("左手的姿態來源,用 OVRCameraRig 的 LeftHandAnchorDetached（純手勢模式下比 LeftHandAnchor 準,CalibrationService 的手動校準也是用這個）。")]
        [SerializeField] private Transform leftHandAnchor;

        [Tooltip("右手的姿態來源,用 OVRCameraRig 的 RightHandAnchorDetached（純手勢模式下比 RightHandAnchor 準,CalibrationService 的手動校準也是用這個）。")]
        [SerializeField] private Transform rightHandAnchor;

        [Tooltip("左手是否在追蹤中的判定來源。")]
        [SerializeField] private OVRHand leftHand;

        [Tooltip("右手是否在追蹤中的判定來源。")]
        [SerializeField] private OVRHand rightHand;

        [Tooltip("送出頻率（Hz）,對應 docs/02 的 /pose 30Hz。")]
        [SerializeField] private float sendRateHz = 30f;

        private float _sendInterval;
        private float _timeSinceLastSend;

        private void Awake()
        {
            _sendInterval = sendRateHz > 0f ? 1f / sendRateHz : 0f;
        }

        private void Update()
        {
            if (!networkClient.HasStarted || !calibrationService.IsCalibrated)
            {
                return;
            }

            _timeSinceLastSend += Time.unscaledDeltaTime;
            if (_timeSinceLastSend < _sendInterval)
            {
                return;
            }

            _timeSinceLastSend = 0f;
            SendPose();
        }

        private void SendPose()
        {
            var pose = new PoseData(
                networkClient.LocalRole,
                calibrationService.WorldToAnchorSpace(head.position),
                calibrationService.WorldToAnchorRotation(head.rotation),
                calibrationService.WorldToAnchorSpace(leftHandAnchor.position),
                calibrationService.WorldToAnchorRotation(leftHandAnchor.rotation),
                leftHand != null && leftHand.IsTracked,
                calibrationService.WorldToAnchorSpace(rightHandAnchor.position),
                calibrationService.WorldToAnchorRotation(rightHandAnchor.rotation),
                rightHand != null && rightHand.IsTracked);

            networkClient.SendPose(pose);
        }
    }
}
