using System;
using NTT.Network;
using UnityEngine;
using UnityEngine.Video;

namespace NTT.Content
{
    [Serializable]
    public class Cue8CreditConfig
    {
        public int cue = 8;

        // 真實空間浮現進度到多少才開始播（1 = 完全浮現後，盤點確認）
        public float startAtRealityFadeIn = 1f;

        // 畫面放在體驗者「開始播那一刻」面向的前方幾公尺、跟眼睛同高（之後固定不動，可以轉開視線）
        public float distanceMeters = 2f;
        public float heightOffsetMeters = 0f;

        // 畫面邊長（公尺，影片是 1:1）
        public float sizeMeters = 1.2f;

        // 黑色去背（NTT/CreditKey）：亮度低於 keyLow 全透明、高於 keyHigh 不透明，中間平滑過渡
        public float keyLow = 0.05f;
        public float keyHigh = 0.2f;
    }

    /// <summary>
    /// CUE8→9 回到現實的 credit（doc/06 第三節）：美術的 2D 動畫影片（Assets/ART/credit/output.webm，
    /// VP8 含透明通道），只在體驗者頭盔、真實空間完全浮現後播一次（盤點確認）。
    /// 畫面固定在空間中：開始播的那一刻放在體驗者面前，之後不跟著頭轉。
    /// </summary>
    public sealed class Cue8Credit : MonoBehaviour
    {
        public const string ConfigFileName = "cue8_credit_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private ExperiencerPassthroughMode passthroughMode;

        [Tooltip("CenterEyeAnchor（決定畫面擺在哪）。")]
        [SerializeField] private Transform head;

        [Tooltip("credit 影片。")]
        [SerializeField] private VideoClip creditClip;

        [Tooltip("畫面材質樣板（NTT/CreditKey，黑色去背），執行時把影片的 RenderTexture 接上去。")]
        [SerializeField] private Material screenTemplate;

        [Tooltip("影片解析度（RenderTexture 邊長）。")]
        [SerializeField] private int renderTextureSize = 1920;

        /// <summary>credit 是否正在播。</summary>
        public bool IsPlaying => _player != null && _player.isPlaying;

        private Cue8CreditConfig _config;
        private VideoPlayer _player;
        private RenderTexture _texture;
        private Material _material;
        private GameObject _screen;
        private bool _started;

        private void Start()
        {
            _config = ContentConfigLoader.Load<Cue8CreditConfig>(ConfigFileName);
            CreateScreen();
        }

        private void OnDestroy()
        {
            if (_texture != null)
            {
                _texture.Release();
                Destroy(_texture);
            }

            if (_material != null)
            {
                Destroy(_material);
            }
        }

        private void Update()
        {
            var isExperiencer = networkClient.HasStarted && networkClient.LocalRole == Role.Experiencer;
            var inCue = isExperiencer && cueClock.HasCue && cueClock.CurrentCue == _config.cue;

            if (!inCue)
            {
                if (_started)
                {
                    _player.Stop();
                    _screen.SetActive(false);
                    _started = false;
                }

                return;
            }

            if (!_started && passthroughMode != null && passthroughMode.RealityFadeIn >= _config.startAtRealityFadeIn)
            {
                PlaceInFront();
                _screen.SetActive(true);
                _player.Play();
                _started = true;
            }
        }

        private void CreateScreen()
        {
            // 影片 1920² 但在 2m 外只佔畫面幾百像素：沒有 mipmap 的話細文字邊緣會隨頭部微動一直閃（使用者回報閃爍），
            // 所以開 mipmap（每個影片畫格自動產生）＋三線性／異向過濾
            _texture = new RenderTexture(renderTextureSize, renderTextureSize, 0, RenderTextureFormat.ARGB32)
            {
                useMipMap = true,
                autoGenerateMips = true,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            _texture.Create();

            _screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _screen.name = "CreditScreen";
            _screen.transform.SetParent(transform, false);
            Destroy(_screen.GetComponent<Collider>());
            var r = _screen.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (screenTemplate != null)
            {
                _material = new Material(screenTemplate);
                _material.SetTexture("_BaseMap", _texture);
                _material.SetFloat("_KeyLow", _config.keyLow);
                _material.SetFloat("_KeyHigh", _config.keyHigh);
                r.sharedMaterial = _material;
            }

            _player = _screen.AddComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.isLooping = false;
            _player.renderMode = VideoRenderMode.RenderTexture;
            _player.targetTexture = _texture;
            _player.audioOutputMode = VideoAudioOutputMode.None;
            _player.clip = creditClip;
            _player.Prepare();
            _player.loopPointReached += _ => _screen.SetActive(false); // 播完收起來

            _screen.SetActive(false);
        }

        private void PlaceInFront()
        {
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f)
            {
                forward = Vector3.forward;
            }

            forward.Normalize();
            var position = head.position + forward * _config.distanceMeters + Vector3.up * _config.heightOffsetMeters;
            // Quad 的正面朝 -Z，要讓正面對著體驗者
            _screen.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
            _screen.transform.localScale = Vector3.one * _config.sizeMeters;
        }
    }
}
