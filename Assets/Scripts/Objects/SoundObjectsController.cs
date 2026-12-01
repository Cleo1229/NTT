using System;
using System.Collections.Generic;
using NTT.Calibration;
using NTT.Cue;
using NTT.Hands;
using NTT.Network;
using UnityEngine;

namespace NTT.Objects
{
    /// <summary>
    /// 對應 docs/04 第三節第 2 小節（SCENE2 物件互動）跟第四節第 2 小節的抓取/重新打開：
    /// 依 /object/state 顯示物件（兩種角色都顯示,位置/是否靜音完全信任 Server)；
    /// 表演者端用波形圓環搬移物件，抓著時送 /object/move，抓到已靜音物件時先送一次 /event object_reopen。
    /// 體驗者怎麼把物件靜音（盤點確認：靠近物件後雙手合起）是內容層 ObjectSounds 判斷，
    /// 透過 <see cref="RequestMute"/> 送 /event object_touch；這裡不再畫連線、不再偵測碰觸。
    ///
    /// 物件只在設定檔列出的 CUE 顯示（SCENE2 起），互動（碰觸靜音/搬移/重新打開）要到
    /// SCENE3（CUE6→7）才生效。
    ///
    /// 表演者搬移（盤點確認，取代原本的「手靠近＋捏合」）：
    /// - 物件在波形圓環的視線範圍內，手移進圓環（停留觸發）→ 物件飛到那隻手上，跟著手走。
    /// - 拿著物件時，那隻手再進一次圓環 → 物件離開手，停在當下的位置。
    /// - 圓環內沒有物件、手上也沒拿東西時，圓環照原本切換波形。
    ///
    /// 外觀：美術的幾何物件（Geometric Objects Variant prefab 的 01–05，id 依序對應，材質沿用美術的 DeformableObject），
    /// 像星球一樣緩慢自轉；靜音時變暗。沒指定模型組時退回單一模型（Star＋Twinkle），再沒有就用方塊佔位。
    /// 階層：根節點（位置 = Server / 搬移，距離判定用這個）→ Float（內容層的視覺位移，例如浮在海上）→ Spin（傾斜的自轉軸）
    /// → Rotor（自轉）→ 模型。美術模型上的 SeaFloater 會被移除（漂浮改由內容層 SeaVisual 透過 SetVisualOffset 處理）。
    /// </summary>
    public sealed class SoundObjectsController : MonoBehaviour
    {
        [Tooltip("訂閱 ObjectStateReceived、送互動事件的對象。")]
        [SerializeField] private NetworkClient networkClient;

        [Tooltip("本機世界座標 ↔ 錨點座標系的轉換來源。")]
        [SerializeField] private CalibrationService calibrationService;

        [Tooltip("判斷顯示與互動的 CUE 來源（互動要到 SCENE3=CUE6→7 才啟用)。")]
        [SerializeField] private CueDirector cueDirector;

        [Tooltip("左手位置來源,用 OVRCameraRig 的 LeftHandAnchorDetached。")]
        [SerializeField] private Transform leftHandAnchor;

        [Tooltip("右手位置來源,用 OVRCameraRig 的 RightHandAnchorDetached。")]
        [SerializeField] private Transform rightHandAnchor;

        [Tooltip("表演者的波形圓環（搬移物件用同一個圓環）。")]
        [SerializeField] private PerformerGestureRing gestureRing;

        [Tooltip("物件模型組（Assets/Geometric Objects Variant.prefab），依設定檔 modelChildNames 取子物件。")]
        [SerializeField] private GameObject objectModelSet;

        [Tooltip("沒有模型組時用的單一模型（Assets/ART/models/Star.fbx）。都沒指定就用方塊佔位。")]
        [SerializeField] private GameObject objectModel;

        [Tooltip("物件發光材質（Assets/ART/Materials/Twinkle.mat），共用不複製，亮度用 MaterialPropertyBlock 改。")]
        [SerializeField] private Material objectGlowMaterial;

        [Tooltip("發光材質上控制亮度的屬性名稱。")]
        [SerializeField] private string brightnessProperty = "_Brightness";

