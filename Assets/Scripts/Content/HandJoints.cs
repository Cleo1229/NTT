using UnityEngine;

namespace NTT.Content
{
    /// <summary>
    /// 從 Meta 手部骨架（OpenXR 手，OVRCustomSkeleton 的 CustomBones）取特定關節：手掌中心、拇指指尖、小指指尖…
    /// 手部 prefab 裡這些節點已經對應好，追蹤中時跟著真實的手動。
    /// </summary>
    public static class HandJoints
    {
        public static Transform Find(OVRHand hand, OVRSkeleton.BoneId bone)
        {
            if (hand == null)
            {
                return null;
            }

            var skeleton = hand.GetComponent<OVRCustomSkeleton>();
            var index = (int)bone;
            return skeleton != null && index >= 0 && index < skeleton.CustomBones.Count ? skeleton.CustomBones[index] : null;
        }
    }
}
