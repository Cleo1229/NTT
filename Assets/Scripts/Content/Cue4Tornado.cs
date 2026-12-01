using System;
using NTT.Calibration;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class Cue4TornadoConfig
    {
        // 美術「紙風暴」（Assets/Paper Tornado/Prefabs/PF_BlackPaperTornado.prefab）只在這個 CUE 出現（使用者指示：CUE4 分身顯現）
        public int cue = 4;

        // 從 CUE 第幾秒開始播、整段動畫拉長成幾秒（使用者指示：拉長到 35 秒 = CUE4 總長）。
        // 動畫進度直接跟 CUE 已過時間對齊（中途跳段也對），不管美術原本的長度
        public float startSeconds = 0f;
        public float durationSeconds = 35f;

        // 播完之後要不要停在最後一格繼續顯示到 CUE 結束（false = 播完就藏）
        public bool holdLastFrame = true;

        // 中心點跟文字繭一樣（Cue2Content 的繭位置與方向）；找不到繭時用這個錨點座標
        public Vector3 fallbackAnchorPosition = Vector3.zero;
        public float yawOffsetDegrees = 0f;
        public float scale = 1f;

        // 動畫是骨架／形變時 SkinnedMeshRenderer 自己的包圍盒可能太小，從風暴裡面看出去會被剔除。
        // 用這個包圍盒（模型座標，公尺）蓋過去；大小 0 = 不改
        public Vector3 boundsCenter = new(0f, 3f, 0f);
        public Vector3 boundsSize = new(8f, 8f, 8f);
    }

    /// <summary>
    /// CUE4 分身顯現時，在繭的中心放美術的紙風暴（含動畫），兩種角色都看得到（表演者頭盔照規則半透明）。
    /// 動畫用 CUE 已過時間驅動：Animator 速度設 0，每幀把狀態跳到 (已過時間 - 開始) / 總長 的位置，
    /// 所以美術原本多長都會被拉成設定的秒數，兩台頭盔也一定同步。
    /// </summary>
    public sealed class Cue4Tornado : MonoBehaviour
    {
        public const string ConfigFileName = "cue4_tornado_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private CalibrationService calibrationService;

        [Tooltip("繭（取它的中心點與方向）。")]
        [SerializeField] private Cue2Content cocoonSource;

        [Tooltip("Assets/Paper Tornado/Prefabs/PF_BlackPaperTornado.prefab")]
        [SerializeField] private GameObject tornadoPrefab;

        /// <summary>動畫進度 0–1（給之後美術綁其他效果用）。</summary>
        public float Progress { get; private set; }

        private Cue4TornadoConfig _config;
        private GameObject _tornado;
        private Animator[] _animators = Array.Empty<Animator>();
        private int[] _stateHashes = Array.Empty<int>();

        private void Start()
        {
            _config = ContentConfigLoader.Load<Cue4TornadoConfig>(ConfigFileName);
            if (tornadoPrefab == null)
            {
                Debug.LogWarning("Cue4Tornado：沒有指定紙風暴 prefab。");
                return;
            }

            _tornado = Instantiate(tornadoPrefab, transform);
            _tornado.name = "PaperTornado";
            _animators = _tornado.GetComponentsInChildren<Animator>(true);
            _stateHashes = new int[_animators.Length];
            for (var i = 0; i < _animators.Length; i++)
            {
                var a = _animators[i];
                a.applyRootMotion = false;
                a.speed = 0f;
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var clips = a.runtimeAnimatorController != null ? a.runtimeAnimatorController.animationClips : null;
                _stateHashes[i] = clips != null && clips.Length > 0 ? Animator.StringToHash(clips[0].name) : 0;
            }

            if (_config.boundsSize != Vector3.zero)
            {
                foreach (var smr in _tornado.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var space = smr.rootBone != null ? smr.rootBone : smr.transform;
                    var root = _tornado.transform;
                    var center = space.InverseTransformPoint(root.TransformPoint(_config.boundsCenter));
                    var s = space.lossyScale;
                    smr.updateWhenOffscreen = false;
                    smr.localBounds = new Bounds(center, new Vector3(
                        _config.boundsSize.x / Mathf.Max(Mathf.Abs(s.x), 1e-5f),
                        _config.boundsSize.y / Mathf.Max(Mathf.Abs(s.y), 1e-5f),
                        _config.boundsSize.z / Mathf.Max(Mathf.Abs(s.z), 1e-5f)));
                }
            }

            _tornado.SetActive(false);
        }

        private void Update()
        {
            if (_tornado == null)
            {
                return;
            }

            var visible = false;
            if (networkClient.HasStarted && cueClock.HasCue && cueClock.CurrentCue == _config.cue)
            {
                var t = cueClock.Elapsed - _config.startSeconds;
                visible = t >= 0f && (_config.holdLastFrame || t <= _config.durationSeconds);
                Progress = cueClock.Progress(_config.startSeconds, _config.durationSeconds);
            }
            else
            {
                Progress = 0f;
            }

            if (_tornado.activeSelf != visible)
            {
                _tornado.SetActive(visible);
            }

            if (!visible)
            {
                return;
            }

            Place();
            for (var i = 0; i < _animators.Length; i++)
            {
                if (_stateHashes[i] != 0)
                {
                    // 停在最後一格用 0.9999（剛好 1 有些 Animator 會跳回開頭）
                    _animators[i].Play(_stateHashes[i], 0, Mathf.Min(Progress, 0.9999f));
                }
            }
        }

        private void Place()
        {
            Vector3 position;
            Quaternion rotation;
            var cocoon = cocoonSource != null ? cocoonSource.Cocoon : null;
            if (cocoon != null && cocoon.activeInHierarchy)
            {
                position = cocoon.transform.position;
                rotation = cocoon.transform.rotation;
            }
            else
            {
                position = calibrationService != null
                    ? calibrationService.AnchorSpaceToWorld(_config.fallbackAnchorPosition)
                    : _config.fallbackAnchorPosition;
                rotation = calibrationService != null ? calibrationService.AnchorToWorldRotation(Quaternion.identity) : Quaternion.identity;
            }

            _tornado.transform.SetPositionAndRotation(position, rotation * Quaternion.Euler(0f, _config.yawOffsetDegrees, 0f));
            _tornado.transform.localScale = Vector3.one * _config.scale;
        }
    }
}
