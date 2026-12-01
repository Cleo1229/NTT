using System;
using System.Collections.Generic;
using NTT.Calibration;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class Scene1AtmosphereConfig
    {
        // 使用者指示（2026-11-14／15）：SCENE1 要有「體積霧」的氛圍 → 高度霧＋正中心一盞大燈（像深海裡從水面打下來的光，
        // 有一點波動），光裡有小小的灰塵一直慢慢落下。Quest 3 撐不住真的體積霧（光線步進＋深度貼圖），這裡全部是半透明面片／粒子。
        public bool enabled = true;

        // 在哪些角色的頭盔上顯示（表演者全程 Passthrough，預設只給體驗者）
        public string[] showOnRoles = { "experiencer" };

        // 顯示時間（使用者指示）：進 SCENE1（CUE1）很緩慢地淡入，繭出現（CUE2 開頭）時淡出
        public int cue = 1;
        public float fadeInStartSeconds = 0f;
        public float fadeInSeconds = 20f;
        public int fadeOutCue = 2;
        public float fadeOutStartSeconds = 0f;
        public float fadeOutSeconds = 10f;

        // ---- 空間調暗：白色有機空間太亮，光打上去看不出來；跟著同一個淡入淡出把空間顏色乘上這個值（1 = 不調暗）----
        public float spaceBrightness = 0.68f;
        public Color spaceTint = new(0.90f, 0.95f, 1f, 1f);   // 偏一點深海的藍

        // ---- 高度霧：好幾層水平霧片疊在地面上，越高越淡 ----
        public bool fog = true;
        public Vector3 fogAnchorCenter = Vector3.zero;   // 錨點座標（有機空間也在原點）
        public float fogRadiusMeters = 4f;
        public int fogLayers = 5;
        public float fogBottomMeters = 0.03f;
        public float fogTopMeters = 0.5f;
        public Color fogColor = new(0.95f, 0.97f, 1f, 0.20f);   // A = 最底層濃度
        public float fogTopLayerAlphaScale = 0.25f;               // 最上層濃度 = 最底層 × 這個
        public float fogNoiseScale = 0.35f;
        public float fogFlowSpeed = 0.04f;
        public float fogContrast = 1.6f;
        public float fogEdgeSoftness = 0.6f;

        // ---- 中心大燈：很多道細光束從頭頂往下散開 ----
        public bool light = true;
        public Vector3 lightAnchorCenter = Vector3.zero;   // 地上光圈中心（錨點座標，體驗者站的位置）
        public float lightHeightMeters = 5f;               // 光從多高打下來
        public float lightFloorRadiusMeters = 1.8f;        // 地上光圈半徑
        public float lightTopRadiusMeters = 0.5f;          // 頂端光源半徑（光束往這裡收）
        public int rayCount = 36;
        public float rayWidthMin = 0.08f;
        public float rayWidthMax = 0.35f;
        public float rayTopWidthScale = 0.5f;
        public Color rayColor = new(0.82f, 0.92f, 1f, 0.22f);   // A = 亮度
        // 深海的波動感：光束頂端左右搖晃（公尺）、亮度像水面晃動一樣閃
        public float raySwayMeters = 0.12f;
        public float raySwaySpeed = 0.3f;
        public float rayFlickerSpeed = 0.8f;
        public float rayFlickerAmount = 0.7f;
        // 整盞燈亮度緩慢起伏（0 = 不起伏）
        public float lightPulseAmount = 0.15f;
        public float lightPulseSpeed = 0.12f;
        // 光束離頭這麼近（公尺）就淡掉，不會有一道光糊在臉上：x 以內全透明，y 以外正常
        public Vector2 rayNearFadeMeters = new(0.25f, 0.7f);

        // 地上的水波光紋（焦散）
        public bool caustics = false;   // 使用者指示：不要地上水波紋（要的話改 true）
        public float causticsRadiusMeters = 2.0f;
        public Color causticsColor = new(0.80f, 0.92f, 1f, 0.45f);
        public float causticsScale = 0.6f;
        public float causticsSpeed = 0.05f;
        public float causticsSharpness = 2.5f;

        // ---- 灰塵（使用者指示：只在這盞燈裡、多一點、範圍大一點；小小的、一直慢慢往下落）----
        public int dustMaxParticles = 400;
        public float dustRadiusMeters = 1.6f;
        public float dustHeightMin = 0.2f;
        public float dustHeightMax = 3.0f;
        public Color dustColor = new(0.95f, 0.98f, 1f, 0.8f);
        public float dustSizeMin = 0.002f;
        public float dustSizeMax = 0.005f;
        public float dustFallSpeedMin = 0.03f;   // 公尺/秒
        public float dustFallSpeedMax = 0.06f;
        public float dustLifetimeSeconds = 25f;
        public float dustDriftSpeed = 0.008f;    // 左右輕微飄（遠小於落下速度）
    }

    /// <summary>
    /// SCENE1 的氛圍（使用者指示 2026-11-14／15）：貼地的高度霧＋正中心一盞大燈（很多道細光束從頭頂散下來、慢慢搖晃閃動，
    /// 地上有流動的水波光紋，像深海裡從水面打下來的光）＋燈裡慢慢落下的灰塵。
    /// 全部是半透明面片／粒子，不用深度貼圖、不做光線步進（Quest 3 standalone 撐不住真的體積霧）。
    /// 依 CUE 時間淡入淡出（中途跳段也對）。數值都在 scene1_atmosphere_config.json。
    /// </summary>
    public sealed class Scene1Atmosphere : MonoBehaviour
    {
        public const string ConfigFileName = "scene1_atmosphere_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private CalibrationService calibrationService;

        [Tooltip("有機空間（調暗它的材質）。")]
        [SerializeField] private Cue0Warmup cue0Warmup;

        [Tooltip("Content/Materials/FogSheet.mat（NTT/FogSheet）")]
        [SerializeField] private Material fogMaterial;

        [Tooltip("Content/Materials/LightRays.mat（NTT/LightRays）")]
        [SerializeField] private Material raysMaterial;

        [Tooltip("Content/Materials/FloorCaustics.mat（NTT/FloorCaustics）")]
        [SerializeField] private Material causticsMaterial;

        [Tooltip("Content/Materials/AtmosphereDust.mat（NTT/SilkMote，外暈 0）")]
        [SerializeField] private Material dustMaterial;

        /// <summary>目前整體強度 0–1。</summary>
        public float Weight { get; private set; }

        /// <summary>開發截圖用：不管 CUE／角色，強制用這個強度（&lt; 0 = 不強制）。</summary>
        public float WeightOverride { get; set; } = -1f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");

        private Scene1AtmosphereConfig _config;
        private Transform _fogRoot;
        private Transform _lightRoot;
        private readonly List<Material> _materials = new();
        private Material[] _fogMaterials = Array.Empty<Material>();
        private Material _rays;
        private Material _caustics;
        private Material _dust;
        private ParticleSystem _dustSystem;
        private bool _visible;

        private Material _spaceMaterial;
        private Color _spaceOriginal;
        private float _spaceAppliedWeight = -1f;

        private void Start()
        {
            _config = ContentConfigLoader.Load<Scene1AtmosphereConfig>(ConfigFileName);
            if (!_config.enabled)
            {
                return;
            }

            if (_config.fog && fogMaterial != null)
            {
                BuildFog();
            }

            if (_config.light)
            {
                BuildLight();
            }

            _visible = true;
            SetVisible(false);
        }

        private void OnDestroy()
        {
            foreach (var m in _materials) Destroy(m);
        }

        private Material Copy(Material source, string name)
        {
            var m = new Material(source) { name = name };
            _materials.Add(m);
            return m;
        }

        // ---------- 建立 ----------

        private void BuildFog()
        {
            _fogRoot = new GameObject("HeightFog").transform;
            _fogRoot.SetParent(transform, false);
            var mesh = BuildDisc(_config.fogRadiusMeters, 48, "FogDisc");
            var n = Mathf.Max(1, _config.fogLayers);
            _fogMaterials = new Material[n];
            for (var i = 0; i < n; i++)
            {
                var t = n == 1 ? 0f : i / (float)(n - 1);
                var m = Copy(fogMaterial, $"FogLayer{i}");
                var c = _config.fogColor;
                c.a *= Mathf.Lerp(1f, _config.fogTopLayerAlphaScale, t);
                m.SetColor(ColorId, c);
                m.SetFloat("_NoiseScale", _config.fogNoiseScale);
                m.SetFloat("_FlowSpeed", _config.fogFlowSpeed * Mathf.Lerp(1f, 1.6f, t));
                m.SetFloat("_Contrast", _config.fogContrast);
                m.SetFloat("_Radius", _config.fogRadiusMeters);
                m.SetFloat("_EdgeSoftness", _config.fogEdgeSoftness);
                m.SetFloat("_LayerPhase", i * 0.173f);
                // 由下往上畫，上層蓋在下層上
                m.renderQueue = fogMaterial.renderQueue + i;
                _fogMaterials[i] = m;
                AddRenderer(_fogRoot, $"FogLayer{i}", mesh, m, new Vector3(0f, Mathf.Lerp(_config.fogBottomMeters, _config.fogTopMeters, t), 0f));
            }
        }

        private void BuildLight()
        {
            _lightRoot = new GameObject("CenterLight").transform;
            _lightRoot.SetParent(transform, false);

            if (raysMaterial != null && _config.rayCount > 0)
            {
                _rays = Copy(raysMaterial, "LightRays");
                _rays.SetFloat("_Sway", _config.raySwayMeters);
                _rays.SetFloat("_SwaySpeed", _config.raySwaySpeed);
                _rays.SetFloat("_FlickerSpeed", _config.rayFlickerSpeed);
                _rays.SetFloat("_FlickerAmount", _config.rayFlickerAmount);
                _rays.SetFloat("_TopWidthScale", _config.rayTopWidthScale);
                _rays.SetVector("_NearFade", new Vector4(_config.rayNearFadeMeters.x, _config.rayNearFadeMeters.y, 0f, 0f));
                AddRenderer(_lightRoot, "Rays", BuildRays(), _rays, Vector3.zero);
            }

            if (_config.caustics && causticsMaterial != null)
            {
                _caustics = Copy(causticsMaterial, "FloorCaustics");
                _caustics.SetFloat("_Scale", _config.causticsScale);
                _caustics.SetFloat("_Speed", _config.causticsSpeed);
                _caustics.SetFloat("_Sharpness", _config.causticsSharpness);
                _caustics.SetFloat("_Radius", _config.causticsRadiusMeters);
                AddRenderer(_lightRoot, "Caustics", BuildDisc(_config.causticsRadiusMeters, 48, "CausticsDisc"), _caustics, new Vector3(0f, 0.01f, 0f));
            }

            if (dustMaterial != null && _config.dustMaxParticles > 0)
            {
                _dust = Copy(dustMaterial, "AtmosphereDust");
                _dustSystem = CreateDust(_lightRoot);
            }
        }

        private static void AddRenderer(Transform parent, string name, Mesh mesh, Material material, Vector3 localPosition)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private ParticleSystem CreateDust(Transform parent)
        {
            var go = new GameObject("Dust", typeof(ParticleSystem));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, _config.dustHeightMin, 0f);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = _config.dustMaxParticles;
            main.startLifetime = _config.dustLifetimeSeconds;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(_config.dustSizeMin, _config.dustSizeMax);
            main.startColor = _config.dustColor;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.prewarm = true;

            var emission = ps.emission;
            emission.rateOverTime = _config.dustMaxParticles / Mathf.Max(0.1f, _config.dustLifetimeSeconds);

            // 燈裡的圓柱體積（半徑 dustRadius、高 dustHeightMin～Max）隨機出生：角度 0 的圓錐 = 圓柱，軸線轉成朝上
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.ConeVolume;
            shape.angle = 0f;
            shape.radius = _config.dustRadiusMeters;
            shape.radiusThickness = 1f;
            shape.length = Mathf.Max(0.1f, _config.dustHeightMax - _config.dustHeightMin);
            shape.rotation = new Vector3(-90f, 0f, 0f);

            // 一直慢慢往下落（世界座標向下），左右只輕微飄
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-_config.dustDriftSpeed, _config.dustDriftSpeed);
            vel.y = new ParticleSystem.MinMaxCurve(-_config.dustFallSpeedMax, -_config.dustFallSpeedMin);
            vel.z = new ParticleSystem.MinMaxCurve(-_config.dustDriftSpeed, _config.dustDriftSpeed);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = _config.dustDriftSpeed * 2f;
            noise.frequency = 0.3f;
            noise.scrollSpeed = 0.05f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _dust;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 0.05f;
            r.minParticleSize = 0.0012f;   // 畫面寬的比例：遠處的灰塵至少約 2 像素，不會閃爍消失
            return ps;
        }

        // ---------- 每幀 ----------

        private void Update()
        {
            if (_config == null || !_config.enabled)
            {
                return;
            }

            var w = WeightOverride >= 0f ? WeightOverride : ComputeWeight();
            w = w * w * (3f - 2f * w);
            Weight = w;
            UpdateSpaceDim(w);
            SetVisible(w > 0.001f);
            if (!_visible)
            {
                return;
            }

            if (_fogRoot != null)
            {
                Place(_fogRoot, _config.fogAnchorCenter);
                foreach (var m in _fogMaterials) m.SetFloat(FadeId, w);
            }

            if (_lightRoot != null)
            {
                Place(_lightRoot, _config.lightAnchorCenter);
                var pulse = 1f + _config.lightPulseAmount * (Mathf.PerlinNoise(Time.time * _config.lightPulseSpeed, 0.37f) - 0.5f) * 2f;
                if (_rays != null)
                {
                    var c = _config.rayColor;
                    c.a *= pulse;
                    _rays.SetColor(ColorId, c);
                    _rays.SetFloat(FadeId, w);
                }

                if (_caustics != null)
                {
                    var c = _config.causticsColor;
                    c.a *= pulse;
                    _caustics.SetColor(ColorId, c);
                    _caustics.SetFloat(FadeId, w);
                }

                if (_dust != null)
                {
                    var d = _config.dustColor;
                    _dust.SetColor(ColorId, new Color(d.r, d.g, d.b, d.a * w));
                }
            }
        }

        private void UpdateSpaceDim(float w)
        {
            var m = cue0Warmup != null ? cue0Warmup.OrganicMaterial : null;
            if (m == null || !m.HasProperty(BaseColorId))
            {
                return;
            }

            if (m != _spaceMaterial)
            {
                _spaceMaterial = m;
                _spaceOriginal = m.GetColor(BaseColorId);
                _spaceAppliedWeight = -1f;
            }

            if (Mathf.Approximately(w, _spaceAppliedWeight))
            {
                return;
            }

            _spaceAppliedWeight = w;
            var target = _spaceOriginal * _config.spaceTint * _config.spaceBrightness;
            target.a = _spaceOriginal.a;
            m.SetColor(BaseColorId, Color.Lerp(_spaceOriginal, target, w));
        }

        private float ComputeWeight()
        {
            if (networkClient == null || !networkClient.HasStarted || cueClock == null || !cueClock.HasCue)
            {
                return 0f;
            }

            if (Array.IndexOf(_config.showOnRoles, networkClient.LocalRole.ToWireString()) < 0)
            {
                return 0f;
            }

            var cue = cueClock.CurrentCue;
            if (cue == _config.cue)
            {
                return cueClock.Progress(_config.fadeInStartSeconds, _config.fadeInSeconds);
            }

            if (cue == _config.fadeOutCue)
            {
                return 1f - cueClock.Progress(_config.fadeOutStartSeconds, _config.fadeOutSeconds);
            }

            return 0f;
        }

        private void SetVisible(bool visible)
        {
            if (_visible == visible)
            {
                return;
            }

            _visible = visible;
            if (_fogRoot != null) _fogRoot.gameObject.SetActive(visible);
            if (_lightRoot != null) _lightRoot.gameObject.SetActive(visible);
            if (_dustSystem != null)
            {
                if (visible) _dustSystem.Play(true);
                else _dustSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private void Place(Transform target, Vector3 anchorPosition)
        {
            var pos = calibrationService != null ? calibrationService.AnchorSpaceToWorld(anchorPosition) : anchorPosition;
            var rot = calibrationService != null ? calibrationService.AnchorToWorldRotation(Quaternion.identity) : Quaternion.identity;
            target.SetPositionAndRotation(pos, rot);
        }

        // ---------- 網格 ----------

        private static Mesh BuildDisc(float radius, int segments, string name)
        {
            var v = new Vector3[segments + 1];
            var tri = new int[segments * 3];
            v[0] = Vector3.zero;
            for (var i = 0; i < segments; i++)
            {
                var a = i / (float)segments * Mathf.PI * 2f;
                v[i + 1] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                tri[i * 3] = 0;
                tri[i * 3 + 1] = 1 + (i + 1) % segments;
                tri[i * 3 + 2] = 1 + i;
            }

            var mesh = new Mesh { name = name, vertices = v, triangles = tri };
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(radius * 2f, 0.1f, radius * 2f));
            return mesh;
        }

        /// <summary>
        /// 所有光束合成一個網格：每道光束 4 個頂點（底左、底右、頂左、頂右），實際寬度方向在 shader 裡依相機算。
        /// 底端隨機散在地上光圈裡，頂端往光源收（同方向、等比例縮到 lightTopRadius），所以光束從頭頂散開。
        /// </summary>
        private Mesh BuildRays()
        {
            var n = _config.rayCount;
            var pos = new Vector3[n * 4];
            var uv0 = new Vector2[n * 4];
            var uv1 = new List<Vector4>(n * 4);
            var uv2 = new List<Vector3>(n * 4);
            var tri = new int[n * 6];
            var rng = new System.Random(1109);
            float R() => (float)rng.NextDouble();
            var floorR = _config.lightFloorRadiusMeters;
            var topR = _config.lightTopRadiusMeters;
            var h = _config.lightHeightMeters;
            for (var i = 0; i < n; i++)
            {
                // 面積均勻分佈在地上光圈裡
                var ang = R() * Mathf.PI * 2f;
                var rad = Mathf.Sqrt(R()) * floorR;
                var bottom = new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                var topJitter = new Vector3(R() - 0.5f, 0f, R() - 0.5f) * topR * 0.6f;
                var top = new Vector3(bottom.x * topR / floorR, h * Mathf.Lerp(0.85f, 1f, R()), bottom.z * topR / floorR) + topJitter;
                var width = Mathf.Lerp(_config.rayWidthMin, _config.rayWidthMax, R() * R());
                var phase = R();
                var brightness = Mathf.Lerp(0.5f, 1f, R());
                var data = new Vector4(width, phase, brightness, 0f);
                for (var k = 0; k < 4; k++)
                {
                    var side = k % 2;
                    var up = k / 2;
                    pos[i * 4 + k] = bottom;
                    uv0[i * 4 + k] = new Vector2(side, up);
                    uv1.Add(data);
                    uv2.Add(top);
                }

                var b = i * 4;
                tri[i * 6] = b; tri[i * 6 + 1] = b + 2; tri[i * 6 + 2] = b + 1;
                tri[i * 6 + 3] = b + 1; tri[i * 6 + 4] = b + 2; tri[i * 6 + 5] = b + 3;
            }

            var mesh = new Mesh { name = "LightRays", vertices = pos, uv = uv0, triangles = tri };
            mesh.SetUVs(1, uv1);
            mesh.SetUVs(2, uv2);
            // 實際形狀在 shader 裡展開（往上長到 h），包圍盒手動給
            mesh.bounds = new Bounds(new Vector3(0f, h * 0.5f, 0f), new Vector3(floorR * 2f + 1f, h + 1f, floorR * 2f + 1f));
            return mesh;
        }
    }
}
