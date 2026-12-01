using System;
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using NTT.Body;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class AvatarRevealConfig
    {
        // CUE4→5 分身顯現：從第幾秒開始、現身動畫播幾秒（美術 AvatarTornado 原長 159 格 / 24fps = 6.625 秒）
        public int revealCue = 4;
        public float revealStartSeconds = 2f;
        public float revealSeconds = 6.625f;

        // 之後這些 CUE 維持顯示（文字身體，包覆布條已散開）
        public int[] visibleCues = { 5, 6, 7 };

        // 使用者指示（2026-11-15）：美術「文字人現身」動畫（布條繞開＋腳下文字龍捲風）只給表演者；
        // 體驗者的分身（同一個文字人模型）在同一段時間從腳下溶解出現
        public bool performerUsesWrapReveal = true;

        // 使用者指示（2026-11-15）：體驗者的分身只留雙手（貼圖一樣是文字人）。網格是從文字人模型切出來的
        // Assets/Content/Meshes/TextPerson_HandsOnly.asset，掛在 Avatar_TextPerson.prefab 的 HandsOnly 物件上
        public bool experiencerHandsOnly = true;
        public string handsOnlyRendererName = "HandsOnly";

        // 現身完成後包覆布條要不要留在身上（使用者選：不留）
        public bool keepRibbons = false;

        // 腳下文字龍捲風（YOU / ME / IT 碎片）：只在現身動畫期間冒出，之後停止冒出、讓已有的碎片自然淡掉
        public bool footVortex = true;

        // 體驗者合掌（= Server 推進到 CUE8）後跟繭一起溶解消失（使用者選：沿用溶解）
        public int fadeOutCue = 8;
        public float fadeOutStartSeconds = 0f;
        public float fadeOutSeconds = 4f;

        // 溶解（CUE8 消失、追蹤不穩時淡入淡出）從腳下往上（中心在骨盆正下方的地面），擴散到多高算完成（公尺）
        public float revealHeightMeters = 2f;
        public float edgeNoise = 0.3f;
        public float noiseScale = 3f;

        // 雙方都看得到自己的分身與對方的分身（doc/01 第五節 CUE4→5「同」）
        public bool showOwnBody = true;
        public bool showOtherBody = true;

        // 找不到 MRUK 地板時，用「骨盆高度 - 這個值」當地面
        public float fallbackHipsHeightMeters = 1f;

        // 診斷用（2026-11-15 體驗者分身不在自己身上）：每隔這麼多秒在 log（adb logcat -s Unity）印出
        // 真實頭的位置、Body Tracking 身體的頭／骨盆、文字人的頭／骨盆，看偏移出在哪一段。0 = 不印
        public float debugLogIntervalSeconds = 2f;

        // 沒偵測到身體或任一隻手時分身不顯示（使用者指示：不然追蹤不穩時會閃、跑到奇怪的位置）。
        // 沒偵測到持續多久才藏、恢復後要穩定多久才再出現（避免一閃一閃），以及淡入淡出秒數
        public bool requireHandsTracked = true;

        // 使用者指示（2026-11-14）：分身出現後不要因為追蹤不到就消失，停在最後的姿勢。
        // false = 第一次偵測到之後就一直顯示；true = 回到原本「沒偵測到就淡出隱藏」
        public bool hideWhenTrackingLost = false;
        public float trackingLostHideDelaySeconds = 0.2f;
        public float trackingRegainShowDelaySeconds = 0.5f;
        public float trackingFadeSeconds = 0.3f;

        // 對方身體資料沒進來時，要不要用 T-pose 站在對方頭下方代替（使用者指示：不要，沒偵測到就不顯示）
        public bool fallbackTPoseWhenNoBody = false;
    }

    /// <summary>
    /// CUE4→5 分身顯現（doc/06 第三節）：雙方 avatar 以美術的「文字人現身」動畫出現（布條像木乃伊一樣繞開、露出文字身體，
    /// 腳下有文字龍捲風），CUE5–7 維持文字身體，CUE8 開頭跟繭一起溶解消失（doc/06 CUE7→8）。
    /// 兩台頭盔都顯示自己的與對方的分身（表演者頭盔照規則半透明）。
    ///
    /// 使用者指示（2026-11-15）：分身直接就是 Body Tracking 角色本身（BodyTrackingSync 兩個角色都是文字人模型
    /// NetworkedAvatar_TextPerson，Movement SDK 直接綁定），不再另外生成文字人、每幀複製姿勢（複製會因兩個模型比例不同而偏移）。
    /// 這裡只管文字人自己的網格（boss／Mummy_Ribbons）：表演者用美術 AvatarWrapPlayer 的進度（跟 CUE 已過時間對齊），
    /// 體驗者同一段時間從腳下溶解出現；CUE8 消失與追蹤不穩時的淡入淡出用 NTT/Dissolve（貼同一張文字貼圖）。
    /// SCENE1 波形 avatar 用的是同一個角色上的另一個網格（WaveBody），由 PerformerWaveformAvatar 管。
    /// 追蹤判斷：自己的身體看 Movement SDK 的 IsPoseValid＋本機雙手追蹤；對方的身體看有沒有收到 /body＋/pose 的雙手追蹤旗標。
    /// 沒偵測到就淡出隱藏（有緩衝，不會一閃一閃）。
    /// </summary>
    [DefaultExecutionOrder(10002)]
    public sealed class AvatarReveal : MonoBehaviour
    {
        public const string ConfigFileName = "avatar_reveal_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private BodyTrackingSync bodySync;

        [Tooltip("對方的頭（平滑後）：對方 Body Tracking 資料沒進來時，把對方分身以 T-pose 站在頭下方（跟 SCENE1 波形 avatar 同樣的退回方案）。")]
        [SerializeField] private RemotePoseSmoother remotePose;

        [Tooltip("本機左手追蹤狀態（判斷自己的分身要不要顯示）。")]
        [SerializeField] private OVRHand leftHand;

        [Tooltip("本機右手追蹤狀態。")]
        [SerializeField] private OVRHand rightHand;

        [Tooltip("表演者分身的前方偏移（T-pose 對齊頭下方時要扣掉它，不然會把偏移抵消）。")]
        [SerializeField] private PerformerAvatarOffset performerOffset;

        [Tooltip("溶解材質樣板（NTT/Dissolve，已設好噪聲貼圖），CUE8 消失與追蹤不穩時用。")]
        [SerializeField] private Material bodyTemplate;

        [Tooltip("溶解時身上的文字貼圖（跟文字人同一張：Assets/AvatarTornado/AvatarText.png）。")]
        [SerializeField] private Texture2D bodyTexture;

        /// <summary>目前分身的可見程度 0–1（CUE4 為現身動畫進度，給之後美術綁其他效果用）。</summary>
        public float Visibility { get; private set; }

        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int CenterId = Shader.PropertyToID("_Center");
        private static readonly int MinRadiusId = Shader.PropertyToID("_MinRadius");
        private static readonly int MaxRadiusId = Shader.PropertyToID("_MaxRadius");

        private AvatarRevealConfig _config;
        private readonly List<Body> _bodies = new();

        // 這一幀的段落狀態（Update 算好，LateUpdate 姿勢複製完再套到畫面）
        private bool _active;
        private bool _fadingOut;
        private bool _inShow;
        private float _wrapProgress;

        private sealed class Body
        {
            public GameObject Character;
            public Transform Hips;
            public bool IsRemote;
            public Meta.XR.Movement.Retargeting.MetaSourceDataProvider Provider;
            public bool TrackingShown;
            public bool EverTracked;
            public float TrackingStateSince;
            public float TrackingWeight;
            public bool Visible;

            // 文字人（就是角色本身）
            public bool IsPerformer;
            public Transform Head;
            public global::AvatarReveal.AvatarWrapPlayer Wrap;
            public SkinnedMeshRenderer[] Renderers;
            public Material[][] WrapMaterials;
            public Material[][] DissolveMaterials;
            public Material DissolveMaterial;
            public bool UsingDissolve;
            public Transform Vortex;
            public ParticleSystem[] VortexSystems;
            public bool VortexEmitting;
        }

        private void Start()
        {
            _config = ContentConfigLoader.Load<AvatarRevealConfig>(ConfigFileName);
        }

        private void OnDestroy()
        {
            foreach (var b in _bodies)
            {
                if (b.DissolveMaterial != null)
                {
                    Destroy(b.DissolveMaterial);
                }
            }
        }

        private void Update()
        {
            if (!networkClient.HasStarted || bodySync == null)
            {
                return;
            }

            if (_bodies.Count == 0)
            {
                if (bodySync.LocalCharacter == null || bodySync.RemoteCharacter == null)
                {
                    return;
                }

                if (_config.showOwnBody)
                {
                    AddBody(bodySync.LocalCharacter, false);
                }

                if (_config.showOtherBody)
                {
                    AddBody(bodySync.RemoteCharacter, true);
                }
            }

            var cue = cueClock.HasCue ? cueClock.CurrentCue : -1;
            _active = true;
            _fadingOut = false;
            _inShow = false;
            if (cue == _config.revealCue)
            {
                _wrapProgress = cueClock.Progress(_config.revealStartSeconds, _config.revealSeconds);
                Visibility = _wrapProgress;
                _active = _wrapProgress > 0f;
                _inShow = true;
            }
            else if (Array.IndexOf(_config.visibleCues, cue) >= 0)
            {
                _wrapProgress = 1f;
                Visibility = 1f;
                _inShow = true;
            }
            else if (cue == _config.fadeOutCue)
            {
                _wrapProgress = 1f;
                // CUE8 開頭先讓表演者分身放大（Cue8AvatarGrow），放大完才溶解
                Visibility = 1f - cueClock.Progress(_config.fadeOutStartSeconds + Cue8Timing.DelayFor(cue), _config.fadeOutSeconds);
                _fadingOut = true;
                _active = Visibility > 0f;
            }
            else
            {
                _wrapProgress = 0f;
                Visibility = 0f;
                _active = false;
            }

            foreach (var b in _bodies)
            {
                UpdateTracking(b);
                b.Visible = _active && b.TrackingWeight > 0f;

                // 對方的 Body Tracking 沒進來時（Movement SDK 會把角色縮放設成 0，等資料到才恢復）：
                // 預設就不顯示（UpdateTracking 已處理）；設定檔打開時才退回 T-pose 站在對方頭的正下方
                if (b.Visible && b.IsRemote && !bodySync.HasRemoteBody && remotePose != null && remotePose.HasPose)
                {
                    PlaceUnderHead(b, remotePose.Head);
                }
            }
        }

        private void LateUpdate()
        {
            // Movement SDK（Update）、mocopi 腿（10000）、表演者前移（10001）都套完之後才更新外觀
            foreach (var b in _bodies)
            {
                UpdateLook(b);
                UpdateVortex(b);
            }

            LogAlignment();
        }

        private float _nextLogTime;

        private void LogAlignment()
        {
            if (_config == null || _config.debugLogIntervalSeconds <= 0f || Time.time < _nextLogTime)
            {
                return;
            }

            _nextLogTime = Time.time + _config.debugLogIntervalSeconds;
            var cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            static string V(Vector3 v) => $"({v.x:F2},{v.y:F2},{v.z:F2})";
            static float H(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
            var eye = cam.transform.position;
            foreach (var b in _bodies)
            {
                if (b.Hips == null)
                {
                    continue;
                }

                if (b.IsRemote)
                {
                    // 對方的身體（2026-11-15 第二輪 SCENE1 表演者分身不出現：看資料有沒有進來、縮放、位置）
                    Debug.Log($"[AvatarAlign] remote cue={(cueClock.HasCue ? cueClock.CurrentCue : -1)} hasBody={bodySync.HasRemoteBody} " +
                        $"lastBodyAge={bodySync.RemoteBodyAge:F1}s scale={b.Character.transform.lossyScale.x:F2} root={V(b.Character.transform.position)} " +
                        $"hips={V(b.Hips.position)} hips-eye水平={H(b.Hips.position, eye):F2}m visible={b.Visible} " +
                        $"poseHead={(remotePose != null && remotePose.HasPose ? V(remotePose.Head.position) : "none")}");
                    continue;
                }

                var sb = new System.Text.StringBuilder("[AvatarAlign] ");
                sb.Append($"cue={(cueClock.HasCue ? cueClock.CurrentCue : -1)} valid={(b.Provider != null && b.Provider.IsPoseValid())} visible={b.Visible} ");
                sb.Append($"eye={V(eye)} ");
                if (b.Head != null)
                {
                    sb.Append($"head={V(b.Head.position)} head-eye水平={H(b.Head.position, eye):F2}m 高差={b.Head.position.y - eye.y:F2}m ");
                }

                sb.Append($"hips={V(b.Hips.position)} hips-eye水平={H(b.Hips.position, eye):F2}m root={V(b.Character.transform.position)} ");

                var ts = b.Character.transform.parent;
                if (ts != null)
                {
                    sb.Append($"parent={ts.name}@{V(ts.position)} rot={ts.eulerAngles.y:F0}");
                }

                Debug.Log(sb.ToString());
            }
        }

        private void AddBody(GameObject character, bool isRemote)
        {
            var localIsPerformer = networkClient.LocalRole == Role.Performer;
            var body = new Body
            {
                Character = character,
                IsRemote = isRemote,
                IsPerformer = isRemote ? !localIsPerformer : localIsPerformer,
                Provider = character.GetComponent<Meta.XR.Movement.Retargeting.MetaSourceDataProvider>(),
            };

            var animator = FindHumanoid(character);
            if (animator != null)
            {
                body.Hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                body.Head = animator.GetBoneTransform(HumanBodyBones.Head);
            }

            if (body.Hips == null)
            {
                foreach (var t in character.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.EndsWith("Hips", StringComparison.Ordinal))
                    {
                        body.Hips = t;
                        break;
                    }
                }
            }

            body.Wrap = character.GetComponentInChildren<global::AvatarReveal.AvatarWrapPlayer>(true);
            if (body.Wrap != null)
            {
                body.Wrap.playOnEnable = false;
                body.Wrap.keepRibbons = _config.keepRibbons;
                body.Wrap.SetProgress(0f);
            }

            // 文字龍捲風搬到獨立物件：位置跟著骨盆下方的地面，分身藏起來時碎片仍能自然淡完。只有表演者會冒
            body.Vortex = new GameObject((isRemote ? "Remote" : "Local") + "FootVortex").transform;
            body.Vortex.SetParent(transform, false);
            var systems = new List<ParticleSystem>();
            foreach (var ps in character.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.transform.SetParent(body.Vortex, false);
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                systems.Add(ps);
            }

            body.VortexSystems = systems.ToArray();

            // 只管文字人自己的網格（boss／布條）；SCENE1 的波形身體（材質有 _visible）交給 PerformerWaveformAvatar
            // 使用者指示（2026-11-15）：體驗者的分身只留雙手（文字人模型預先切好的 HandsOnly 網格，同一套骨架與文字貼圖），
            // 表演者維持全身。HandsOnly 平常關著，只有體驗者的分身用它、改關掉全身網格
            var handsOnly = !body.IsPerformer && _config.experiencerHandsOnly;
            var renderers = new List<SkinnedMeshRenderer>();
            foreach (var r in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.sharedMaterial != null && r.sharedMaterial.HasProperty("_visible"))
                {
                    continue;
                }

                var isHandsMesh = r.name == _config.handsOnlyRendererName;
                if (isHandsMesh != handsOnly && !IsRibbon(r))
                {
                    r.enabled = false;
                    continue;
                }

                renderers.Add(r);
            }

            body.Renderers = renderers.ToArray();
            body.WrapMaterials = new Material[body.Renderers.Length][];
            body.DissolveMaterials = new Material[body.Renderers.Length][];
            if (bodyTemplate != null)
            {
                body.DissolveMaterial = new Material(bodyTemplate) { name = character.name + "_Dissolve" };
                if (bodyTexture != null)
                {
                    body.DissolveMaterial.SetTexture("_BaseMap", bodyTexture);
                }

                body.DissolveMaterial.SetFloat("_RadialWeight", 1f);
                body.DissolveMaterial.SetFloat("_EdgeNoise", _config.edgeNoise);
                body.DissolveMaterial.SetFloat("_NoiseScale", _config.noiseScale);
                body.DissolveMaterial.SetFloat(MinRadiusId, 0f);
                body.DissolveMaterial.SetFloat(MaxRadiusId, _config.revealHeightMeters);
            }

            for (var i = 0; i < body.Renderers.Length; i++)
            {
                var r = body.Renderers[i];
                r.updateWhenOffscreen = true;
                r.enabled = false;
                body.WrapMaterials[i] = r.sharedMaterials;
                var mats = new Material[body.WrapMaterials[i].Length];
                for (var j = 0; j < mats.Length; j++)
                {
                    mats[j] = body.DissolveMaterial != null ? body.DissolveMaterial : body.WrapMaterials[i][j];
                }

                body.DissolveMaterials[i] = mats;
            }

            _bodies.Add(body);
        }

        private static Animator FindHumanoid(GameObject root)
        {
            foreach (var a in root.GetComponentsInChildren<Animator>(true))
            {
                if (a.avatar != null && a.avatar.isHuman && a.avatar.isValid)
                {
                    return a;
                }
            }

            return null;
        }

        private void UpdateLook(Body b)
        {
            if (!b.Visible)
            {
                foreach (var r in b.Renderers)
                {
                    if (r.enabled) r.enabled = false;
                }

                return;
            }

            // 表演者：現身動畫用美術的布條材質；CUE8 消失或追蹤不穩（淡入淡出中）換成溶解材質。
            // 體驗者：一律溶解材質（CUE4 現身期間從腳下溶解出現）
            var wrapReveal = b.IsPerformer && _config.performerUsesWrapReveal && b.Wrap != null;
            var useDissolve = (!wrapReveal || _fadingOut || b.TrackingWeight < 1f) && b.DissolveMaterial != null;
            if (useDissolve != b.UsingDissolve)
            {
                b.UsingDissolve = useDissolve;
                for (var i = 0; i < b.Renderers.Length; i++)
                {
                    b.Renderers[i].sharedMaterials = useDissolve ? b.DissolveMaterials[i] : b.WrapMaterials[i];
                }
            }

            if (useDissolve)
            {
                float reveal;
                if (_fadingOut)
                {
                    reveal = Visibility;
                }
                else if (wrapReveal)
                {
                    // 表演者現身動畫還沒播完就失去追蹤：整個藏起來（不在半途換成另一種外觀）
                    reveal = _wrapProgress >= 1f ? 1f : 0f;
                }
                else
                {
                    reveal = _wrapProgress;
                }

                var hips = b.Hips != null ? b.Hips.position : b.Character.transform.position;
                var floorY = FloorY(hips.y - _config.fallbackHipsHeightMeters);
                b.DissolveMaterial.SetVector(CenterId, new Vector3(hips.x, floorY, hips.z));
                b.DissolveMaterial.SetFloat(RevealId, reveal * b.TrackingWeight);
                foreach (var r in b.Renderers)
                {
                    // 布條只屬於表演者的現身動畫，溶解時不畫
                    var on = !IsRibbon(r);
                    if (r.enabled != on) r.enabled = on;
                }
            }
            else
            {
                // 會依進度自己開關布條（播完就關，除非 keepRibbons）；身體網格這裡打開
                b.Wrap.SetProgress(_wrapProgress);
                foreach (var r in b.Renderers)
                {
                    if (!IsRibbon(r) && !r.enabled) r.enabled = true;
                }
            }
        }

        private static bool IsRibbon(Renderer r) => r.name.Contains("Mummy");

        private void UpdateVortex(Body b)
        {
            if (b.VortexSystems.Length == 0)
            {
                return;
            }

            var emit = _config.footVortex && b.IsPerformer && b.Visible && !b.UsingDissolve && _wrapProgress > 0f && _wrapProgress < 1f;
            if (emit != b.VortexEmitting)
            {
                b.VortexEmitting = emit;
                foreach (var ps in b.VortexSystems)
                {
                    if (emit)
                    {
                        ps.Play(true);
                    }
                    else
                    {
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    }
                }
            }

            // 離開分身的段落（例如重置回演出前）就把殘留碎片清掉
            if (!_inShow && !_fadingOut)
            {
                foreach (var ps in b.VortexSystems)
                {
                    if (ps.particleCount > 0)
                    {
                        ps.Clear(true);
                    }
                }

                return;
            }

            if (b.Visible)
            {
                var hips = b.Hips != null ? b.Hips.position : b.Character.transform.position;
                b.Vortex.SetPositionAndRotation(
                    new Vector3(hips.x, FloorY(hips.y - _config.fallbackHipsHeightMeters), hips.z), Quaternion.identity);
            }
        }

        /// <summary>追蹤狀態加緩衝：沒偵測到持續一段時間才藏、恢復穩定一段時間才顯示，再淡入淡出。</summary>
        private void UpdateTracking(Body b)
        {
            var tracked = IsTracked(b);
            if (tracked != b.TrackingShown)
            {
                var delay = tracked ? _config.trackingRegainShowDelaySeconds : _config.trackingLostHideDelaySeconds;
                if (Time.time - b.TrackingStateSince >= delay)
                {
                    b.TrackingShown = tracked;
                }
            }
            else
            {
                b.TrackingStateSince = Time.time;
            }

            var step = _config.trackingFadeSeconds > 0f ? Time.deltaTime / _config.trackingFadeSeconds : 1f;
            b.TrackingWeight = Mathf.MoveTowards(b.TrackingWeight, b.TrackingShown ? 1f : 0f, step);
        }

        /// <summary>這個分身目前有沒有偵測到身體（以及雙手）。</summary>
        private bool IsTracked(Body b)
        {
            bool bodyOk, handsOk;
            if (b.IsRemote)
            {
                bodyOk = bodySync.HasRemoteBody ||
                    (_config.fallbackTPoseWhenNoBody && remotePose != null && remotePose.HasPose);
                handsOk = remotePose != null && remotePose.HasPose && remotePose.LeftHandTracked && remotePose.RightHandTracked;
            }
            else
            {
                bodyOk = b.Provider != null && b.Provider.IsPoseValid();
                handsOk = (leftHand == null || leftHand.IsTracked) && (rightHand == null || rightHand.IsTracked);
            }

            var tracked = bodyOk && (!_config.requireHandsTracked || handsOk);
            if (tracked)
            {
                b.EverTracked = true;
            }

            // 不因追蹤遺失而隱藏：第一次偵測到之後就一直顯示（停在最後的姿勢）
            return _config.hideWhenTrackingLost ? tracked : b.EverTracked;
        }

        private void PlaceUnderHead(Body b, Transform head)
        {
            var root = b.Character.transform;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            var rotation = forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
            root.SetPositionAndRotation(new Vector3(head.position.x, FloorY(head.position.y - 1.6f), head.position.z), rotation);
            root.localScale = Vector3.one;

            // 美術 prefab 人體不在根節點正中，用骨盆對齊到頭的正下方
            if (b.Hips != null)
            {
                var offset = b.Hips.position - root.position;
                if (performerOffset != null && performerOffset.Character == b.Character)
                {
                    offset -= performerOffset.CurrentOffset;
                }

                root.position -= new Vector3(offset.x, 0f, offset.z);
            }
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
