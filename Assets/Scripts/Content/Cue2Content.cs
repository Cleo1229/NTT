using System;
using NTT.Calibration;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class Cue2Config
    {
        // 文字繭固定放在錨點座標系的這個位置（模型原點在繭底部中心），預設錨點原點 Anchor1。
        // Server config.json 的 cocoon.center（「走到繭中心」判定，CUE4 目前固定 25 秒沒在用）要跟這裡一致。
        public Vector3 cocoonAnchorPosition = Vector3.zero;
        public float cocoonAnchorYawDegrees = 0f;
        public float cocoonScale = 1f;

        // 繭在 CUE2 生長；之後這些 CUE 維持長好的樣子（CUE5→6 縮小溶解、CUE7→8 溶解消失之後各自實作時再調整）
        public int[] grownCues = { 3, 4, 5, 6, 7, 8 };

        // 文字繭長完後的大小（模型座標，原點在繭底部中心；TextCocoon1109 實測約 4.9×5.7×4.8m）。
        // 繭的形變是烘焙的 Blend Shape，SkinnedMeshRenderer 自己記錄的包圍盒只有 10cm，
        // 不手動設定的話從繭裡面看出去（攝影機沒對著原點）整個繭會被當成在畫面外、不畫出來。
        public Vector3 cocoonBoundsCenter = new(0f, 2.4f, 0f);
        public Vector3 cocoonBoundsSize = new(5.5f, 6f, 5.5f);

        // 生長動畫跟 CUE 時間差超過這麼多秒就跳過去對齊
        public float growthResyncThresholdSeconds = 0.2f;

        // 混合聲景：依聲音組「音效需求清單」12 月版（2026-11-20）改成只走喇叭（Max「p CUE2聲音」播 Q2_4ch），頭盔不播。
        // 要改回頭盔播：playbackLocation 改成 "headset"
        public CueAudioConfig soundscape = new() { playbackLocation = "speaker", overrideFile = "cue2_soundscape" };
    }

    /// <summary>
    /// CUE2→3 混合段（doc/06 第三節）：空間轉換成文字繭把體驗者包覆。
    /// - 文字繭（美術的 TextCocoon1109，56 條布條分兩組 Animator，0–44.17 秒由下往上生長）在 CUE2 播放生長動畫，進度跟 CUE 已過時間對齊
    ///   （中途進入/跳段會跳到對應進度）；兩種角色都看得到（doc/01 第五節：CUE2→3 同）。
    /// - 有機空間在 CUE2 溶解消失由 Cue0Warmup 處理（設定在 cue0_warmup_config.json）。
    /// - 混合聲景跟 CUE 時間對齊播放；空間蠕動由 OrganicWaveDriver 依 <see cref="IsSoundPlaying"/> 控制。
    /// </summary>
    public sealed class Cue2Content : MonoBehaviour, IContentSound
    {
        public const string ConfigFileName = "cue2_config.json";
        private const int Cue = 2;

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private CalibrationService calibrationService;

        [Tooltip("Assets/TextCocoon1109/Prefabs/TextCocoon1109.prefab")]
        [SerializeField] private GameObject cocoonPrefab;

        [Tooltip("混合聲景（目前是 Assets/SFX/cue2_混和聲警.wav，之後會換）。")]
        [SerializeField] private AudioClip soundscapeClip;

        public bool IsSoundPlaying { get; private set; }

        /// <summary>文字繭根物件（之後 CUE3–7 的內容模組也用它）。</summary>
        public GameObject Cocoon { get; private set; }

        /// <summary>額外縮放倍率（CUE5→6 繭縮小由 Cue5Content 設定），乘在設定檔的 cocoonScale 上。</summary>
        public float ScaleMultiplier { get; set; } = 1f;

        private Cue2Config _config;
        private TextCocoon1109.CocoonPlayback _playback;
        private float _growthLength;
        private CueSyncedAudio _soundscape;
        private int _lastCue = -1;

        private void Start()
        {
            _config = ContentConfigLoader.Load<Cue2Config>(ConfigFileName);
            _soundscape = new CueSyncedAudio(transform, "Soundscape", soundscapeClip, _config.soundscape.resyncThresholdSeconds);
            ExternalAudio.TryOverride(this, _soundscape, _config.soundscape.overrideFile);
            CreateCocoon();
        }

        private void Update()
        {
            var started = networkClient.HasStarted && cueClock.HasCue;
            var cue = cueClock.CurrentCue;
            var growing = started && cue == Cue;
            var grown = started && Array.IndexOf(_config.grownCues, cue) >= 0;

            SetCocoonActive(growing || grown);
            if (growing || grown)
            {
                PlaceAtAnchor();
            }

            if (_playback != null)
            {
                if (growing)
                {
                    UpdateGrowth(cueClock.Elapsed);
                }
                else if (grown && cue != _lastCue)
                {
                    _playback.Pause();
                    _playback.SeekNormalized(1f);
                }
            }

            _lastCue = cue;

            var playHere = growing && _config.soundscape.PlaysOn(networkClient.LocalRole);
            _soundscape.Update(playHere, cueClock.Elapsed, _config.soundscape.volume);
            IsSoundPlaying = _config.soundscape.playbackLocation == "speaker" ? growing : _soundscape.IsPlaying;
        }

        private void UpdateGrowth(float elapsed)
        {
            var target = _growthLength > 0f ? Mathf.Clamp01(elapsed / _growthLength) : 1f;
            var current = _playback.Progress;
            if (target >= 1f)
            {
                if (!_playback.IsPaused || current < 1f)
                {
                    _playback.Pause();
                    _playback.SeekNormalized(1f);
                }

                return;
            }

            // 一般情況讓 Animator 自己播（速度 1），只有偏差太大（剛進入、跳段、卡頓）才跳過去
            if (_playback.IsPaused || Mathf.Abs(current - target) * _growthLength > _config.growthResyncThresholdSeconds)
            {
                _playback.SeekNormalized(target);
                _playback.Resume();
            }
        }

        private void CreateCocoon()
        {
            if (cocoonPrefab != null)
            {
                Cocoon = Instantiate(cocoonPrefab, transform);
                _playback = Cocoon.GetComponentInChildren<TextCocoon1109.CocoonPlayback>(true);
                FixSkinnedBounds();
                foreach (var animator in Cocoon.GetComponentsInChildren<Animator>(true))
                {
                    if (animator.runtimeAnimatorController == null)
                    {
                        continue;
                    }

                    foreach (var clip in animator.runtimeAnimatorController.animationClips)
                    {
                        _growthLength = Mathf.Max(_growthLength, clip.length);
                    }
                }
            }
            else
            {
                // PLACEHOLDER: 文字繭模型
                Cocoon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Cocoon.transform.SetParent(transform, false);
                Cocoon.transform.localScale = new Vector3(4.8f, 2.7f, 4.8f);
                Destroy(Cocoon.GetComponent<Collider>());
            }

            Cocoon.name = "TextCocoon";
            Cocoon.SetActive(false);
        }

        private void FixSkinnedBounds()
        {
            // 此時繭在本物件底下的原點（未縮放），模型座標＝本物件座標
            var root = Cocoon.transform;
            foreach (var smr in Cocoon.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var space = smr.rootBone != null ? smr.rootBone : smr.transform;
                var center = space.InverseTransformPoint(root.TransformPoint(_config.cocoonBoundsCenter));
                var scale = space.lossyScale;
                var size = new Vector3(
                    _config.cocoonBoundsSize.x / Mathf.Max(Mathf.Abs(scale.x), 1e-5f),
                    _config.cocoonBoundsSize.y / Mathf.Max(Mathf.Abs(scale.y), 1e-5f),
                    _config.cocoonBoundsSize.z / Mathf.Max(Mathf.Abs(scale.z), 1e-5f));
                smr.updateWhenOffscreen = false;
                smr.localBounds = new Bounds(center, size);
            }
        }

        private void PlaceAtAnchor()
        {
            var position = calibrationService != null
                ? calibrationService.AnchorSpaceToWorld(_config.cocoonAnchorPosition)
                : _config.cocoonAnchorPosition;
            var rotation = Quaternion.Euler(0f, _config.cocoonAnchorYawDegrees, 0f);
            if (calibrationService != null)
            {
                rotation = calibrationService.AnchorToWorldRotation(rotation);
            }

            Cocoon.transform.SetPositionAndRotation(position, rotation);
            Cocoon.transform.localScale = Vector3.one * (_config.cocoonScale * ScaleMultiplier);
        }

        private void SetCocoonActive(bool active)
        {
            if (Cocoon.activeSelf != active)
            {
                Cocoon.SetActive(active);
            }
        }
    }
}
