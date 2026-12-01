using System;
using System.Collections.Generic;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class Cue6RibbonsConfig
    {
        // 布條出現的 CUE（doc/06：CUE6→7 SCENE3「聲音的文字變成布條，在繭內穿梭」）
        public int[] visibleCues = { 6 };

        // 路徑模式（盤點確認：先「自己在繭裡繞行」，之後可能改成跟表演者動作有關）：
        // "autonomous" = 繞著繭中心自己穿梭。之後加新模式只要新增一個 IRibbonPath 實作。
        public string pathMode = "autonomous";

        public int ribbonCount = 8;

        // 繞行範圍（相對繭底部中心，公尺）：水平距離在 min~max 之間擺動（不穿過站在中間的體驗者），高度在 min~max 之間
        public float minRadius = 0.45f;
        public float maxRadius = 0.9f;
        public float minHeight = 0.3f;
        public float maxHeight = 2.0f;

        // 繞行角速度範圍（弧度/秒，每條隨機挑），半徑/高度擺動速度
        public float minAngularSpeed = 0.25f;
        public float maxAngularSpeed = 0.6f;
        public float waveSpeed = 0.4f;

        // 布條外觀：拖尾長度（秒）、寬度（公尺），進出 CUE 時寬度淡入淡出秒數
        public float trailSeconds = 6f;
        public float width = 0.12f;
        public float fadeSeconds = 3f;

        // 隨機種子（同一個種子兩台頭盔看到的布條路徑一樣）
        public int seed = 6;
    }

    /// <summary>一條布條的路徑：給時間，回傳布條「頭」在繭座標（底部中心為原點）的位置。</summary>
    public interface IRibbonPath
    {
        Vector3 Evaluate(int ribbonIndex, float time);
    }

    /// <summary>自己繞行：繞著繭的中軸轉圈，半徑和高度緩慢起伏，不會穿過中間的體驗者。</summary>
    public sealed class AutonomousRibbonPath : IRibbonPath
    {
        private readonly Cue6RibbonsConfig _config;
        private readonly float[] _speed;
        private readonly float[] _phase;
        private readonly float[] _wavePhase;

        public AutonomousRibbonPath(Cue6RibbonsConfig config)
        {
            _config = config;
            var rng = new System.Random(config.seed);
            _speed = new float[config.ribbonCount];
            _phase = new float[config.ribbonCount];
            _wavePhase = new float[config.ribbonCount];
            for (var i = 0; i < config.ribbonCount; i++)
            {
                var direction = i % 2 == 0 ? 1f : -1f; // 一半順時針一半逆時針，看起來在交錯穿梭
                _speed[i] = direction * Mathf.Lerp(config.minAngularSpeed, config.maxAngularSpeed, (float)rng.NextDouble());
                _phase[i] = (float)rng.NextDouble() * Mathf.PI * 2f;
                _wavePhase[i] = (float)rng.NextDouble() * Mathf.PI * 2f;
            }
        }

        public Vector3 Evaluate(int i, float time)
        {
            var angle = _phase[i] + _speed[i] * time;
            var w = _config.waveSpeed * time + _wavePhase[i];
            var radius = Mathf.Lerp(_config.minRadius, _config.maxRadius, 0.5f + 0.5f * Mathf.Sin(w * 1.3f));
            var height = Mathf.Lerp(_config.minHeight, _config.maxHeight, 0.5f + 0.5f * Mathf.Sin(w + i));
            return new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
        }
    }

    /// <summary>
    /// CUE6→7 SCENE3（doc/06 第三節）：聲音的文字變成布條，在小繭內穿梭。兩種角色都看得到。
    /// 布條 = 沿路徑移動的點拖出的 TrailRenderer，貼繭的文字貼圖（盤點確認的佔位外觀，之後美術直接換材質）。
    /// 跟著繭的位置與朝向，繞行範圍以小繭（水平寬 2m）為準。聲音由 Max 依 mocopi 訊號處理，頭盔不播。
    /// </summary>
    public sealed class Cue6Ribbons : MonoBehaviour
    {
        public const string ConfigFileName = "cue6_ribbons_config.json";

        [SerializeField] private CueClock cueClock;
        [SerializeField] private Cue2Content cocoonOwner;

        [Tooltip("布條材質樣板（URP Unlit、雙面），執行時依每條的文字貼圖複製一份。")]
        [SerializeField] private Material ribbonTemplate;

        // PLACEHOLDER: 布條外觀（先用繭的文字貼圖）
        [Tooltip("布條上的文字貼圖（目前用 Assets/ART/TextCocoon/Textures/Cocoon_Texture_*）。")]
        [SerializeField] private Texture2D[] textTextures;

        /// <summary>布條目前的顯示程度 0–1（淡入淡出）。</summary>
        public float Visibility { get; private set; }

        private Cue6RibbonsConfig _config;
        private IRibbonPath _path;
        private readonly List<Transform> _heads = new();
        private readonly List<TrailRenderer> _trails = new();
        private readonly List<Material> _materials = new();
        private Transform _root;

        private void Start()
        {
            _config = ContentConfigLoader.Load<Cue6RibbonsConfig>(ConfigFileName);
            _path = CreatePath(_config);
            _root = new GameObject("Ribbons").transform;
            _root.SetParent(transform, false);
            for (var i = 0; i < _config.ribbonCount; i++)
            {
                CreateRibbon(i);
            }

            _root.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            foreach (var m in _materials)
            {
                Destroy(m);
            }
        }

        private static IRibbonPath CreatePath(Cue6RibbonsConfig config)
        {
            switch (config.pathMode)
            {
                // 之後要跟表演者動作連動時在這裡加新模式
                default:
                    return new AutonomousRibbonPath(config);
            }
        }

        private void Update()
        {
            var inCue = cueClock.HasCue && Array.IndexOf(_config.visibleCues, cueClock.CurrentCue) >= 0;
            var step = _config.fadeSeconds > 0f ? Time.deltaTime / _config.fadeSeconds : 1f;
            Visibility = Mathf.MoveTowards(Visibility, inCue ? 1f : 0f, step);

            var show = Visibility > 0f && cocoonOwner != null && cocoonOwner.Cocoon != null;
            if (_root.gameObject.activeSelf != show)
            {
                _root.gameObject.SetActive(show);
                if (show)
                {
                    // 重新出現時清掉上次留下的拖尾，避免從舊位置拉一條線過來
                    PlaceHeads(cueClock.Elapsed);
                    foreach (var trail in _trails)
                    {
                        trail.Clear();
                    }
                }
            }

            if (!show)
            {
                return;
            }

            // 跟著繭的位置與朝向；不跟縮放——設定檔的半徑/高度已經是以小繭（2m）為準的公尺數
            var cocoon = cocoonOwner.Cocoon.transform;
            _root.SetPositionAndRotation(cocoon.position, cocoon.rotation);

            PlaceHeads(cueClock.Elapsed);
            var width = _config.width * Visibility;
            foreach (var trail in _trails)
            {
                trail.widthMultiplier = width;
            }
        }

        private void PlaceHeads(float time)
        {
            for (var i = 0; i < _heads.Count; i++)
            {
                var position = _path.Evaluate(i, time);
                _heads[i].localPosition = position;

                // TrailRenderer 用 TransformZ 對齊：布面朝 Z。Z 指向離中軸的方向，布面就朝著中間的體驗者，
                // 寬度沿垂直方向展開，看起來像在繭裡繞的布條
                var outward = new Vector3(position.x, 0f, position.z);
                if (outward.sqrMagnitude > 1e-6f)
                {
                    _heads[i].localRotation = Quaternion.LookRotation(outward, Vector3.up);
                }
            }
        }

        private void CreateRibbon(int index)
        {
            var head = new GameObject($"Ribbon{index}").transform;
            head.SetParent(_root, false);
            var trail = head.gameObject.AddComponent<TrailRenderer>();
            trail.time = _config.trailSeconds;
            trail.minVertexDistance = 0.02f;
            trail.alignment = LineAlignment.TransformZ;
            // Tile：貼圖沿布條每 1 公尺重複一次，材質 tiling 設成「每公尺幾張」讓一張的長度＝寬度×貼圖長寬比，文字才不會被壓扁
            trail.textureMode = LineTextureMode.Tile;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.widthMultiplier = 0f;
            // 頭尾漸細
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.8f, 0.9f), new Keyframe(1f, 0f));

            if (ribbonTemplate != null)
            {
                var m = new Material(ribbonTemplate) { name = $"Ribbon{index}" };
                if (textTextures != null && textTextures.Length > 0)
                {
                    var tex = textTextures[index % textTextures.Length];
                    m.SetTexture("_BaseMap", tex);
                    if (tex != null && tex.width > 0)
                    {
                        var tileLength = Mathf.Max(_config.width, 0.01f) * tex.width / tex.height;
                        m.SetTextureScale("_BaseMap", new Vector2(1f / tileLength, 1f));
                    }
                }

                _materials.Add(m);
                trail.sharedMaterial = m;
            }

            _heads.Add(head);
            _trails.Add(trail);
        }
    }
}