        [Tooltip("送出靜音請求時亮一下的時間（秒），只是本地回饋，靜音狀態仍以 Server 為準。")]
        [SerializeField] private float muteFlashSeconds = 0.15f;


        // SCENE3（CUE6→7）開始才啟用互動；之前的 CUE 索引都視為未啟用。
        private const int InteractionStartCue = 6;

        private SoundObjectsConfig _config;
        private readonly Dictionary<int, ObjectView> _objects = new();
        private MaterialPropertyBlock _block;
        private int _brightnessId;
        private int _colorId;
        private Color _baseColor = Color.white;
        private static readonly int TwinkleSpeedId = Shader.PropertyToID("_TwinkleSpeed");
        private static readonly int TwinkleDepthId = Shader.PropertyToID("_TwinkleDepth");
        private static readonly int MinBrightnessId = Shader.PropertyToID("_MinBrightness");
        private readonly Dictionary<GameObject, float> _modelDiameters = new();
        private bool _overrideRegistered;
        private bool _interactionEnabled;
        private bool _visible;

        // 畫面上的顯示（含進場／退場溶解期間）與溶解程度 1 = 完整、0 = 消失
        private bool _renderVisible;
        private float _reveal;
        private int _timeCue = -1;
        private float _cueTime;
        private float _lastServerElapsed = -1f;
        private static readonly int DissolveRevealId = Shader.PropertyToID("_DissolveReveal");
        private static readonly int DissolveNoiseScaleId = Shader.PropertyToID("_DissolveNoiseScale");
        private static readonly int DissolveEdgeWidthId = Shader.PropertyToID("_DissolveEdgeWidth");
        private static readonly int DissolveEdgeColorId = Shader.PropertyToID("_DissolveEdgeColor");

        private readonly GrabState _leftGrab = new();
        private readonly GrabState _rightGrab = new();

        private void Start()
        {
            _config = SoundObjectsConfigLoader.Load();
            _block = new MaterialPropertyBlock();
            _brightnessId = Shader.PropertyToID(brightnessProperty);
            _colorId = Shader.PropertyToID("_Color");
            if (objectGlowMaterial != null && objectGlowMaterial.HasProperty(_colorId))
            {
                _baseColor = objectGlowMaterial.GetColor(_colorId);
            }
        }

        private void OnEnable() => networkClient.ObjectStateReceived += OnObjectStateReceived;

        private void OnDisable()
        {
            networkClient.ObjectStateReceived -= OnObjectStateReceived;
            if (_overrideRegistered && gestureRing != null)
            {
                gestureRing.TriggerOverride = null;
                _overrideRegistered = false;
            }
        }

        private void Update()
        {
            if (!networkClient.HasStarted)
            {
                return;
            }

            var hasCue = cueDirector != null && cueDirector.HasReceivedCueState;
            _visible = hasCue && Array.IndexOf(_config.visibleCues, cueDirector.CurrentCue) >= 0;
            _interactionEnabled = _visible && cueDirector.CurrentCue >= InteractionStartCue;
            UpdateReveal(hasCue);

            UpdateVisuals();

            if (networkClient.LocalRole == Role.Performer)
            {
                if (!_overrideRegistered && gestureRing != null)
                {
                    gestureRing.TriggerOverride = OnRingTriggered;
                    _overrideRegistered = true;
                }

                if (!_interactionEnabled)
                {
                    _leftGrab.GrabbedId = null;
                    _rightGrab.GrabbedId = null;
                }

                UpdateHeld(leftHandAnchor, _leftGrab);
                UpdateHeld(rightHandAnchor, _rightGrab);
            }
        }

        // ---------- 接收 /object/state ----------

        private void OnObjectStateReceived(int id, Vector3 anchorPosition, string hand, bool muted)
        {
            if (!_objects.TryGetValue(id, out var view))
            {
                view = CreateObjectView(id);
            }

            view.ConnectedHand = hand;
            view.Muted = muted;

            // 正在被本機表演者拿著的物件，位置由搬移邏輯每幀直接驅動（本地樂觀更新)，
            // 不要被這裡的 Server 回報蓋過去,否則會跟手的移動打架、看起來一直在抖。
            var isLocallyHeld = (_leftGrab.GrabbedId == id) || (_rightGrab.GrabbedId == id);
            if (!isLocallyHeld)
            {
                view.Marker.position = calibrationService.AnchorSpaceToWorld(anchorPosition);
            }
        }

