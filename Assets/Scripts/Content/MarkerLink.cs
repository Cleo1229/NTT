using System;
using System.Collections.Generic;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class MarkerLinkConfig
    {
        // 兩端標記的直徑（公尺）
        public float markerDiameterMeters = 0.05f;

        // 連線用小球：音量 0 → 1 時直徑從 min 變到 max
        public float beadDiameterMinMeters = 0.008f;
        public float beadDiameterMaxMeters = 0.02f;

        // 連線上相鄰小球的間距（公尺）；最多幾顆（避免兩端拉很遠時生太多物件）
        public float beadSpacingMeters = 0.03f;
        public int maxBeads = 120;

        // 兩端距離小於這個值視為「重疊」，連線消失
        public float overlapHideDistanceMeters = 0.04f;

        // 音量小於這個值視為靜音，連線消失
        public float muteVolumeThreshold = 0.001f;

        // 發光 shader（Twinkle）的 _Brightness：音量 0 → 1 對應 min → max
        public float brightnessMin = 1f;
        public float brightnessMax = 5f;

        // Twinkle 本身的閃爍改成緩慢輕微（美術材質深度 2 會過衝、一直閃）；深度 0 = 完全不閃
        public float twinkleSpeed = 0.2f;
        public float twinkleDepth = 0.25f;
        public float twinkleMinBrightness = 1f;

        // 亮度變化的平滑（每秒往目標靠多少比例），手部追蹤的小抖動才不會讓亮度一直跳
        public float brightnessSmoothing = 8f;
    }

    /// <summary>
    /// doc/06 二之一第 1 點：通用「標記＋連線」元件。兩個端點（Transform）各一個標記，中間一條連線,
    /// 輸入一個音量 0–1 驅動連線的粗細與亮度；靜音或兩端重疊時連線消失。
    /// 體驗者左右手、體驗者↔表演者、手↔聲音物件三種配對都用這一個元件。
    ///
    /// 外觀：標記跟連線都用美術的 Ball 模型＋Twinkle 發光材質（連線是一串沿線排列的小 Ball）。
    /// 亮度用 MaterialPropertyBlock 改，不動材質檔本身。
    /// </summary>
    public sealed class MarkerLink : MonoBehaviour
    {
        public const string ConfigFileName = "marker_link_config.json";

        [Tooltip("標記與連線用的模型（Assets/ART/models/Ball.fbx）。")]
        [SerializeField] private GameObject ballModel;

        [Tooltip("發光材質（Assets/ART/Materials/Twinkle.mat），共用不複製。")]
        [SerializeField] private Material glowMaterial;

        [Tooltip("Twinkle shader 上控制亮度的屬性名稱。")]
        [SerializeField] private string brightnessProperty = "_Brightness";

        public Transform EndpointA { get; set; }
        public Transform EndpointB { get; set; }

        /// <summary>音量 0–1，由外部綁定 Server 換算好的值，這裡不自己算距離→音量。</summary>
        public float Volume { get; set; } = 1f;

        /// <summary>亮度另外指定（0–1）；null 時亮度跟著 <see cref="Volume"/>。
        /// 例如 SCENE1 手上的標記：音量跟雙手距離，亮度跟離表演者多近。</summary>
        public float? Brightness01 { get; set; }

        /// <summary>染色：往 <see cref="TintColor"/> 混多少（0 = 原本顏色）。例如控制物件音量時跟物件亮同一個顏色。</summary>
        public float TintWeight { get; set; }

        public Color TintColor { get; set; } = Color.white;

        /// <summary>A 端標記要不要顯示。</summary>
        public bool MarkerAVisible { get; set; } = true;

        /// <summary>B 端標記要不要顯示。</summary>
        public bool MarkerBVisible { get; set; } = true;

        /// <summary>兩端標記一起設定。</summary>
        public bool MarkersVisible
        {
            set
            {
                MarkerAVisible = value;
                MarkerBVisible = value;
            }
        }

        /// <summary>連線要不要顯示（顯示時仍受靜音/重疊條件影響）。</summary>
        public bool LinkVisible { get; set; } = true;

        /// <summary>
        /// 連線的溶解程度 0–1（1 = 完整，0 = 完全消失）。每顆珠子有自己的隨機門檻，
        /// 低於門檻的先縮小消失，看起來像連線一顆一顆碎開溶解。
        /// </summary>
        public float LinkReveal { get; set; } = 1f;

        /// <summary>兩端標記的溶解程度 0–1（1 = 完整，0 = 縮到消失）。</summary>
        public float MarkerReveal { get; set; } = 1f;

        // 每顆珠子在門檻附近花多少（reveal 範圍）縮到 0
        private const float BeadDissolveSoftness = 0.15f;

        private static MarkerLinkConfig _sharedConfig;
        private MarkerLinkConfig _config;
        private Ball _markerA;
        private Ball _markerB;
        private readonly List<Ball> _beads = new();
        private float _modelDiameter = 1f;
        private MaterialPropertyBlock _block;
        private int _brightnessId;
        private int _colorId;
        private Color _baseColor = Color.white;
        private float _smoothedBrightness = -1f;
        private static readonly int TwinkleSpeedId = Shader.PropertyToID("_TwinkleSpeed");
        private static readonly int TwinkleDepthId = Shader.PropertyToID("_TwinkleDepth");
        private static readonly int MinBrightnessId = Shader.PropertyToID("_MinBrightness");

        private void Awake()
        {
            _sharedConfig ??= ContentConfigLoader.Load<MarkerLinkConfig>(ConfigFileName);
            _config = _sharedConfig;
            _block = new MaterialPropertyBlock();
            _brightnessId = Shader.PropertyToID(brightnessProperty);
            _colorId = Shader.PropertyToID("_Color");
            if (glowMaterial != null && glowMaterial.HasProperty(_colorId))
            {
                _baseColor = glowMaterial.GetColor(_colorId);
            }

            _modelDiameter = MeasureModelDiameter();

            _markerA = CreateBall("MarkerA", _config.markerDiameterMeters);
            _markerB = CreateBall("MarkerB", _config.markerDiameterMeters);
        }

        private void LateUpdate()
        {
            var hasEnds = EndpointA != null && EndpointB != null;
            var markerReveal = Mathf.Clamp01(MarkerReveal);
            var showA = hasEnds && MarkerAVisible && markerReveal > 0f;
            var showB = hasEnds && MarkerBVisible && markerReveal > 0f;
            var markerScale = Vector3.one * (_config.markerDiameterMeters / _modelDiameter *
                markerReveal * markerReveal * (3f - 2f * markerReveal));
            SetActive(_markerA, showA);
            SetActive(_markerB, showB);

            var volume = Mathf.Clamp01(Volume);
            var targetBrightness = Mathf.Lerp(_config.brightnessMin, _config.brightnessMax, Mathf.Clamp01(Brightness01 ?? volume));
            _smoothedBrightness = _smoothedBrightness < 0f || _config.brightnessSmoothing <= 0f
                ? targetBrightness
                : Mathf.Lerp(_smoothedBrightness, targetBrightness, 1f - Mathf.Exp(-_config.brightnessSmoothing * Time.deltaTime));
            var brightness = _smoothedBrightness;

            if (showA)
            {
                _markerA.Transform.position = EndpointA.position;
                _markerA.Transform.localScale = markerScale;
                ApplyBrightness(_markerA, brightness);
            }

            if (showB)
            {
                _markerB.Transform.position = EndpointB.position;
                _markerB.Transform.localScale = markerScale;
                ApplyBrightness(_markerB, brightness);
            }

            var distance = hasEnds ? Vector3.Distance(EndpointA.position, EndpointB.position) : 0f;
            var showLink = hasEnds && LinkVisible &&
                volume > _config.muteVolumeThreshold &&
                distance > _config.overlapHideDistanceMeters;

            var beadCount = showLink
                ? Mathf.Clamp(Mathf.FloorToInt(distance / Mathf.Max(_config.beadSpacingMeters, 0.001f)) - 1, 0, _config.maxBeads)
                : 0;
            EnsureBeads(beadCount);

            var beadDiameter = Mathf.Lerp(_config.beadDiameterMinMeters, _config.beadDiameterMaxMeters, volume);
            for (var i = 0; i < _beads.Count; i++)
            {
                var active = i < beadCount;
                SetActive(_beads[i], active);
                if (!active)
                {
                    continue;
                }

                // 溶解：門檻用珠子編號算的固定亂數（同一顆珠子每幀一樣，不會閃）
                var threshold = Mathf.Repeat(Mathf.Sin((i + 1) * 12.9898f) * 43758.5453f, 1f) * (1f - BeadDissolveSoftness);
                var dissolve = Mathf.Clamp01((LinkReveal - threshold) / BeadDissolveSoftness);
                if (dissolve <= 0f)
                {
                    SetActive(_beads[i], false);
                    continue;
                }

                var t = (i + 1f) / (beadCount + 1f);
                _beads[i].Transform.position = Vector3.Lerp(EndpointA.position, EndpointB.position, t);
                _beads[i].Transform.localScale = Vector3.one * (beadDiameter / _modelDiameter * dissolve * dissolve * (3f - 2f * dissolve));
                ApplyBrightness(_beads[i], brightness);
            }
        }

        private void EnsureBeads(int count)
        {
            while (_beads.Count < count)
            {
                _beads.Add(CreateBall($"Bead{_beads.Count}", _config.beadDiameterMinMeters));
            }
        }

        private Ball CreateBall(string ballName, float diameter)
        {
            GameObject go;
            if (ballModel != null)
            {
                go = Instantiate(ballModel, transform);
            }
            else
            {
                // PLACEHOLDER: Ball 模型沒指定時用球體
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.transform.SetParent(transform, false);
                Destroy(go.GetComponent<Collider>());
            }

            go.name = ballName;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (glowMaterial != null)
                {
                    r.sharedMaterial = glowMaterial;
                }

                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            go.transform.localScale = Vector3.one * (diameter / _modelDiameter);
            go.SetActive(false);
            return new Ball(go.transform, go.GetComponentsInChildren<Renderer>(true));
        }

        private float MeasureModelDiameter()
        {
            if (ballModel == null)
            {
                return 1f;
            }

            var probe = Instantiate(ballModel);
            probe.transform.localScale = Vector3.one;
            var bounds = new Bounds();
            var initialized = false;
            foreach (var r in probe.GetComponentsInChildren<Renderer>())
            {
                if (!initialized)
                {
                    bounds = r.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }

            probe.SetActive(false);
            Destroy(probe);
            var size = bounds.size;
            var diameter = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            return diameter > 1e-5f ? diameter : 1f;
        }

        private void ApplyBrightness(Ball ball, float brightness)
        {
            foreach (var r in ball.Renderers)
            {
                r.GetPropertyBlock(_block);
                _block.SetFloat(_brightnessId, brightness);
                _block.SetColor(_colorId, Color.Lerp(_baseColor, TintColor, Mathf.Clamp01(TintWeight)));
                _block.SetFloat(TwinkleSpeedId, _config.twinkleSpeed);
                _block.SetFloat(TwinkleDepthId, _config.twinkleDepth);
                _block.SetFloat(MinBrightnessId, _config.twinkleMinBrightness);
                r.SetPropertyBlock(_block);
            }
        }

        private static void SetActive(Ball ball, bool active)
        {
            if (ball.Transform.gameObject.activeSelf != active)
            {
                ball.Transform.gameObject.SetActive(active);
            }
        }

        private readonly struct Ball
        {
            public readonly Transform Transform;
            public readonly Renderer[] Renderers;

            public Ball(Transform transform, Renderer[] renderers)
            {
                Transform = transform;
                Renderers = renderers;
            }
        }
    }
}
