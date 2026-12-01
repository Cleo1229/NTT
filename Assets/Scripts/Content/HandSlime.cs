using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NTT.Content
{
    [Serializable]
    public class HandSlimeConfig
    {
        // 大泡泡直徑（公尺）：手掌距離 sizeCloseMeters 以下最小、sizeOpenMeters 以上最大
        public float bigDiameterMin = 0.12f;
        public float bigDiameterMax = 0.26f;
        public float sizeCloseMeters = 0.15f;
        public float sizeOpenMeters = 0.6f;
        // 大小變化的平滑（每秒往目標靠多少比例）
        public float sizeSmoothing = 10f;
        // 手靠近時沿兩手方向被壓扁：那個方向最多只到手掌距離的幾倍
        public float squashFactor = 0.9f;

        // 手掌距離小於 burstMeters＝壓破；破掉後要拉開到 regatherMeters 以上才聚回來（中間留距離差，手在邊界抖動才不會一直破一直合）
        public float burstMeters = 0.09f;
        public float regatherMeters = 0.18f;

        // 壓破後的小泡泡
        public int bubbleCount = 20;
        public float bubbleDiameterMin = 0.012f;
        public float bubbleDiameterMax = 0.034f;
        public float burstSpeed = 0.4f;          // 往外飛的初速（公尺/秒）
        public float bubbleDrag = 2.2f;          // 減速（每秒）
        public float bubbleRise = 0.025f;        // 往上飄（公尺/秒）
        public float bubbleWander = 0.01f;       // 自己晃動的幅度（公尺）
        public float bubbleMaxDistance = 0.45f;  // 離中心超過就拉回來，不要飄走

        // 聚回來：小泡泡被吸回兩手中間的時間，到齊後大泡泡從 regrowFrom 倍長回來
        public float regatherSeconds = 0.7f;
        public float regrowSeconds = 0.35f;
        public float regrowFrom = 0.3f;

        // 雙手沒追蹤到時大泡泡淡出／回來淡入（秒）
        public float trackingFadeSeconds = 0.25f;

        // 黑煙（使用者指示：CUE7「關掉一切」合掌時用黑煙消失，不是破成小泡泡）：在這些 CUE 合掌＝化成黑煙、之後不再出現；
        // 進 smokeOnEnterCue 時泡泡還在也化成黑煙。離開這些 CUE（例如重置回 CUE0）就恢復
        public int[] smokeCues = { 7 };
        public int smokeOnEnterCue = 8;
        public int smokePuffCount = 18;
        public float smokeSeconds = 2.4f;
        public float smokePuffSizeStart = 0.08f;
        public float smokePuffSizeEnd = 0.26f;
        public float smokeRiseSpeed = 0.12f;
        public float smokeSpreadSpeed = 0.08f;
        public Color smokeColor = new(0.03f, 0.03f, 0.035f, 1f);
        public float smokeAlpha = 0.95f;
    }

    /// <summary>
    /// 雙手中間的 slime 泡泡（使用者指示：手部另一種互動視覺模式，美術 slime 模型＋shader 的 Quest 版 NTT/Slime）。
    /// 由 <see cref="ExperiencerHandsLink"/>（linkStyle = "slime"）決定什麼時候顯示，只在體驗者頭盔。
    /// 手拉開變大；合掌被壓破、散成很多小泡泡；手再拉開小泡泡聚回來變回大泡泡。
    /// CUE7「關掉一切」合掌時化成黑煙消失（之後不再出現），進 CUE8 時還在也化成黑煙。
    /// 手的位置讀美術的 HandJoints（HandThreadsBridge 每幀餵 OVRHand 手掌；Editor 沒有手時是美術的模擬手）。
    /// </summary>
    public sealed class HandSlime : MonoBehaviour
    {
        public const string ConfigFileName = "hand_slime_config.json";

        [SerializeField] private CueClock cueClock;

        [Tooltip("美術 slime 模型（Assets/ART/Slime/ball_50.fbx）。")]
        [SerializeField] private Mesh ballMesh;

        [Tooltip("slime 材質（NTT/Slime）。")]
        [SerializeField] private Material slimeMaterial;

        [Tooltip("黑煙材質（NTT/SmokePuff）。")]
        [SerializeField] private Material smokeMaterial;

        /// <summary>要不要顯示（ExperiencerHandsLink 每幀設定）。</summary>
        public bool Visible { get; set; }

        /// <summary>目前狀態（除錯、截圖用）。</summary>
        public string State => _state.ToString();

        /// <summary>大泡泡目前的直徑（公尺），之後美術要綁其他效果可以讀。</summary>
        public float Diameter => _diameter;

        private enum SlimeState { Big, Burst, Gathering, Smoke, Gone }

        private struct Bubble
        {
            public Vector3 position, velocity;
            public float diameter, seed;
            public Vector3 gatherFrom;
        }

        private struct Puff
        {
            public Vector3 position, velocity;
            public float seed;
        }

        private HandSlimeConfig _config;
        private SlimeState _state = SlimeState.Big;
        private float _diameter;
        private float _visibleFade;
        private float _trackFade = 1f;
        private float _stateTime;
        private Vector3 _center;
        private Vector3 _axis = Vector3.right;
        private float _palmDistance = 0.3f;
        private float _modelDiameter = 1f;
        private int _lastCue = -1;

        private Transform _big;
        private MeshRenderer _bigRenderer;
        private readonly List<Transform> _bubbleViews = new();
        private readonly List<MeshRenderer> _bubbleRenderers = new();
        private Bubble[] _bubbles = Array.Empty<Bubble>();
        private Puff[] _puffs = Array.Empty<Puff>();
        private float _smokeTime = -1f;
        private MaterialPropertyBlock _block;
        private static readonly int RevealId = Shader.PropertyToID("_Reveal");

        private Mesh _smokeMesh;
        private MeshRenderer _smokeRenderer;
        private readonly List<Vector3> _sv = new();
        private readonly List<Color> _sc = new();
        private readonly List<Vector2> _su = new();
        private readonly List<Vector2> _sl = new();
        private readonly List<int> _st = new();
        private System.Random _rng = new(97531);

        private float R() => (float)_rng.NextDouble();

        private void Start()
        {
            _config = ContentConfigLoader.Load<HandSlimeConfig>(ConfigFileName);
            _block = new MaterialPropertyBlock();
            _modelDiameter = ballMesh != null ? Mathf.Max(ballMesh.bounds.size.x, 1e-4f) : 1f;
            _diameter = _config.bigDiameterMin;

            _big = CreateBall("SlimeBig", out _bigRenderer);
            _bubbles = new Bubble[Mathf.Max(0, _config.bubbleCount)];
            for (var i = 0; i < _bubbles.Length; i++)
            {
                var view = CreateBall($"SlimeBubble_{i}", out var r);
                _bubbleViews.Add(view);
                _bubbleRenderers.Add(r);
                _bubbles[i].diameter = Mathf.Lerp(_config.bubbleDiameterMin, _config.bubbleDiameterMax, R());
                _bubbles[i].seed = R() * 100f;
            }

            _puffs = new Puff[Mathf.Max(0, _config.smokePuffCount)];
            var smokeGo = new GameObject("SlimeSmoke");
            smokeGo.transform.SetParent(transform, false);
            _smokeMesh = new Mesh { name = "SlimeSmoke" };
            _smokeMesh.MarkDynamic();
            smokeGo.AddComponent<MeshFilter>().sharedMesh = _smokeMesh;
            _smokeRenderer = smokeGo.AddComponent<MeshRenderer>();
            _smokeRenderer.sharedMaterial = smokeMaterial;
            _smokeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _smokeRenderer.receiveShadows = false;
            _smokeRenderer.enabled = false;
        }

        private Transform CreateBall(string name, out MeshRenderer renderer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = ballMesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = slimeMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
            return go.transform;
        }

        private void LateUpdate()
        {
            if (_config == null || ballMesh == null || slimeMaterial == null)
            {
                return;
            }

            var dt = Time.deltaTime;
            _stateTime += dt;
            var cue = cueClock != null && cueClock.HasCue ? cueClock.CurrentCue : -1;
            var joints = global::HandJoints.Instance;
            var tracked = joints != null && joints.BothTracked;

            if (tracked)
            {
                var l = joints.Palm(global::HandJoints.Left);
                var r = joints.Palm(global::HandJoints.Right);
                _center = (l + r) * 0.5f;
                var d = r - l;
                _palmDistance = d.magnitude;
                if (_palmDistance > 1e-4f)
                {
                    _axis = d / _palmDistance;
                }
            }

            // 顯示與否（CUE 條件由 ExperiencerHandsLink 決定）
            _visibleFade = Mathf.MoveTowards(_visibleFade, Visible ? 1f : 0f, dt / 0.3f);
            _trackFade = Mathf.MoveTowards(_trackFade, tracked ? 1f : 0f, dt / Mathf.Max(_config.trackingFadeSeconds, 1e-3f));

            UpdateCueTransitions(cue);
            UpdateState(cue, tracked, dt);
            DrawBig();
            DrawBubbles(dt);
            DrawSmoke(dt);
        }

        private void UpdateCueTransitions(int cue)
        {
            if (cue == _lastCue)
            {
                return;
            }

            var wasSmokeCue = Array.IndexOf(_config.smokeCues, _lastCue) >= 0 || _lastCue == _config.smokeOnEnterCue;
            var isSmokeCue = Array.IndexOf(_config.smokeCues, cue) >= 0 || cue == _config.smokeOnEnterCue;
            // 進 CUE8 時泡泡還在 → 化成黑煙
            if (cue == _config.smokeOnEnterCue && _state != SlimeState.Smoke && _state != SlimeState.Gone && _visibleFade > 0.01f)
            {
                StartSmoke();
            }
            // 離開黑煙段（重置回前面的 CUE）→ 恢復
            else if (wasSmokeCue && !isSmokeCue && (_state == SlimeState.Smoke || _state == SlimeState.Gone))
            {
                SetState(SlimeState.Big);
            }

            _lastCue = cue;
        }

        private void UpdateState(int cue, bool tracked, float dt)
        {
            var targetDiameter = Mathf.Lerp(_config.bigDiameterMin, _config.bigDiameterMax,
                Mathf.InverseLerp(_config.sizeCloseMeters, _config.sizeOpenMeters, _palmDistance));
            var k = _config.sizeSmoothing > 0f ? 1f - Mathf.Exp(-_config.sizeSmoothing * dt) : 1f;
            _diameter = Mathf.Lerp(_diameter, targetDiameter, k);

            var smokeCue = Array.IndexOf(_config.smokeCues, cue) >= 0;
            var closed = tracked && _palmDistance < _config.burstMeters;
            var opened = tracked && _palmDistance > _config.regatherMeters;

            switch (_state)
            {
                case SlimeState.Big:
                    if (closed && Visible)
                    {
                        if (smokeCue) StartSmoke();
                        else Burst();
                    }
                    break;
                case SlimeState.Burst:
                    if (closed && smokeCue) StartSmoke();
                    else if (opened) StartGathering();
                    break;
                case SlimeState.Gathering:
                    if (closed && smokeCue) StartSmoke();
                    else if (_stateTime >= _config.regatherSeconds) SetState(SlimeState.Big);
                    break;
                case SlimeState.Smoke:
                    if (_stateTime >= _config.smokeSeconds) SetState(SlimeState.Gone);
                    break;
            }
        }

        private void SetState(SlimeState s)
        {
            _state = s;
            _stateTime = 0f;
        }

        private void Burst()
        {
            for (var i = 0; i < _bubbles.Length; i++)
            {
                var dir = UnityEngine.Random.onUnitSphere;
                // 稍微偏向跟兩手垂直的方向噴出去（被手掌壓扁擠出來的感覺），但還是四面八方
                dir -= _axis * (Vector3.Dot(dir, _axis) * 0.3f);
                dir.Normalize();
                _bubbles[i].position = _center + dir * (_diameter * 0.3f);
                _bubbles[i].velocity = dir * (_config.burstSpeed * Mathf.Lerp(0.5f, 1.2f, R()));
            }
            SetState(SlimeState.Burst);
        }

        private void StartGathering()
        {
            for (var i = 0; i < _bubbles.Length; i++)
            {
                _bubbles[i].gatherFrom = _bubbles[i].position;
            }
            SetState(SlimeState.Gathering);
        }

        private void StartSmoke()
        {
            // 黑煙從目前看得到的泡泡位置冒出來：大泡泡在就從大泡泡、小泡泡在就從各個小泡泡
            var fromBubbles = _state == SlimeState.Burst || _state == SlimeState.Gathering;
            for (var i = 0; i < _puffs.Length; i++)
            {
                Vector3 origin;
                if (fromBubbles && _bubbles.Length > 0)
                {
                    origin = _bubbles[i % _bubbles.Length].position;
                }
                else
                {
                    origin = _center + UnityEngine.Random.insideUnitSphere * (_diameter * 0.4f);
                }
                var spread = UnityEngine.Random.insideUnitSphere * _config.smokeSpreadSpeed;
                _puffs[i] = new Puff
                {
                    position = origin,
                    velocity = spread + Vector3.up * (_config.smokeRiseSpeed * Mathf.Lerp(0.6f, 1.3f, R())),
                    seed = R(),
                };
            }
            _smokeTime = 0f;
            SetState(SlimeState.Smoke);
        }

        private void DrawBig()
        {
            float reveal;
            var scale = 1f;
            switch (_state)
            {
                case SlimeState.Big:
                    // 剛聚回來：從小長回來
                    var grow = _config.regrowSeconds > 0f ? Mathf.Clamp01(_stateTime / _config.regrowSeconds) : 1f;
                    scale = Mathf.Lerp(_config.regrowFrom, 1f, grow * grow * (3f - 2f * grow));
                    reveal = 1f;
                    break;
                case SlimeState.Smoke:
                    // 化煙的頭 0.3 秒大泡泡縮掉
                    reveal = 1f - Mathf.Clamp01(_stateTime / 0.3f);
                    scale = Mathf.Lerp(1f, 0.6f, 1f - reveal);
                    break;
                default:
                    reveal = 0f;
                    break;
            }

            reveal *= _visibleFade * _trackFade;
            _bigRenderer.enabled = reveal > 0.001f;
            if (!_bigRenderer.enabled)
            {
                return;
            }

            // 沿兩手方向被手掌壓扁，另外兩個方向稍微鼓起（像被夾住）
            var d = _diameter * scale;
            var along = Mathf.Min(d, _palmDistance * _config.squashFactor);
            along = Mathf.Max(along, d * 0.35f);
            var bulge = Mathf.Min(Mathf.Sqrt(d / Mathf.Max(along, 1e-4f)), 1.4f);
            _big.SetPositionAndRotation(_center, Quaternion.LookRotation(_axis, Vector3.up));
            _big.localScale = new Vector3(d * bulge, d * bulge, along) / _modelDiameter;
            SetReveal(_bigRenderer, reveal);
        }

        private void DrawBubbles(float dt)
        {
            var show = _state == SlimeState.Burst || _state == SlimeState.Gathering;
            var t = Time.time;
            var gather = _state == SlimeState.Gathering && _config.regatherSeconds > 0f
                ? Mathf.Clamp01(_stateTime / _config.regatherSeconds)
                : 0f;
            var ease = gather * gather * (3f - 2f * gather);
            for (var i = 0; i < _bubbles.Length; i++)
            {
                ref var b = ref _bubbles[i];
                if (_state == SlimeState.Burst)
                {
                    b.velocity *= Mathf.Exp(-_config.bubbleDrag * dt);
                    b.position += (b.velocity + Vector3.up * _config.bubbleRise) * dt;
                    var off = b.position - _center;
                    if (off.magnitude > _config.bubbleMaxDistance)
                    {
                        b.position = _center + off.normalized * _config.bubbleMaxDistance;
                    }
                }
                else if (_state == SlimeState.Gathering)
                {
                    b.position = Vector3.Lerp(b.gatherFrom, _center, ease);
                }

                var wobble = new Vector3(Mathf.Sin(t * 1.7f + b.seed), Mathf.Sin(t * 1.3f + b.seed * 2.1f), Mathf.Sin(t * 1.1f + b.seed * 3.3f))
                             * _config.bubbleWander;
                var r = _bubbleRenderers[i];
                // 破掉的頭 0.15 秒從小變大；聚回來最後 30% 縮小併進大泡泡
                var pop = _state == SlimeState.Burst ? Mathf.Clamp01(_stateTime / 0.15f) : 1f;
                var merge = _state == SlimeState.Gathering ? 1f - Mathf.InverseLerp(0.7f, 1f, gather) : 1f;
                var reveal = show ? _visibleFade * pop * merge : 0f;
                r.enabled = reveal > 0.001f;
                if (!r.enabled)
                {
                    continue;
                }
                var view = _bubbleViews[i];
                view.position = b.position + wobble * (1f - ease);
                view.localScale = Vector3.one * (b.diameter * Mathf.Lerp(0.4f, 1f, Mathf.Min(pop, merge)) / _modelDiameter);
                SetReveal(r, reveal);
            }
        }

        private void DrawSmoke(float dt)
        {
            if (_smokeTime < 0f || smokeMaterial == null)
            {
                _smokeRenderer.enabled = false;
                return;
            }

            _smokeTime += dt;
            var life = _config.smokeSeconds > 0f ? _smokeTime / _config.smokeSeconds : 1f;
            if (life >= 1f)
            {
                _smokeTime = -1f;
                _smokeRenderer.enabled = false;
                return;
            }

            var cam = HandThreads.ViewOverride != null ? HandThreads.ViewOverride : Camera.main;
            if (cam == null)
            {
                return;
            }

            _sv.Clear(); _sc.Clear(); _su.Clear(); _sl.Clear(); _st.Clear();
            var right = cam.transform.right;
            var up = cam.transform.up;
            var size = Mathf.Lerp(_config.smokePuffSizeStart, _config.smokePuffSizeEnd, Mathf.Sqrt(life));
            // 煙一開始濃、後面慢慢散掉
            var alpha = _config.smokeAlpha * Mathf.Clamp01(life / 0.08f) * (1f - life * life);
            var c = new Color(_config.smokeColor.r, _config.smokeColor.g, _config.smokeColor.b, alpha);
            for (var i = 0; i < _puffs.Length; i++)
            {
                ref var p = ref _puffs[i];
                p.velocity *= Mathf.Exp(-0.8f * dt);
                p.position += p.velocity * dt;
                var h = size * Mathf.Lerp(0.7f, 1.2f, p.seed) * 0.5f;
                var ang = p.seed * 6.28f + life * (p.seed - 0.5f) * 2f;
                var cs = Mathf.Cos(ang);
                var sn = Mathf.Sin(ang);
                var rr = right * cs + up * sn;
                var uu = -right * sn + up * cs;
                var b = _sv.Count;
                _sv.Add(p.position + (-rr - uu) * h);
                _sv.Add(p.position + (rr - uu) * h);
                _sv.Add(p.position + (rr + uu) * h);
                _sv.Add(p.position + (-rr + uu) * h);
                for (var k = 0; k < 4; k++)
                {
                    _sc.Add(c);
                    _sl.Add(new Vector2(life, p.seed));
                }
                _su.Add(new Vector2(0, 0)); _su.Add(new Vector2(1, 0)); _su.Add(new Vector2(1, 1)); _su.Add(new Vector2(0, 1));
                _st.Add(b); _st.Add(b + 2); _st.Add(b + 1);
                _st.Add(b); _st.Add(b + 3); _st.Add(b + 2);
            }

            _smokeRenderer.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _smokeMesh.Clear();
            _smokeMesh.SetVertices(_sv);
            _smokeMesh.SetColors(_sc);
            _smokeMesh.SetUVs(0, _su);
            _smokeMesh.SetUVs(1, _sl);
            _smokeMesh.SetTriangles(_st, 0, false);
            _smokeMesh.RecalculateBounds();
            _smokeRenderer.enabled = true;
        }

        private void SetReveal(Renderer r, float reveal)
        {
            r.GetPropertyBlock(_block);
            _block.SetFloat(RevealId, reveal);
            r.SetPropertyBlock(_block);
        }
    }
}
