using System;
using System.Collections.Generic;
using System.IO;
using NTT.Calibration;
using NTT.Network;
using UnityEngine;

namespace NTT.Body
{
    [Serializable]
    public class BodyTrackingConfig
    {
        // 對方身體的內插延遲（秒）：SDK 預設約 0.083 秒送一包，至少要兩包的時間才夾得住
        public float interpolationDelaySeconds = 0.2f;

        // 時鐘差平滑（每收到一包往新樣本靠多少）與「差太多就直接重設」的門檻
        public float clockSmoothing = 0.05f;
        public float clockResetThresholdSeconds = 1f;

        // 超過這麼久沒收到對方身體資料，就視為沒有（avatar 改用退回方案）
        public float remoteBodyTimeoutSeconds = 1f;

        // 自己的身體要不要在本機顯示（體驗者 CUE4→5 起才顯示，之後由內容層控制；預設先不顯示）
        public bool showLocalBody = false;
    }

    /// <summary>
    /// 對應 doc/04 第二節第 7 小節（Body Tracking，兩種角色都有）：角色決定後建立兩個網路角色——
    /// 自己的身體（Host，跑 Body Tracking、送 /body）與對方的身體（Client，收 /remote/body 還原）。
    /// 兩個角色的 prefab 分別指定（體驗者 avatar 模型還沒有，目前兩個都先用表演者的 Mixamo 模型）。
    /// </summary>
    public sealed class BodyTrackingSync : MonoBehaviour
    {
        private const string ConfigFileName = "body_tracking_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CalibrationService calibrationService;
        [SerializeField] private OVRCameraRig cameraRig;

        [Tooltip("表演者的網路角色 prefab（Movement SDK NetworkCharacterRetargeter + Handler + OscBodyCharacterBehaviour）。")]
        [SerializeField] private GameObject performerCharacterPrefab;

        // PLACEHOLDER: 體驗者 avatar 模型（素材還沒有，先指定跟表演者同一個）
        [Tooltip("體驗者的網路角色 prefab，同上。")]
        [SerializeField] private GameObject experiencerCharacterPrefab;

        /// <summary>對方的身體（Client）根物件；角色決定前是 null。</summary>
        public GameObject RemoteCharacter { get; private set; }

        /// <summary>自己的身體（Host）根物件；角色決定前是 null。</summary>
        public GameObject LocalCharacter { get; private set; }

        /// <summary>最近有沒有收到對方的身體資料（沒有的話 avatar 停在 T-pose）。</summary>
        public bool HasRemoteBody => _remoteBehaviour != null &&
            Time.time - _remoteBehaviour.LastReceiveTime < _config.remoteBodyTimeoutSeconds;

        /// <summary>距離上次收到對方身體資料幾秒（診斷用；沒收過是無限大）。</summary>
        public float RemoteBodyAge => _remoteBehaviour != null ? Time.time - _remoteBehaviour.LastReceiveTime : float.PositiveInfinity;

        private BodyTrackingConfig _config;
        // 每個角色建立當下（還沒套任何姿勢、T-pose）各骨頭相對根節點的旋轉，給 mocopi 下半身換算用
        private readonly Dictionary<GameObject, Dictionary<string, Quaternion>> _bindRotations = new();

        /// <summary>取某個角色在 T-pose 時、某根骨頭（名稱結尾比對）相對角色根節點的旋轉。</summary>
        public bool TryGetBindRotation(GameObject character, string boneNameSuffix, out Transform bone, out Quaternion rotation)
        {
            bone = null;
            rotation = Quaternion.identity;
            if (character == null || !_bindRotations.TryGetValue(character, out var map))
            {
                return false;
            }

            foreach (var t in character.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.EndsWith(boneNameSuffix, StringComparison.Ordinal) && map.TryGetValue(t.name, out rotation))
                {
                    bone = t;
                    return true;
                }
            }

            return false;
        }
        private OscBodyCharacterBehaviour _remoteBehaviour;
        private bool _created;

        private void Awake()
        {
            _config = LoadConfig();
        }

        private void Update()
        {
            if (_created || !networkClient.HasStarted)
            {
                return;
            }

            _created = true;
            var local = networkClient.LocalRole;
            var localPrefab = local == Role.Performer ? performerCharacterPrefab : experiencerCharacterPrefab;
            var remotePrefab = local == Role.Performer ? experiencerCharacterPrefab : performerCharacterPrefab;

            // 自己的身體掛在世界原點（不能掛 TrackingSpace）：Movement SDK 算姿勢時已經套用了 OVRCameraRig.trackingSpace
            // （SkeletonUtilities.GetTrackingSpaceTransform），再掛在它底下會套兩次。TrackingSpace 平常是原點看不出來，
            // 但頭盔掃過房間時 MRUK 世界鎖定會移動它（2026-11-15 新表演者頭盔：偏 0.7m、轉 279°，分身離本人 0.6–1.4m）。
            // 送出的追蹤原點（OscBodyCharacterBehaviour 取父物件）也就是世界原點
            var localRoot = new GameObject("LocalBodyRoot").transform;
            localRoot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            LocalCharacter = Create(localPrefab, localRoot, true, "LocalBody", out _);
            if (!_config.showLocalBody)
            {
                foreach (var r in LocalCharacter.GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = false;
                }
            }

            RemoteCharacter = Create(remotePrefab, transform, false, "RemoteBody", out _remoteBehaviour);
        }

        private GameObject Create(GameObject prefab, Transform parent, bool isHost, string objectName,
            out OscBodyCharacterBehaviour behaviour)
        {
            // 先在停用的容器裡生成，設好擁有權/參數再啟用，元件的 Start 才會看到正確設定
            var holder = new GameObject(objectName + "Holder");
            holder.SetActive(false);
            var instance = Instantiate(prefab, holder.transform, false);
            instance.name = objectName;

            // 還沒啟用（Body Tracking 還沒套姿勢）＝ prefab 的 T-pose，這時記下各骨頭相對根節點的旋轉
            var rootInverse = Quaternion.Inverse(instance.transform.rotation);
            var map = new Dictionary<string, Quaternion>();
            foreach (var t in instance.GetComponentsInChildren<Transform>(true))
            {
                map[t.name] = rootInverse * t.rotation;
            }

            _bindRotations[instance] = map;
            behaviour = instance.GetComponent<OscBodyCharacterBehaviour>();
            behaviour.Initialize(networkClient, calibrationService, _config, isHost);
            instance.transform.SetParent(parent, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            Destroy(holder);
            return instance;
        }

        private static BodyTrackingConfig LoadConfig()
        {
            var path = Path.Combine(Application.persistentDataPath, ConfigFileName);
            try
            {
                if (File.Exists(path))
                {
                    var config = JsonUtility.FromJson<BodyTrackingConfig>(File.ReadAllText(path));
                    if (config != null)
                    {
                        return config;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"讀取 Body Tracking 設定檔失敗（{path}），改用預設值：{e.Message}");
            }

            var defaults = new BodyTrackingConfig();
            try
            {
                File.WriteAllText(path, JsonUtility.ToJson(defaults, true));
            }
            catch (Exception e)
            {
                Debug.LogError($"寫入 Body Tracking 設定檔失敗（{path}）：{e.Message}");
            }

            return defaults;
        }
    }
}
