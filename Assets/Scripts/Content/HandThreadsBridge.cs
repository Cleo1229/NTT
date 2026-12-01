using System;
using NTT.Network;
using NTT.Objects;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class HandThreadsBridgeConfig
    {
        // Editor 裡沒有真的手時，改用美術 HandThreadSystem 自帶的模擬手（場景裡可拖動、會自動開合）預覽絲線
        public bool editorSimulateWhenNoHands = true;

        // 蜘蛛絲外觀（使用者指示：很多細絲聚成一束，兩端在手指散開）；false = 美術原本的五條線
        public bool silk = true;
        public SilkSettings silkSettings = new();

        // 沿著絲流動的光點（使用者指示：有開合判定的時候出現，手越開越多）：
        // 正在用雙手控制某個物件時出現，另外在這些 CUE（CUE0、CUE7 合掌推進劇情）兩手之間也出現
        public bool motesWhenControlling = true;
        public int[] moteCues = { 0, 7 };
        public SilkMoteSettings moteSettings = new();
    }

    /// <summary>
    /// 美術的手指絲線（HandThreadSystem prefab：HandJoints / HandOpenness / HandThreads）接到專案：
    /// - 手的資料：美術版讀 Unity XR Hands 子系統，但專案的 OpenXR 沒開 Hand Tracking feature（手部追蹤走 Meta OVRHand），
    ///   真機上讀不到 → 這裡每幀把 OVRHand 骨架的手掌與 5 個指尖餵給美術的 HandJoints（useExternalSource）。
    /// - 吸附的物件：不讓絲線自己找最近的，改成 <see cref="ObjectSounds.ControlledObjectId"/>（正在被雙手控制音量的物件），
    ///   看到的跟聽到的一致；物件的膨脹（DeformableObject 的位移強度）由美術的 ModulatableShaderDriver 跟手的開合度連動。
    /// - 什麼時候顯示、CUE8 溶解：由 <see cref="ExperiencerHandsLink"/> 決定（取代原本的珠子連線）。
    /// 只在體驗者頭盔有：表演者頭盔只收得到體驗者的頭與雙手（/pose），沒有指尖。
    /// </summary>
    public sealed class HandThreadsBridge : MonoBehaviour
    {
        public const string ConfigFileName = "hand_threads_bridge_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private ObjectSounds objectSounds;
        [SerializeField] private SoundObjectsController objects;

        [Tooltip("美術 HandThreadSystem prefab 上的元件。")]
        [SerializeField] private global::HandJoints joints;
        [SerializeField] private HandThreads threads;
        [SerializeField] private SilkMotes motes;

        [SerializeField] private OVRHand leftHand;
        [SerializeField] private OVRHand rightHand;

        /// <summary>要不要顯示絲線（ExperiencerHandsLink 每幀設定）。</summary>
        public bool Visible { get; set; }

        /// <summary>絲線的溶解程度 0–1（1 = 完整）。</summary>
        public float Reveal { get; set; } = 1f;

        private static readonly OVRSkeleton.BoneId[] TipBones =
        {
            OVRSkeleton.BoneId.XRHand_ThumbTip, OVRSkeleton.BoneId.XRHand_IndexTip, OVRSkeleton.BoneId.XRHand_MiddleTip,
            OVRSkeleton.BoneId.XRHand_RingTip, OVRSkeleton.BoneId.XRHand_LittleTip,
        };

        private HandThreadsBridgeConfig _config;
        private readonly Vector3[] _tips = new Vector3[5];
        private readonly Transform[][] _bones = new Transform[2][];

        private void Start()
        {
            _config = ContentConfigLoader.Load<HandThreadsBridgeConfig>(ConfigFileName);
            threads.useExternalTarget = true;
            threads.silk = _config.silk;
            threads.silkSettings = _config.silkSettings ?? new SilkSettings();
            threads.RebuildSilk();
            if (motes != null)
            {
                motes.settings = _config.moteSettings ?? new SilkMoteSettings();
            }
        }

        private void Update()
        {
            var isExperiencer = networkClient.HasStarted && networkClient.LocalRole == Role.Experiencer;
            var anyReal = IsTracked(leftHand) || IsTracked(rightHand);

            // Editor 沒有手：交回美術的模擬手（HandJoints 自己判斷），方便預覽
            joints.useExternalSource = !(Application.isEditor && _config.editorSimulateWhenNoHands && !anyReal);
            if (joints.useExternalSource)
            {
                Feed(global::HandJoints.Left, leftHand, isExperiencer);
                Feed(global::HandJoints.Right, rightHand, isExperiencer);
            }

            threads.showThreads = isExperiencer && Visible;
            threads.fade = Mathf.Clamp01(Reveal);
            threads.externalTarget = isExperiencer && objectSounds.ControlledObjectId >= 0
                ? objects.GetModulatable(objectSounds.ControlledObjectId)
                : null;

            if (motes != null)
            {
                var controlling = _config.motesWhenControlling && threads.CurrentObject != null;
                var inCue = cueClock != null && cueClock.HasCue && Array.IndexOf(_config.moteCues, cueClock.CurrentCue) >= 0;
                motes.Active = threads.showThreads && (controlling || inCue);
                // 強度 = 雙手控制的音量（跟聽到的一致）
                motes.Intensity = objectSounds.HandsVolume;
            }
        }

        private void Feed(int index, OVRHand hand, bool isExperiencer)
        {
            var bones = _bones[index] ??= FindBones(hand);
            var tracked = isExperiencer && IsTracked(hand) && bones != null;
            if (tracked)
            {
                for (var f = 0; f < 5; f++)
                {
                    _tips[f] = bones[f + 1].position;
                }
            }

            joints.SetExternalHand(index, tracked, tracked ? bones[0].position : Vector3.zero, _tips);
        }

        // [0] = 手掌中心，[1..5] = 拇指到小指指尖；骨架還沒建好時回傳 null，下一幀再找
        private static Transform[] FindBones(OVRHand hand)
        {
            var result = new Transform[6];
            result[0] = HandJoints_Find(hand, OVRSkeleton.BoneId.XRHand_Palm);
            for (var f = 0; f < 5; f++)
            {
                result[f + 1] = HandJoints_Find(hand, TipBones[f]);
            }

            return Array.TrueForAll(result, t => t != null) ? result : null;
        }

        // 專案的 NTT.Content.HandJoints（骨架查詢）跟美術的全域 HandJoints 同名，這裡明確指定
        private static Transform HandJoints_Find(OVRHand hand, OVRSkeleton.BoneId bone) => NTT.Content.HandJoints.Find(hand, bone);

        private static bool IsTracked(OVRHand hand) => hand != null && hand.IsTracked;
    }
}
