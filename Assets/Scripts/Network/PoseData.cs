using UnityEngine;

namespace NTT.Network
{
    /// <summary>對應 docs/02_通訊協定.md 的 /remote/pose。</summary>
    public readonly struct PoseData
    {
        public readonly Role Role;
        public readonly Vector3 HeadPosition;
        public readonly Quaternion HeadRotation;
        public readonly Vector3 LeftHandPosition;
        public readonly Quaternion LeftHandRotation;
        public readonly bool LeftHandTracked;
        public readonly Vector3 RightHandPosition;
        public readonly Quaternion RightHandRotation;
        public readonly bool RightHandTracked;

        public PoseData(
            Role role,
            Vector3 headPosition, Quaternion headRotation,
            Vector3 leftHandPosition, Quaternion leftHandRotation, bool leftHandTracked,
            Vector3 rightHandPosition, Quaternion rightHandRotation, bool rightHandTracked)
        {
            Role = role;
            HeadPosition = headPosition;
            HeadRotation = headRotation;
            LeftHandPosition = leftHandPosition;
            LeftHandRotation = leftHandRotation;
            LeftHandTracked = leftHandTracked;
            RightHandPosition = rightHandPosition;
            RightHandRotation = rightHandRotation;
            RightHandTracked = rightHandTracked;
        }
    }
}