        private ObjectView CreateObjectView(int id)
        {
            var root = new GameObject($"SoundObject_{id}").transform;
            root.SetParent(transform, false);

            // 自轉的部分放在子物件：根節點的位置由 Server/搬移驅動，子物件只管轉
            var spin = new GameObject("Spin").transform;
            spin.SetParent(root, false);
            var rng = new System.Random(id);
            var tiltAxis = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f) * Vector3.forward;
            spin.localRotation = Quaternion.AngleAxis(_config.spinAxisTiltDegrees, tiltAxis);

            var floatNode = new GameObject("Float").transform;
            floatNode.SetParent(root, false);
            spin.SetParent(floatNode, false);
            var rotor = new GameObject("Rotor").transform;
            rotor.SetParent(spin, false);

            var model = PickModel(id);
            var fromSet = model != null && model != objectModel;
            GameObject visual;
            if (model != null)
            {
                visual = Instantiate(model, rotor, false);
                visual.transform.localPosition = Vector3.zero;
                if (!(fromSet && _config.keepModelSize))
                {
                    var diameter = (fromSet ? _config.artModelDiameterMeters : _config.objectDiameterMeters) * _config.sizeScale;
                    visual.transform.localScale = Vector3.one * (diameter / MeasureModelDiameter(model));
                }

                PrepareArtModel(visual);
                // 手指絲線在物件周圍的落點半徑是世界公尺（ModulatableObject.autoAnchorRadius），不會跟著縮放，
                // 要照模型縮放的比例一起縮，線才會接在物件上而不是停在旁邊的空中
                var authored = model.transform.localScale.x;
                var factor = authored > 1e-5f ? visual.transform.localScale.x / authored : 1f;
                foreach (var modulatable in visual.GetComponentsInChildren<ModulatableObject>(true))
                {
                    modulatable.autoAnchorRadius *= factor;
                }
            }
            else
            {
                // PLACEHOLDER: 聲音物件模型
                visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                visual.transform.SetParent(rotor, false);
                visual.transform.localScale = Vector3.one * (_config.objectDiameterMeters * _config.sizeScale);
                Destroy(visual.GetComponent<Collider>());
            }

            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                if (objectGlowMaterial != null && !(fromSet && _config.keepModelMaterials))
                {
                    r.sharedMaterial = objectGlowMaterial;
                }

                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r is SkinnedMeshRenderer skinned)
                {
                    // 美術模型有 Blend Shape 動畫，包圍盒不準時從某些角度會被剔除
                    skinned.updateWhenOffscreen = true;
                }
            }

            var view = new ObjectView
            {
                Id = id,
                Marker = root,
                Float = floatNode,
                Rotor = rotor,
                Renderers = renderers,
                GlowParts = GlowParts(renderers, out var glowScales),
                GlowScales = glowScales,
                BaseColors = BaseColors(renderers),
                Modulatable = visual.GetComponentInChildren<ModulatableObject>(true),
                SpinPhase = (float)rng.NextDouble() * 360f,
            };

            if (_config.pointLight)
            {
                // 掛在 Float 底下：海把物件往上托時燈跟著一起；不跟著自轉
                var lightGo = new GameObject("PointLight");
                lightGo.transform.SetParent(floatNode, false);
                lightGo.transform.localPosition = _config.pointLightOffset;
                var pl = lightGo.AddComponent<Light>();
                pl.type = LightType.Point;
                pl.range = _config.pointLightRange;
                pl.color = _config.pointLightColor;
                pl.intensity = 0f;
                pl.shadows = LightShadows.None;
                pl.renderMode = LightRenderMode.ForcePixel;
                pl.enabled = false;
                view.PointLight = pl;
            }
            root.gameObject.SetActive(_renderVisible);
            _objects[id] = view;
            return view;
        }

        private void UpdateVisuals()
        {
            foreach (var view in _objects.Values)
            {
                if (view.Marker.gameObject.activeSelf != _renderVisible)
                {
                    view.Marker.gameObject.SetActive(_renderVisible);
                }

                if (!_renderVisible)
                {
                    continue;
                }

                // 像星球一樣繞（傾斜的）自轉軸緩慢自轉
                view.SpinPhase += _config.spinDegreesPerSecond * Time.deltaTime;
                view.Rotor.localRotation = Quaternion.AngleAxis(view.SpinPhase, Vector3.up);

                // 溶解中：發光網格跟著從中心長出來；完整後還原一次（之後交給美術的腳本）
                if (_reveal < 1f || view.GlowScaled)
                {
                    var k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.9f, _reveal));
                    for (var g = 0; g < view.GlowParts.Length; g++)
                    {
                        view.GlowParts[g].localScale = view.GlowScales[g] * k;
                    }

                    view.GlowScaled = _reveal < 1f;
                }

                // 點光源跟著溶解淡入淡出（SmoothStep 讓開頭結尾不會突然亮/暗）
                if (view.PointLight != null)
                {
                    var li = _config.pointLightIntensity * Mathf.SmoothStep(0f, 1f, _reveal);
                    view.PointLight.intensity = li;
                    var on = li > 0.001f;
                    if (view.PointLight.enabled != on)
                    {
                        view.PointLight.enabled = on;
                    }
                }

                var brightness = Time.time < view.FlashUntil
                    ? _config.brightnessFlash
                    : view.Muted ? _config.brightnessMuted : _config.brightnessOpen;
                // 內容層的高亮（體驗者正在控制這個物件的音量）：顏色與亮度往高亮值混
                brightness = Mathf.Lerp(brightness, view.HighlightBrightness, view.HighlightWeight);
                for (var i = 0; i < view.Renderers.Length; i++)
                {
                    var r = view.Renderers[i];
                    var materials = r.sharedMaterials;
                    for (var m = 0; m < materials.Length; m++)
                    {
                        var material = materials[m];
                        if (material == null)
                        {
                            continue;
                        }

                        // 用每個材質格各自的 PropertyBlock（美術的 ModulatableShaderDriver 也是這樣寫，兩邊才不會互相蓋掉）
                        r.GetPropertyBlock(_block, m);
                        var color = Color.Lerp(view.BaseColors[i][m], view.HighlightColor, view.HighlightWeight);
                        if (material.HasProperty(DissolveRevealId))
                        {
                            _block.SetFloat(DissolveRevealId, _reveal);
                            _block.SetFloat(DissolveNoiseScaleId, _config.dissolveNoiseScale);
                            _block.SetFloat(DissolveEdgeWidthId, _config.dissolveEdgeWidth);
                            _block.SetColor(DissolveEdgeColorId, _config.dissolveEdgeColor);
                        }

                        if (material.HasProperty(_brightnessId))
                        {
                            // 沒有溶解的發光材質（Twinkle，例如 02 裡面的光球）：亮度跟著溶解一起淡
                            _block.SetFloat(_brightnessId, material.HasProperty(DissolveRevealId) ? brightness : brightness * _reveal);
                            _block.SetColor(_colorId, color);
                            _block.SetFloat(TwinkleSpeedId, _config.twinkleSpeed);
                            _block.SetFloat(TwinkleDepthId, _config.twinkleDepth);
                            _block.SetFloat(MinBrightnessId, _config.twinkleMinBrightness);
                        }
                        else if (material.HasProperty(_colorId))
                        {
                            // 沒有 _Brightness 的材質（DeformableObject）：亮度乘在顏色上
                            var k = _config.brightnessOpen > 0f ? brightness / _config.brightnessOpen : 1f;
                            k = Mathf.Min(k, _config.colorBrightnessMax);
                            _block.SetColor(_colorId, new Color(color.r * k, color.g * k, color.b * k, color.a));
                        }

                        r.SetPropertyBlock(_block, m);
                    }
                }
            }
        }

        private static Transform[] GlowParts(Renderer[] renderers, out Vector3[] scales)
        {
            var parts = new List<Transform>();
            foreach (var r in renderers)
            {
                var dissolves = false;
                foreach (var m in r.sharedMaterials)
                {
                    if (m != null && m.HasProperty(DissolveRevealId))
                    {
                        dissolves = true;
                        break;
                    }
                }

                if (!dissolves)
                {
                    parts.Add(r.transform);
                }
            }

            scales = new Vector3[parts.Count];
            for (var i = 0; i < parts.Count; i++)
            {
                scales[i] = parts[i].localScale;
            }

            return parts.ToArray();
        }

        /// <summary>
        /// 進場／退場溶解。CueDirector 的已過時間只在收到 /cue/state 時更新，這裡用本機時間補在中間（差太多才對回去），溶解才會平順。
        /// </summary>
        private void UpdateReveal(bool hasCue)
        {
            if (!hasCue)
            {
                _renderVisible = false;
                _reveal = 0f;
                return;
            }

            var cue = cueDirector.CurrentCue;
            var serverElapsed = cueDirector.Elapsed;
            if (cue != _timeCue)
            {
                _timeCue = cue;
                _cueTime = serverElapsed;
            }
            else if (!Mathf.Approximately(serverElapsed, _lastServerElapsed))
            {
                // 收到新的時間：差超過 0.3 秒（跳段、暫停後）就對回去，否則維持本機推進
                if (Mathf.Abs(serverElapsed - _cueTime) > 0.3f)
                {
                    _cueTime = serverElapsed;
                }
            }
            else
            {
                // 伺服器時間沒動：在走就本機推進；停住（暫停）時最多比伺服器多 0.3 秒
                _cueTime = Mathf.Min(_cueTime + Time.deltaTime, serverElapsed + 0.3f);
            }

            _lastServerElapsed = serverElapsed;

            float Progress(float start, float length) =>
                length <= 0f ? (_cueTime >= start ? 1f : 0f) : Mathf.Clamp01((_cueTime - start) / length);

            float reveal;
            if (_visible)
            {
                var first = _config.visibleCues != null && _config.visibleCues.Length > 0 ? _config.visibleCues[0] : cue;
                reveal = cue == first ? Progress(_config.appearStartSeconds, _config.appearSeconds) : 1f;
            }
            else if (cue == _config.disappearCue)
            {
                reveal = 1f - Progress(0f, _config.disappearSeconds);
            }
            else
            {
                reveal = 0f;
            }

            _reveal = reveal;
            _renderVisible = reveal > 0.001f;
        }

        // id 1 → modelChildNames[0]……；沒有模型組（或找不到子物件）時用單一模型
        private GameObject PickModel(int id)
        {
            var names = _config.modelChildNames;
            if (objectModelSet != null && names != null && names.Length > 0)
            {
                var childName = names[((id - 1) % names.Length + names.Length) % names.Length];
                var child = objectModelSet.transform.Find(childName);
                if (child != null)
                {
                    return child.gameObject;
                }

                Debug.LogWarning($"[SoundObjects] 模型組 {objectModelSet.name} 裡找不到 {childName}，id {id} 改用單一模型");
            }

            return objectModel;
        }

        // 美術模型上的元件整理：漂浮改由內容層處理（SeaFloater 會直接改世界座標，跟 Server 位置打架），
        // 同一個物件只留最上層一組 ModulatableObject（02 號父子各有一組，兩個 ShaderDriver 會搶同一個 Renderer）
        private static void PrepareArtModel(GameObject visual)
        {
            foreach (var floater in visual.GetComponentsInChildren<SeaFloater>(true))
            {
                Destroy(floater);
            }

            var modulatables = visual.GetComponentsInChildren<ModulatableObject>(true);
            for (var i = 1; i < modulatables.Length; i++)
            {
                var driver = modulatables[i].GetComponent<ModulatableShaderDriver>();
                if (driver != null)
                {
                    Destroy(driver);
                }

                Destroy(modulatables[i]);
            }
        }

        private Color[][] BaseColors(Renderer[] renderers)
        {
            var result = new Color[renderers.Length][];
            for (var i = 0; i < renderers.Length; i++)
            {
                var materials = renderers[i].sharedMaterials;
                result[i] = new Color[materials.Length];
                for (var m = 0; m < materials.Length; m++)
                {
                    result[i][m] = materials[m] != null && materials[m].HasProperty(_colorId) ? materials[m].GetColor(_colorId) : _baseColor;
                }
            }

            return result;
        }

        private float MeasureModelDiameter(GameObject model)
        {
            if (_modelDiameters.TryGetValue(model, out var cached))
            {
                return cached;
            }

            var probe = Instantiate(model);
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
            diameter = diameter > 1e-5f ? diameter : 1f;
            _modelDiameters[model] = diameter;
            return diameter;
        }

        // ---------- 給內容層用：物件清單、靜音請求 ----------

        /// <summary>目前物件是否在顯示（SCENE2 起）。</summary>
        public bool ObjectsVisible => _visible;

        /// <summary>互動是否已啟用（SCENE3）。</summary>
        public bool InteractionEnabled => _interactionEnabled;

        public readonly struct ObjectInfo
        {
            public readonly int Id;
            /// <summary>物件的邏輯位置（Server 給的／表演者搬移中），距離判定用這個。</summary>
            public readonly Transform Transform;
            /// <summary>畫面上看到的位置（含內容層的視覺位移，例如浮在海上），手掌碰觸判定用這個。</summary>
            public readonly Transform Visual;
            public readonly bool Muted;

            public ObjectInfo(int id, Transform transform, Transform visual, bool muted)
            {
                Id = id;
                Transform = transform;
                Visual = visual;
                Muted = muted;
            }
        }

        /// <summary>把目前所有物件（id、位置、是否靜音）填進 list。</summary>
        public void CollectObjects(List<ObjectInfo> into)
        {
            into.Clear();
            foreach (var view in _objects.Values)
            {
                into.Add(new ObjectInfo(view.Id, view.Marker, view.Float, view.Muted));
            }
        }

        /// <summary>內容層設定某個物件的視覺位移（世界座標，只動畫面上的模型，不影響 Server 位置與搬移）。</summary>
        public void SetVisualOffset(int id, Vector3 offset)
        {
            if (_objects.TryGetValue(id, out var view))
            {
                view.Float.localPosition = view.Marker.InverseTransformVector(offset);
            }
        }

        /// <summary>某個物件模型上的美術 ModulatableObject（手指絲線吸附、膨脹用）；沒有則 null。</summary>
        public ModulatableObject GetModulatable(int id) =>
            _objects.TryGetValue(id, out var view) ? view.Modulatable : null;

        /// <summary>某個物件的所有 Renderer（例如海面光暈要知道哪些東西碰到海）。</summary>
        public IReadOnlyList<Renderer> GetRenderers(int id) =>
            _objects.TryGetValue(id, out var view) ? view.Renderers : Array.Empty<Renderer>();

        /// <summary>
        /// 內容層設定某個物件的高亮（0 = 沒有）：顏色、亮度（發光 shader 的 _Brightness 值）。
        /// 只是視覺，不影響靜音狀態。
        /// </summary>
        public void SetHighlight(int id, float weight, Color color, float brightness)
        {
            if (_objects.TryGetValue(id, out var view))
            {
                view.HighlightWeight = Mathf.Clamp01(weight);
                view.HighlightColor = color;
                view.HighlightBrightness = brightness;
            }
        }

        /// <summary>
        /// 體驗者要把這個物件靜音：送 /event object_touch（Server 決定要不要靜音）。
        /// hand 參數沿用 Server 在 /object/state 給的值——現在的靜音方式跟哪隻手無關，
        /// 只是 Server 的檢查（hand 要等於該物件的設定）還在，照原值送回去就會通過，協定不用改。
        /// </summary>
        public void RequestMute(int id)
        {
            if (!_objects.TryGetValue(id, out var view) || view.Muted)
            {
                return;
            }

            networkClient.SendObjectTouch(id, view.ConnectedHand);
            view.FlashUntil = Time.time + muteFlashSeconds;
        }

        // ---------- 表演者：波形圓環搬移 ----------

        // 波形圓環觸發時呼叫；回傳 true = 這次手勢拿來抓/放物件，不切換波形
        private bool OnRingTriggered(Transform hand)
        {
            if (!_interactionEnabled || hand == null)
            {
                return false;
            }

            var grab = hand == leftHandAnchor ? _leftGrab : _rightGrab;
            var otherGrab = grab == _leftGrab ? _rightGrab : _leftGrab;

            // 手上拿著物件 → 放開，物件停在當下位置
            if (grab.GrabbedId.HasValue)
            {
                if (_objects.TryGetValue(grab.GrabbedId.Value, out var held))
                {
                    networkClient.SendObjectMove(held.Id, calibrationService.WorldToAnchorSpace(held.Marker.position));
                }

                grab.GrabbedId = null;
                return true;
            }

            // 找圓環視線範圍內、離視線中心最近的物件
            ObjectView target = null;
            var bestAngle = float.MaxValue;
            var head = gestureRing.Head;
            foreach (var view in _objects.Values)
            {
                if (otherGrab.GrabbedId == view.Id || !gestureRing.IsInRingView(view.Marker.position))
                {
                    continue;
                }

                var angle = Vector3.Angle(head.forward, view.Marker.position - head.position);
                if (angle < bestAngle)
                {
                    bestAngle = angle;
                    target = view;
                }
            }

            if (target == null)
            {
                return false; // 圓環裡沒有物件：照原本切換波形
            }

            grab.GrabbedId = target.Id;
            grab.FlyFrom = target.Marker.position;
            grab.FlyTime = 0f;
            grab.SendTimer = 0f;

            // 靜音中的物件仍然可以被表演者移動（見總規格第三節），抓取當下額外送一次重新打開。
            if (target.Muted)
            {
                networkClient.SendObjectReopen(target.Id);
            }

            return true;
        }

        private void UpdateHeld(Transform handAnchor, GrabState grab)
        {
            if (!grab.GrabbedId.HasValue || handAnchor == null)
            {
                return;
            }

            if (!_objects.TryGetValue(grab.GrabbedId.Value, out var heldView))
            {
                grab.GrabbedId = null;
                return;
            }

            // 先飛到手上，之後跟著手走
            grab.FlyTime += Time.deltaTime;
            var t = _config.flyToHandSeconds > 0f ? Mathf.Clamp01(grab.FlyTime / _config.flyToHandSeconds) : 1f;
            t = t * t * (3f - 2f * t);
            var newWorldPos = Vector3.Lerp(grab.FlyFrom, handAnchor.position, t);
            heldView.Marker.position = newWorldPos;

            grab.SendTimer += Time.unscaledDeltaTime;
            var sendInterval = _config.moveSendRateHz > 0f ? 1f / _config.moveSendRateHz : 0f;
            if (grab.SendTimer >= sendInterval)
            {
                grab.SendTimer = 0f;
                networkClient.SendObjectMove(heldView.Id, calibrationService.WorldToAnchorSpace(newWorldPos));
            }
        }

        private sealed class ObjectView
        {
            public int Id;
            public Transform Marker;
            public Transform Float;
            public Transform Rotor;
            public Renderer[] Renderers;

            // 沒有溶解的發光網格（例如 02 裡面的 Twinkle 光球）：溶解時從中心縮放長出來，不然暗下來會是一顆黑球
            public Light PointLight;
            public Transform[] GlowParts;
            public Vector3[] GlowScales;
            public bool GlowScaled;
            public Color[][] BaseColors;
            public ModulatableObject Modulatable;
            public string ConnectedHand;
            public bool Muted;
            public float SpinPhase;
            public float FlashUntil;
            public float HighlightWeight;
            public Color HighlightColor = Color.white;
            public float HighlightBrightness;
        }

        private sealed class GrabState
        {
            public int? GrabbedId;
            public Vector3 FlyFrom;
            public float FlyTime;
            public float SendTimer;
        }
    }
}
