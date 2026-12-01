using System;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class Cue0GuideAnimationConfig
    {
        // 在這些 CUE 顯示（使用者指示 2026-11-21：S0 引導動畫，教體驗者雙手開合）
        public int[] cues = { 0 };
        public string[] roles = { "experiencer" };

        // 擺在頭前方多遠、比眼睛低多少（公尺）；跟著頭轉（只跟水平方向），平滑跟隨所以一直在視線前面、不會消失
        public float distanceMeters = 0.55f;
        public float heightOffsetMeters = -0.1f;
        public float followSmoothing = 3f; // 越大跟得越緊

        // 美術模型原始大小約 0.25 × 0.45 × 0.4m（雙手），整體縮放倍率；模型中心（原始座標，公尺）移到擺放點
        // （骨架內部有 100 倍縮放，執行時量包圍盒不準，所以用固定值）
        public float modelScale = 0.5f;
        public Vector3 modelCenter = new(0f, 0.43f, 0.2f);

        // 循環播放：美術動畫本身不循環，這裡用本機時間重複；速度倍率
        public float animationSpeed = 1f;

        // slime 材質的「重組成球形」程度：0 = 保留手的形狀（slime shader 預設會把頂點重組成球，套在手上會變成一團）
        public float slimeShapeAmount = 0f;

        // 出現／消失的縮放過渡秒數
        public float fadeSeconds = 0.5f;
    }

    /// <summary>
    /// CUE0 引導動畫（美術 S0_hands 1.prefab，手開合示範）：體驗者頭盔、CUE0 期間，擺在頭前方並平滑跟著頭轉、循環播放。
    /// 材質換成 slime 的半透明材質（美術包沒有附材質，使用者指示用 slime 的）。離開 CUE0 縮小消失。
    /// </summary>
    public sealed class Cue0GuideAnimation : MonoBehaviour
    {
        public const string ConfigFileName = "cue0_guide_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;

        [Tooltip("CenterEyeAnchor（擺在頭前方用）。")]
        [SerializeField] private Transform head;

        [Tooltip("美術引導動畫 prefab（S0_hands 1.prefab）。")]
        [SerializeField] private GameObject guidePrefab;

        [Tooltip("套在動畫模型上的材質（Content/Materials/Slime.mat）。空著 = 用 prefab 原本的。")]
        [SerializeField] private Material material;

        private Cue0GuideAnimationConfig _config;
        private ShowStartUiGate _gate; // 演出開始（CUE0 時間開始走）後才出現，校準階段不顯示
        private Transform _root;
        private Animator[] _animators = Array.Empty<Animator>();
        private int[] _stateHashes = Array.Empty<int>();
        private float[] _lengths = Array.Empty<float>();
        private float _baseScale = 1f;
        private float _reveal;
        private float _time;
        private bool _placed;

        private void Start()
        {
            _config = ContentConfigLoader.Load<Cue0GuideAnimationConfig>(ConfigFileName);
            _gate = FindFirstObjectByType<ShowStartUiGate>();
            if (guidePrefab == null)
            {
                Debug.LogWarning("[Cue0GuideAnimation] 沒有指定引導動畫 prefab");
                return;
            }

            _root = new GameObject("Cue0Guide").transform;
            _root.SetParent(transform, false);
            var model = Instantiate(guidePrefab, _root, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (material != null)
            {
                // 自己複製一份，不動到 HandSlime 共用的 Slime.mat
                var mat = new Material(material) { name = material.name + " (Cue0Guide)" };
                if (mat.HasProperty("_ShapeAmount"))
                {
                    mat.SetFloat("_ShapeAmount", _config.slimeShapeAmount);
                }

                foreach (var r in renderers)
                {
                    var mats = r.sharedMaterials;
                    for (var i = 0; i < mats.Length; i++)
                    {
                        mats[i] = mat;
                    }

                    r.sharedMaterials = mats;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
            }

            foreach (var r in renderers)
            {
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true; // 動畫手部移動超出原本包圍盒時不要被剔除
                }
            }

            _baseScale = _config.modelScale;
            model.transform.localPosition = -_config.modelCenter;

            _animators = model.GetComponentsInChildren<Animator>(true);
            _stateHashes = new int[_animators.Length];
            _lengths = new float[_animators.Length];
            for (var i = 0; i < _animators.Length; i++)
            {
                var a = _animators[i];
                a.speed = 0f;
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var clips = a.runtimeAnimatorController != null ? a.runtimeAnimatorController.animationClips : null;
                if (clips != null && clips.Length > 0)
                {
                    _lengths[i] = clips[0].length;
                    var hash = Animator.StringToHash(clips[0].name);
                    _stateHashes[i] = a.HasState(0, hash) ? hash : Animator.StringToHash("Scene");
                }
            }

            _root.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_root == null || _config == null)
            {
                return;
            }

            var role = networkClient.LocalRole.ToWireString();
            var show = networkClient.HasStarted && cueClock.HasCue && (_gate == null || _gate.ShowStarted) &&
                Array.IndexOf(_config.cues, cueClock.CurrentCue) >= 0 &&
                Array.IndexOf(_config.roles, role) >= 0;

            _reveal = Mathf.MoveTowards(_reveal, show ? 1f : 0f, Time.deltaTime / Mathf.Max(_config.fadeSeconds, 0.01f));
            var visible = _reveal > 0.001f;
            if (_root.gameObject.activeSelf != visible)
            {
                _root.gameObject.SetActive(visible);
            }

            if (!visible)
            {
                _placed = false;
                _time = 0f;
                return;
            }

            // 擺在頭前方（只看水平方向），平滑跟隨；第一次出現直接放到位
            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f)
            {
                fwd = Vector3.ProjectOnPlane(head.up, Vector3.up);
            }

            fwd.Normalize();
            var target = head.position + fwd * _config.distanceMeters + Vector3.up * _config.heightOffsetMeters;
            var targetRot = Quaternion.LookRotation(fwd, Vector3.up);
            if (!_placed)
            {
                _root.SetPositionAndRotation(target, targetRot);
                _placed = true;
            }
            else
            {
                var k = 1f - Mathf.Exp(-_config.followSmoothing * Time.deltaTime);
                _root.SetPositionAndRotation(Vector3.Lerp(_root.position, target, k), Quaternion.Slerp(_root.rotation, targetRot, k));
            }

            var s = _reveal * _reveal * (3f - 2f * _reveal);
            _root.localScale = Vector3.one * (_baseScale * s);

            // 循環播放
            _time += Time.deltaTime * _config.animationSpeed;
            for (var i = 0; i < _animators.Length; i++)
            {
                if (_lengths[i] <= 0f || _stateHashes[i] == 0)
                {
                    continue;
                }

                _animators[i].Play(_stateHashes[i], 0, Mathf.Repeat(_time, _lengths[i]) / _lengths[i]);
            }
        }
    }
}
