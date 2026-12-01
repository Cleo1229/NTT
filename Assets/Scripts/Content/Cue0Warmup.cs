using System;
using Meta.XR.MRUtilityKit;
using NTT.Calibration;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class Cue0WarmupConfig
    {
        // Passthrough 褪白（亮度↑、飽和度↓）：從 CUE0 第幾秒開始、花幾秒到目標值
        public float passthroughFadeStartSeconds = 0f;
        public float passthroughFadeSeconds = 3f;
        // 目標值，範圍都是 -1..1（OVRPassthroughLayer.SetBrightnessContrastSaturation）
        public float passthroughBrightness = 0.5f;
        public float passthroughContrast = 0f;
        public float passthroughSaturation = -1f;

        // 有機白色空間從腳下往外溶解出現：從 CUE0 第幾秒開始、花幾秒完成（doc/06：CUE0 預設 10 秒）
        public float dissolveStartSeconds = 2f;
        public float dissolveSeconds = 8f;
        // 溶解中心：CUE0 開始時體驗者腳下的正下方、往下投影到模型最底部。
        // 體驗者站在空間中央時，殼到腳的距離四面八方都差不多，中心直接放腳下會變成整片同時出現；
        // 投影到底部後就是從腳下開始、沿著殼往四周和上方擴散，頂部最後閉合。false = 中心就在腳下（地面）。
        public bool dissolveCenterAtModelBottom = true;
        // 溶解範圍（從溶解中心量起，公尺）：min 以內一開始就出現、max 處最後出現。
        // < 0 時自動：min = 0（中心在殼上）或腳下到模型最近一面；max = 到模型包圍盒最遠的面中心。
        public float dissolveMinRadiusMeters = -1f;
        public float dissolveMaxRadiusMeters = -1f;
        public float dissolveEdgeNoise = 0.3f;
        public float dissolveNoiseScale = 0.5f;

        // 有機空間固定放在錨點座標系的這個位置（模型自己的原點對齊這裡），預設錨點原點 (0,0,0)
        public Vector3 organicSpaceAnchorPosition = Vector3.zero;
        // 繞錨點座標系 Y 軸的旋轉（度）與縮放
        public float organicSpaceAnchorYawDegrees = 0f;
        public float organicSpaceScale = 1f;

        // 找不到 MRUK 地板時，用「頭的高度 - 這個值」當地面（只用來決定溶解中心＝腳下）
        public float fallbackEyeHeightMeters = 1.6f;

        // CUE0 之後有機空間仍完整顯示的 CUE（之後各 CUE 實作時再調整）
        public int[] fullyVisibleCues = { 1 };

        // 在這個 CUE 裡有機空間溶解消失（CUE2 混合段：空間轉換成文字繭），從第幾秒開始、花幾秒消失完
        public int dissolveOutCue = 2;
        public float dissolveOutStartSeconds = 0f;
        public float dissolveOutSeconds = 12f;
    }

    /// <summary>
    /// CUE0→1 暖身（doc/06 第三節）：體驗者頭盔上 Passthrough 褪白，有機白色空間用溶解 shader
    /// 從腳下往外出現（轉場進度 0→1）。表演者維持 Passthrough、無虛擬內容（doc/01 第五節）。
    /// 雙手標記＋連線由 ExperiencerHandsLink 負責；合起判定由系統的 HandsOpenClose 負責。
    ///
    /// 有機空間固定在錨點座標系原點（盤點確認），錨點重新校準時跟著移動；
    /// 溶解的擴散中心則是 CUE0 開始時體驗者的腳下。
    /// 有機空間沒有聲音時停在第一幀（盤點確認：有聲音播放時才播動畫），CUE0 沒有專屬聲音，所以這裡不播放。
    /// </summary>
    public sealed class Cue0Warmup : MonoBehaviour
    {
        public const string ConfigFileName = "cue0_warmup_config.json";
        private const int Cue = 0;

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;

        [Tooltip("錨點座標系 → 世界座標的轉換來源。")]
        [SerializeField] private CalibrationService calibrationService;

        [Tooltip("OVRCameraRig/CenterEyeAnchor 上的 OVRPassthroughLayer。")]
        [SerializeField] private OVRPassthroughLayer passthroughLayer;

        [Tooltip("CenterEyeAnchor，用來找體驗者腳下位置（溶解中心）。")]
        [SerializeField] private Transform headTransform;

        [Tooltip("有機白色空間（Assets/OrganicWaveControl/OrganicWave_Controlled.prefab）。")]
        [SerializeField] private GameObject organicSpacePrefab;

        [Tooltip("有機空間的溶解材質樣板（NTT/Dissolve），執行時複製一份再改，不動材質檔。")]
        [SerializeField] private Material organicSpaceMaterial;

        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int CenterId = Shader.PropertyToID("_Center");
        private static readonly int MinRadiusId = Shader.PropertyToID("_MinRadius");
        private static readonly int MaxRadiusId = Shader.PropertyToID("_MaxRadius");
        private static readonly int EdgeNoiseId = Shader.PropertyToID("_EdgeNoise");
        private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
        private static readonly int RadialWeightId = Shader.PropertyToID("_RadialWeight");

        private Cue0WarmupConfig _config;
        private GameObject _organicSpace;
        private Material _organicMaterial;
        private bool _dissolveCenterSet;
        private bool _warnedNotCalibrated;
        private float _appliedPassthroughFade = -1f;

        /// <summary>目前的轉場進度 0–1（給之後美術綁其他效果用）。</summary>
        public float DissolveProgress { get; private set; }

        /// <summary>有機空間的動畫控制（之後各 CUE 依聲音播放/暫停蠕動）；用佔位模型時是 null。</summary>
        public global::OrganicWave.OrganicWaveController OrganicWave { get; private set; }

        /// <summary>有機空間目前有沒有顯示。</summary>
        public bool OrganicSpaceVisible => _organicSpace != null && _organicSpace.activeInHierarchy;

        /// <summary>有機空間執行時的材質（Scene1Atmosphere 用來在 SCENE1 把空間調暗一點）。</summary>
        public Material OrganicMaterial => _organicMaterial;

        private void Start()
        {
            _config = ContentConfigLoader.Load<Cue0WarmupConfig>(ConfigFileName);
            CreateOrganicSpace();
            cueClock.CueEntered += OnCueEntered;
        }

        private void OnDestroy()
        {
            if (cueClock != null)
            {
                cueClock.CueEntered -= OnCueEntered;
            }

            if (_organicMaterial != null)
            {
                Destroy(_organicMaterial);
            }
        }

        private void OnCueEntered(int cue, float startElapsed)
        {
            // 每次重新進入 CUE0（包括操作員重置）都以當下的腳下位置當溶解中心
            if (cue == Cue)
            {
                _dissolveCenterSet = false;
            }
        }

        private void Update()
        {
            var isExperiencer = networkClient.HasStarted && networkClient.LocalRole == Role.Experiencer;
            var cue = cueClock.CurrentCue;
            var inCue0 = isExperiencer && cueClock.HasCue && cue == Cue;
            var fullyVisible = isExperiencer && cueClock.HasCue && Array.IndexOf(_config.fullyVisibleCues, cue) >= 0;
            var dissolvingOut = isExperiencer && cueClock.HasCue && cue == _config.dissolveOutCue;

            if (!inCue0 && !fullyVisible && !dissolvingOut)
            {
                SetOrganicSpaceActive(false);
                SetPassthroughFade(0f);
                DissolveProgress = 0f;
                return;
            }

            float passthroughFade;
            if (inCue0)
            {
                passthroughFade = cueClock.Progress(_config.passthroughFadeStartSeconds, _config.passthroughFadeSeconds);
                DissolveProgress = cueClock.Progress(_config.dissolveStartSeconds, _config.dissolveSeconds);
            }
            else if (dissolvingOut)
            {
                // 反過來溶解：離溶解中心最遠的（頂部）先消失，腳下最後
                passthroughFade = 1f;
                DissolveProgress = 1f - cueClock.Progress(_config.dissolveOutStartSeconds, _config.dissolveOutSeconds);
            }
            else
            {
                passthroughFade = 1f;
                DissolveProgress = 1f;
            }

            SetPassthroughFade(passthroughFade);
            SetOrganicSpaceActive(DissolveProgress > 0f);
            if (!_organicSpace.activeSelf)
            {
                return;
            }

            // 錨點可能在 CUE0 中途才校準好、或被重新校準，所以每幀跟著錨點放
            PlaceAtAnchor();
            if (!_dissolveCenterSet)
            {
                SetDissolveCenter();
            }

            if (_organicMaterial != null)
            {
                _organicMaterial.SetFloat(RevealId, DissolveProgress);
            }
        }

        private void CreateOrganicSpace()
        {
            // 放置/縮放都改外層這個空物件：prefab 自己的根節點有 Animator 在寫 transform（而且本身縮放 8.6）,
            // 直接改它會被動畫蓋掉。
            _organicSpace = new GameObject("OrganicSpace");
            _organicSpace.transform.SetParent(transform, false);

            if (organicSpacePrefab == null)
            {
                // PLACEHOLDER: 有機白色空間模型
                var placeholder = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                placeholder.transform.SetParent(_organicSpace.transform, false);
                placeholder.transform.localScale = Vector3.one * 20f;
                Destroy(placeholder.GetComponent<Collider>());
            }
            else
            {
                var instance = Instantiate(organicSpacePrefab, _organicSpace.transform, false);
                OrganicWave = instance.GetComponentInChildren<global::OrganicWave.OrganicWaveController>(true);
            }

            if (organicSpaceMaterial != null)
            {
                _organicMaterial = new Material(organicSpaceMaterial);
                _organicMaterial.SetFloat(RadialWeightId, 1f);
                _organicMaterial.SetFloat(EdgeNoiseId, _config.dissolveEdgeNoise);
                _organicMaterial.SetFloat(NoiseScaleId, _config.dissolveNoiseScale);
                _organicMaterial.SetFloat(RevealId, 0f);
                foreach (var r in _organicSpace.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    for (var i = 0; i < mats.Length; i++)
                    {
                        mats[i] = _organicMaterial;
                    }

                    r.sharedMaterials = mats;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            _organicSpace.SetActive(false);
        }

        private void PlaceAtAnchor()
        {
            if ((calibrationService == null || !calibrationService.IsCalibrated) && !_warnedNotCalibrated)
            {
                _warnedNotCalibrated = true;
                // 還沒校準時 AnchorSpaceToWorld 會原樣回傳，等於放在世界原點，校準完成後自動對齊。
                Debug.LogWarning($"{nameof(Cue0Warmup)}：錨點尚未校準，有機空間暫時放在世界原點。", this);
            }

            var position = calibrationService != null
                ? calibrationService.AnchorSpaceToWorld(_config.organicSpaceAnchorPosition)
                : _config.organicSpaceAnchorPosition;
            var rotation = Quaternion.Euler(0f, _config.organicSpaceAnchorYawDegrees, 0f);
            if (calibrationService != null)
            {
                rotation = calibrationService.AnchorToWorldRotation(rotation);
            }

            _organicSpace.transform.SetPositionAndRotation(position, rotation);
            _organicSpace.transform.localScale = Vector3.one * _config.organicSpaceScale;
        }

        private void SetDissolveCenter()
        {
            var bounds = GetWorldBounds();
            var center = GetFeetPosition();
            if (_config.dissolveCenterAtModelBottom)
            {
                center.y = bounds.min.y;
            }

            var minRadius = _config.dissolveMinRadiusMeters >= 0f
                ? _config.dissolveMinRadiusMeters
                : _config.dissolveCenterAtModelBottom ? 0f : NearestFaceDistance(bounds, center);
            var maxRadius = _config.dissolveMaxRadiusMeters >= 0f
                ? _config.dissolveMaxRadiusMeters
                : FarthestFaceCenterDistance(bounds, center);

            if (_organicMaterial != null)
            {
                _organicMaterial.SetVector(CenterId, center);
                _organicMaterial.SetFloat(MinRadiusId, minRadius);
                _organicMaterial.SetFloat(MaxRadiusId, Mathf.Max(maxRadius, minRadius + 0.01f));
            }

            _dissolveCenterSet = true;
        }

        private Bounds GetWorldBounds()
        {
            var bounds = new Bounds(_organicSpace.transform.position, Vector3.zero);
            var initialized = false;
            foreach (var r in _organicSpace.GetComponentsInChildren<Renderer>())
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

            return bounds;
        }

        // 點在包圍盒內：到最近一面的距離；在外面：到包圍盒的距離。
        private static float NearestFaceDistance(Bounds bounds, Vector3 point)
        {
            if (!bounds.Contains(point))
            {
                return Mathf.Sqrt(bounds.SqrDistance(point));
            }

            var toMin = point - bounds.min;
            var toMax = bounds.max - point;
            return Mathf.Min(Mathf.Min(toMin.x, toMin.y, toMin.z), Mathf.Min(toMax.x, toMax.y, toMax.z));
        }

        // 用面中心而不是角落：有機模型是圓的，包圍盒角落離殼很遠，用角落會讓最後一段時間什麼都沒發生。
        private static float FarthestFaceCenterDistance(Bounds bounds, Vector3 from)
        {
            var max = 0f;
            for (var axis = 0; axis < 3; axis++)
            {
                foreach (var sign in new[] { -1f, 1f })
                {
                    var faceCenter = bounds.center;
                    faceCenter[axis] += sign * bounds.extents[axis];
                    max = Mathf.Max(max, Vector3.Distance(faceCenter, from));
                }
            }

            return max;
        }

        private Vector3 GetFeetPosition()
        {
            var head = headTransform.position;
            var floorY = head.y - _config.fallbackEyeHeightMeters;

            var room = MRUK.Instance != null ? MRUK.Instance.GetCurrentRoom() : null;
            if (room != null && room.FloorAnchors.Count > 0 && room.FloorAnchors[0] != null)
            {
                floorY = room.FloorAnchors[0].transform.position.y;
            }

            return new Vector3(head.x, floorY, head.z);
        }

        private void SetOrganicSpaceActive(bool active)
        {
            if (_organicSpace != null && _organicSpace.activeSelf != active)
            {
                _organicSpace.SetActive(active);
            }
        }

        private void SetPassthroughFade(float fade)
        {
            if (passthroughLayer == null || Mathf.Abs(fade - _appliedPassthroughFade) < 0.002f)
            {
                return;
            }

            _appliedPassthroughFade = fade;
            if (fade <= 0f)
            {
                passthroughLayer.DisableColorMap();
                return;
            }

            passthroughLayer.SetBrightnessContrastSaturation(
                _config.passthroughBrightness * fade,
                _config.passthroughContrast * fade,
                _config.passthroughSaturation * fade);
        }
    }
}
