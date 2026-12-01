using System;
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using NTT.Calibration;
using NTT.Network;
using NTT.Objects;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class SeaVisualConfig
    {
        // 海平面高度 0 時在地板下多深（看不到），1 時在地板上多高（公尺）
        public float belowFloorMeters = 0.3f;
        public float maxHeightMeters = 1.8f; // 使用者指示：100% 約 1.8m（原本 1.2m）

        // 美術海面（SeaSurface.obj）的縮放：美術 prefab 是 0.09（整片約 7.2m 見方，浪高約 ±7cm）。
        // 波浪是在模型空間算的，放大這個值浪也會跟著變大
        public float seaScale = 0.09f;

        // 沒有美術海面 mesh 時的佔位網格：邊長（公尺）與每邊幾格；中心放在錨點原點
        public float sizeMeters = 30f;
        public int gridResolution = 120;

        // 收到的高度平滑（每秒往最新值靠多少），Server 10Hz 廣播，平滑後升降才不會一格一格跳
        public float levelSmoothing = 4f;

        // 海出現／消失時用 shader 的 _Dissolve 溶解，花幾秒
        public float dissolveSeconds = 3f;

        // 找不到 MRUK 地板時，用「頭高 - 這個值」當地面
        public float fallbackEyeHeightMeters = 1.6f;

        // 物件漂浮（使用者指示：海漲過物件時才托起）：物件中心在浪面上方多高；
        // 物件平常停在 Server 給的高度，浪面＋這個值比它高時才被往上托
        public bool floatObjects = true;
        public float floatHeightOffsetMeters = 0.05f;
        // 托起高度的平滑（每秒往目標靠多少比例）
        public float floatSmoothing = 6f;

        // 物件碰到海面時，海面出現藍眼淚光暈（美術的 SeaGlowController）
        public bool objectGlow = true;

        // 海碰到繭（以及其他用 NTT/Dissolve 的東西，例如分身的腳）的水線（使用者指示：像真實的水附在壁上）：
        // 浪面上方 climb 公尺是爬上牆的水，邊緣一條細亮水線，再往上 wetHeight 是濕痕（上緣抓浪峰最高的位置，浪退下去痕跡還在）。
        // 水和濕痕最深處的顏色 = 那一點的海面顏色（含物件光暈），往上漸層回牆原本的顏色（使用者指示）。
        // 單一材質可以用 _WaterlineAmount = 0 關掉
        public bool waterline = true;
        public float waterlineClimbMeters = 0.025f;
        public float waterlineSoftMeters = 0.008f;
        public float waterlineWidthMeters = 0.004f;
        public float waterlineBrightness = 0.5f;
        public Color waterlineColor = new(0.85f, 0.9f, 1f, 1f);
        public float waterlineEdgeNoisePerMeter = 6f;
        public float wetHeightMeters = 0.18f;
        // 濕痕最深處（水線正上方）混入多少海面顏色：0 = 不混，1 = 完全是海的顏色
        public float wetColorBlend = 0.6f;
        public float wetDripPerMeter = 6f;
    }

    /// <summary>
    /// SCENE2 的海（使用者指示：表演者用圈圈讓海平面升降，海的聲音在 Max）。兩種角色都看得到。
    /// 高度由 Server 的 /sea/state 決定（0 = 看不到，1 = 最高）；這裡只負責顯示。
    /// 外觀：美術的 SeaSurface mesh＋Custom/SeaLitGlow（頂點波浪、溶解、碰觸光暈）；出現與消失用 _Dissolve 溶解。
    /// 聲音物件浮在海上：浪面漲到物件那裡時把物件往上托（只動物件的視覺位移，見 SoundObjectsController.SetVisualOffset），
    /// 浪高用跟 shader 頂點階段同一條公式算（美術的 SeaFloater 也是這條）。
    /// 浪的時間各台頭盔各自從場景載入開始算，兩台的浪不同步（只差在起伏的相位，海平面高度是同步的）。
    /// </summary>
    public sealed class SeaVisual : MonoBehaviour
    {
        public const string ConfigFileName = "sea_visual_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CalibrationService calibrationService;

        [Tooltip("聲音物件（漂浮、光暈用）。")]
        [SerializeField] private SoundObjectsController objects;

        [Tooltip("CenterEyeAnchor（找不到地板時估地面高度用）。")]
        [SerializeField] private Transform head;

        [Tooltip("美術海面 mesh（Assets/models/SeaSurface.obj）。沒指定就用佔位網格。")]
        [SerializeField] private Mesh seaMesh;

        [Tooltip("海面材質（Assets/Materials/SeaLitGlow.mat）。")]
        [SerializeField] private Material seaMaterial;

        /// <summary>目前顯示的海平面高度 0–1（平滑後），給之後美術綁其他效果用。</summary>
        public float Level { get; private set; }

        /// <summary>
        /// 這台頭盔的頭在浪面下多深（公尺，正 = 在水面下、負 = 在水面上，含浪起伏）。
        /// 海沒顯示時是負無限大（＝在水面上）。CUE3 amb 依這個切換水下／水上的聲音（CueSoundtracks seaMix）。
        /// </summary>
        public float HeadDepthMeters { get; private set; } = float.NegativeInfinity;

        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int WaveHeightId = Shader.PropertyToID("_WaveHeight");
        private static readonly int SeaOnId = Shader.PropertyToID("_NttSeaOn");
        private static readonly int SeaOriginId = Shader.PropertyToID("_NttSeaOrigin");
        private static readonly int SeaWaveId = Shader.PropertyToID("_NttSeaWave");
        private static readonly int SeaWave2Id = Shader.PropertyToID("_NttSeaWave2");
        private static readonly int WaterlineAId = Shader.PropertyToID("_NttWaterlineA");
        private static readonly int WaterlineBId = Shader.PropertyToID("_NttWaterlineB");
        private static readonly int WaterColorId = Shader.PropertyToID("_NttWaterColor");
        private static readonly int WaterColor2Id = Shader.PropertyToID("_NttWaterColor2");
        private static readonly int SeaGlowId = Shader.PropertyToID("_NttSeaGlow");
        private static readonly int SeaGlowColorId = Shader.PropertyToID("_NttSeaGlowColor");
        private static readonly int SeaGlowColor2Id = Shader.PropertyToID("_NttSeaGlowColor2");
        private static readonly int WaterlineColorId = Shader.PropertyToID("_NttWaterlineColor");

        private SeaVisualConfig _config;
        private float _targetLevel;
        private GameObject _sea;
        private MeshRenderer _renderer;
        private MaterialPropertyBlock _block;
        private Vector3 _meshCenter;
        private float _dissolve = 1f;
        private SeaGlowController _glow;
        private readonly List<SoundObjectsController.ObjectInfo> _list = new();
        private readonly Dictionary<int, float> _lift = new();

        private void Start()
        {
            _config = ContentConfigLoader.Load<SeaVisualConfig>(ConfigFileName);
            _block = new MaterialPropertyBlock();
            networkClient.SeaStateReceived += OnSeaState;
            CreateSea();
        }

        private void OnDestroy()
        {
            if (networkClient != null)
            {
                networkClient.SeaStateReceived -= OnSeaState;
            }
        }

        private void OnSeaState(float level) => _targetLevel = Mathf.Clamp01(level);

        private void Update()
        {
            Level = _config.levelSmoothing > 0f
                ? Mathf.Lerp(Level, _targetLevel, 1f - Mathf.Exp(-_config.levelSmoothing * Time.deltaTime))
                : _targetLevel;

            // 出現：溶解 1 → 0；消失：0 → 1，溶解完才關掉
            var wantVisible = networkClient.HasStarted && Level > 0.002f;
            var step = _config.dissolveSeconds > 0f ? Time.deltaTime / _config.dissolveSeconds : 1f;
            _dissolve = Mathf.MoveTowards(_dissolve, wantVisible ? 0f : 1f, step);
            var show = wantVisible || _dissolve < 1f;
            if (_sea.activeSelf != show)
            {
                _sea.SetActive(show);
            }

            if (show)
            {
                var center = calibrationService != null ? calibrationService.AnchorSpaceToWorld(Vector3.zero) : Vector3.zero;
                var floor = FloorY(head != null ? head.position.y - _config.fallbackEyeHeightMeters : 0f);
                var y = floor - _config.belowFloorMeters + Level * (_config.belowFloorMeters + _config.maxHeightMeters);
                // 美術 mesh 的中心不一定在模型原點：對齊成 mesh 中心在錨點原點正上方
                var offset = _sea.transform.TransformVector(_meshCenter);
                _sea.transform.position = new Vector3(center.x - offset.x, y, center.z - offset.z);

                _renderer.GetPropertyBlock(_block);
                _block.SetFloat(DissolveId, _dissolve);
                _renderer.SetPropertyBlock(_block);
            }

            HeadDepthMeters = show && _dissolve < 1f && head != null ? SurfaceY(head.position) - head.position.y : float.NegativeInfinity;

            UpdateObjects(show && _dissolve < 1f);
            UpdateWaterline(show ? 1f - _dissolve : 0f);
        }

        private void OnDisable() => Shader.SetGlobalFloat(SeaOnId, 0f);

        private static float Prop(Material m, string name, float fallback) => m.HasProperty(name) ? m.GetFloat(name) : fallback;

        private static Color Prop(Material m, string name, Color fallback) => m.HasProperty(name) ? m.GetColor(name) : fallback;

        // 給 NTT/Dissolve（繭）算水線用的全域變數：海面位置、浪的參數（跟 SeaWaves.hlsl 同一條公式）
        private void UpdateWaterline(float on)
        {
            var material = _renderer.sharedMaterial;
            if (!_config.waterline || on <= 0f || material == null || !material.HasProperty(WaveHeightId))
            {
                Shader.SetGlobalFloat(SeaOnId, 0f);
                return;
            }

            var p = _sea.transform.position;
            Shader.SetGlobalFloat(SeaOnId, on);
            Shader.SetGlobalVector(SeaOriginId, new Vector4(p.x, p.y, p.z, _sea.transform.lossyScale.x));
            Shader.SetGlobalVector(SeaWaveId, new Vector4(material.GetFloat("_WaveFrequency"), material.GetFloat("_WaveHeight"),
                material.GetFloat("_WaveSpeedA"), material.GetFloat("_WaveSpeedB")));
            Shader.SetGlobalVector(SeaWave2Id, new Vector4(material.GetFloat("_GeneralWaveSpeed"), material.GetFloat("_SeaLevel"), 0f, 0f));
            Shader.SetGlobalVector(WaterlineAId, new Vector4(_config.waterlineClimbMeters, _config.wetHeightMeters, _config.wetColorBlend,
                _config.waterlineBrightness));
            Shader.SetGlobalVector(WaterlineBId, new Vector4(_config.waterlineWidthMeters, _config.waterlineEdgeNoisePerMeter,
                _config.wetDripPerMeter, _config.waterlineSoftMeters));
            Shader.SetGlobalColor(WaterColorId, Prop(material, "_DeepColor", Color.black));
            var shallow = Prop(material, "_ShallowColor", Color.black);
            shallow.a = material.HasProperty("_CrestMix") ? material.GetFloat("_CrestMix") : 0f;
            Shader.SetGlobalColor(WaterColor2Id, shallow);

            // 光暈：用 SeaLitGlow 材質的參數（光暈要開著才有，SeaGlowController 會把 _SeaGlowCount 設成 0）
            var glowOn = _glow != null && _glow.enabled ? 1f : 0f;
            Shader.SetGlobalVector(SeaGlowId, new Vector4(Prop(material, "_GlowRadiusMul", 1f), Prop(material, "_GlowSpread", 0f),
                Prop(material, "_GlowFalloff", 2f), glowOn * Prop(material, "_CoreGlow", 1f) * Prop(material, "_GlowIntensity", 1f)));
            Shader.SetGlobalColor(SeaGlowColorId, Prop(material, "_GlowColor", Color.white));
            Shader.SetGlobalColor(SeaGlowColor2Id, Prop(material, "_GlowColor2", Color.black));
            Shader.SetGlobalColor(WaterlineColorId, _config.waterlineColor);
        }

        // 物件漂浮＋光暈來源
        private void UpdateObjects(bool seaOn)
        {
            if (objects == null)
            {
                return;
            }

            objects.CollectObjects(_list);
            if (_glow != null)
            {
                _glow.enabled = seaOn && _config.objectGlow;
                _glow.sources.Clear();
            }

            var k = _config.floatSmoothing > 0f ? 1f - Mathf.Exp(-_config.floatSmoothing * Time.deltaTime) : 1f;
            foreach (var o in _list)
            {
                var target = 0f;
                if (seaOn && _config.floatObjects)
                {
                    var surface = SurfaceY(o.Transform.position) + _config.floatHeightOffsetMeters;
                    target = Mathf.Max(0f, surface - o.Transform.position.y);
                }

                _lift.TryGetValue(o.Id, out var lift);
                lift = Mathf.Lerp(lift, target, k);
                _lift[o.Id] = lift;
                objects.SetVisualOffset(o.Id, Vector3.up * lift);

                if (_glow != null && _glow.enabled && objects.ObjectsVisible)
                {
                    _glow.sources.AddRange(objects.GetRenderers(o.Id));
                }
            }
        }

        /// <summary>某個世界座標正上／下方的浪面高度（世界座標 Y），公式跟 SeaLitGlow shader 的頂點階段相同。</summary>
        public float SurfaceY(Vector3 worldPosition)
        {
            var material = _renderer.sharedMaterial;
            if (material == null || !material.HasProperty(WaveHeightId))
            {
                return _sea.transform.position.y;
            }

            // 時間 = shader 的 _Time.y（場景載入後的秒數）
            var local = _sea.transform.InverseTransformPoint(worldPosition);
            var y = SeaWaveMath.SurfaceY(material, local.x, local.z, Time.timeSinceLevelLoad);
            return _sea.transform.TransformPoint(new Vector3(local.x, y, local.z)).y;
        }

        private void CreateSea()
        {
            _sea = new GameObject("Sea");
            _sea.transform.SetParent(transform, false);
            var art = seaMesh != null;
            var mesh = art ? seaMesh : BuildGrid(_config.sizeMeters, Mathf.Max(2, _config.gridResolution));
            _sea.AddComponent<MeshFilter>().sharedMesh = mesh;
            _sea.transform.localScale = Vector3.one * (art ? _config.seaScale : 1f);
            _meshCenter = new Vector3(mesh.bounds.center.x, 0f, mesh.bounds.center.z);
            _renderer = _sea.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = seaMaterial;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            if (seaMaterial != null && seaMaterial.HasProperty(WaveHeightId))
            {
                _glow = _sea.AddComponent<SeaGlowController>();
                _glow.seaRenderer = _renderer;
                _glow.enabled = false;
            }

            _sea.SetActive(false);
        }

        // 佔位用：細分的水平網格（頂點夠多，shader 的頂點波動才看得出波浪）
        private static Mesh BuildGrid(float size, int n)
        {
            var vertices = new Vector3[(n + 1) * (n + 1)];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            for (var z = 0; z <= n; z++)
            {
                for (var x = 0; x <= n; x++)
                {
                    var i = z * (n + 1) + x;
                    vertices[i] = new Vector3((x / (float)n - 0.5f) * size, 0f, (z / (float)n - 0.5f) * size);
                    normals[i] = Vector3.up;
                    uvs[i] = new Vector2(x / (float)n, z / (float)n) * size;
                }
            }

            var triangles = new int[n * n * 6];
            var t = 0;
            for (var z = 0; z < n; z++)
            {
                for (var x = 0; x < n; x++)
                {
                    var i = z * (n + 1) + x;
                    triangles[t++] = i;
                    triangles[t++] = i + n + 1;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + n + 1;
                    triangles[t++] = i + n + 2;
                }
            }

            var mesh = new Mesh { name = "SeaGrid", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(size, 2f, size));
            return mesh;
        }

        private static float FloorY(float fallback)
        {
            var room = MRUK.Instance != null ? MRUK.Instance.GetCurrentRoom() : null;
            return room != null && room.FloorAnchors.Count > 0 && room.FloorAnchors[0] != null
                ? room.FloorAnchors[0].transform.position.y
                : fallback;
        }
    }
}
