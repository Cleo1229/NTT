using System;
using System.Collections.Generic;
using System.IO;
using NTT.Calibration;
using NTT.Network;
using UnityEngine;

namespace NTT.Body
{
    [Serializable]
    public class MocopiLowerBodyConfig
    {
        // mocopi bone id → avatar 骨頭名稱（名稱結尾比對，Mixamo 的 "mixamorig1:LeftUpLeg" 也對得上）。
        // mocopi id 照 Sony 官方骨架（server/app/mocopi_native.py 的 BONE_ID）；Server 目前只轉發下半身。
        public BoneMap[] bones =
        {
            new() { mocopiId = 19, boneName = "LeftUpLeg" },
            new() { mocopiId = 20, boneName = "LeftLeg" },
            new() { mocopiId = 21, boneName = "LeftFoot" },
            new() { mocopiId = 22, boneName = "LeftToeBase" },
            new() { mocopiId = 23, boneName = "RightUpLeg" },
            new() { mocopiId = 24, boneName = "RightLeg" },
            new() { mocopiId = 25, boneName = "RightFoot" },
            new() { mocopiId = 26, boneName = "RightToeBase" },
        };

        // 超過這麼久沒收到 mocopi 就不套用（腿退回 Body Tracking 推算的姿勢）
        public float staleTimeoutSeconds = 0.5f;

        // 旋轉平滑（每秒往最新值靠多少比例；0 = 不平滑直接套）
        public float smoothing = 20f;
    }

    [Serializable]
    public class BoneMap
    {
        public int mocopiId;
        public string boneName;
    }

    /// <summary>
    /// 表演者 avatar 的下半身用 mocopi（doc/01 第五節：mocopi 下半身 + 頭盔上半身）。
    /// 體驗者頭盔：套在「對方的身體」（表演者）；表演者頭盔：套在「自己的身體」（CUE4→5 起雙方分身都會顯示）。
    /// Body Tracking（Movement SDK）先把整個 avatar 姿勢套好，這支在之後（LateUpdate、晚執行）
    /// 把腿的骨頭旋轉換成 /mocopi/tracker 的值。
    ///
    /// /mocopi/tracker 的旋轉是錨點座標系的全域旋轉，而且 mocopi 靜止姿勢（T-pose、面向前方）＝單位旋轉
    /// （Server 的 compute_global_pose 已經處理好），所以這裡只要：
    /// 骨頭世界旋轉 = 錨點→世界(mocopi 旋轉) × 該骨頭在 avatar T-pose 時相對根節點的旋轉。
    /// T-pose 旋轉在 avatar 剛建立、還沒套任何姿勢時記下來。
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class MocopiLowerBody : MonoBehaviour
    {
        private const string ConfigFileName = "mocopi_lower_body_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CalibrationService calibrationService;
        [SerializeField] private BodyTrackingSync bodySync;

        /// <summary>最近有沒有收到 mocopi（給面板/除錯用）。</summary>
        public bool HasMocopi => Time.time - _lastReceiveTime < _config.staleTimeoutSeconds;

        private MocopiLowerBodyConfig _config;
        private GameObject _avatar;
        private readonly Dictionary<int, Transform> _bones = new();
        private readonly Dictionary<int, Quaternion> _bindRelativeToRoot = new();
        private readonly Dictionary<int, Quaternion> _latestAnchorRotation = new();
        private readonly Dictionary<int, Quaternion> _smoothedWorldRotation = new();
        private float _lastReceiveTime = float.NegativeInfinity;

        private void Awake()
        {
            _config = LoadConfig();
        }

        private void OnEnable() => networkClient.MocopiTrackerReceived += OnTracker;

        private void OnDisable() => networkClient.MocopiTrackerReceived -= OnTracker;

        private void OnTracker(int index, Vector3 position, Quaternion rotation)
        {
            _latestAnchorRotation[index] = rotation;
            _lastReceiveTime = Time.time;
        }

        private void LateUpdate()
        {
            if (!networkClient.HasStarted || bodySync == null)
            {
                return;
            }

            // 表演者的身體：體驗者頭盔上是「對方」，表演者頭盔上是「自己」
            var performerBody = networkClient.LocalRole == Role.Experiencer ? bodySync.RemoteCharacter : bodySync.LocalCharacter;
            if (_avatar == null)
            {
                if (performerBody == null)
                {
                    return;
                }

                CaptureBindPose(performerBody);
            }

            if (!HasMocopi || calibrationService == null || !calibrationService.IsCalibrated)
            {
                _smoothedWorldRotation.Clear();
                return;
            }

            var t = _config.smoothing > 0f ? 1f - Mathf.Exp(-_config.smoothing * Time.deltaTime) : 1f;
            foreach (var pair in _bones)
            {
                if (!_latestAnchorRotation.TryGetValue(pair.Key, out var anchorRotation))
                {
                    continue;
                }

                var target = calibrationService.AnchorToWorldRotation(anchorRotation) * _bindRelativeToRoot[pair.Key];
                var smoothed = _smoothedWorldRotation.TryGetValue(pair.Key, out var previous)
                    ? Quaternion.Slerp(previous, target, t)
                    : target;
                _smoothedWorldRotation[pair.Key] = smoothed;
                pair.Value.rotation = smoothed;
            }
        }

        private void CaptureBindPose(GameObject avatar)
        {
            _avatar = avatar;
            foreach (var map in _config.bones)
            {
                if (bodySync.TryGetBindRotation(avatar, map.boneName, out var bone, out var rotation))
                {
                    _bones[map.mocopiId] = bone;
                    _bindRelativeToRoot[map.mocopiId] = rotation;
                }
                else
                {
                    Debug.LogWarning($"{nameof(MocopiLowerBody)}：avatar 上找不到骨頭 {map.boneName}（mocopi {map.mocopiId}）。", this);
                }
            }
        }

        private static MocopiLowerBodyConfig LoadConfig()
        {
            var path = Path.Combine(Application.persistentDataPath, ConfigFileName);
            try
            {
                if (File.Exists(path))
                {
                    var config = JsonUtility.FromJson<MocopiLowerBodyConfig>(File.ReadAllText(path));
                    if (config != null)
                    {
                        return config;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"讀取 mocopi 下半身設定檔失敗（{path}），改用預設值：{e.Message}");
            }

            var defaults = new MocopiLowerBodyConfig();
            try
            {
                File.WriteAllText(path, JsonUtility.ToJson(defaults, true));
            }
            catch (Exception e)
            {
                Debug.LogError($"寫入 mocopi 下半身設定檔失敗（{path}）：{e.Message}");
            }

            return defaults;
        }
    }
}
