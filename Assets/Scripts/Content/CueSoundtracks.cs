using System;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class CueSoundtrackEntry
    {
        public int cue;
        public CueAudioConfig audio = new();

        // 淡入：這段 CUE 開頭花幾秒從 0 淡到原本音量（0 = 不淡入）
        public float fadeInSeconds = 0f;

        // 淡出：從這段 CUE 第幾秒開始、花幾秒淡到 0，淡完就停（fadeOutSeconds <= 0 = 不淡出，播到聲音結束或離開這段 CUE）
        public float fadeOutStartSeconds = 0f;
        public float fadeOutSeconds = 0f;

        // 聲音結尾淡出：在聲音本身最後幾秒淡到 0（0 = 不用；跟上面的淡出可以同時設，取比較小聲的那個；循環的軌不用）
        public float fadeOutAtClipEndSeconds = 0f;

        // 循環：聲音比這段 CUE 短時從頭接著播（amb 用）。依 CUE 已過時間取餘數，兩台頭盔一樣同步
        public bool loop = false;

        // 離開這段 CUE 之後再播幾秒並淡出（0 = 一離開就停）。重置／演出還沒開始時一律直接停
        public float releaseSeconds = 0f;

        // 對應 Inspector clips 的 id（同一段 CUE 有好幾軌時用來分辨）；空字串 = 用 clips 裡同 cue 編號、id 也是空的那一個
        public string clipId = "";

        // 依這台頭盔的頭在不在海面下切換（SeaVisual.HeadDepthMeters）："" = 不管海；"underwater" = 頭在水面下才播；"above" = 頭在水面上才播。
        // 兩軌（一軌 underwater、一軌 above）一直一起播、只交叉淡化音量，所以兩軌位置永遠對齊
        public string seaMix = "";

        // 音量跟著體驗者雙手距離（ExperiencerHandsLink，合起＝0、張開＝1，再依 handsVolumeRangeDb 換算成分貝）。
        // 表演者頭盔用收到的體驗者雙手算，兩台聽到一樣大小聲。手沒追蹤到時維持最後的值
        public bool handsControl = false;

        // 一直播到第幾段 CUE（-1 = 只有 cue 這段）。進下一段不重播、接著原本的位置播（之後的段落用本機時間累加，兩台誤差很小）
        public int untilCue = -1;

        // 在最後一段（untilCue，沒設就是 cue）結束前幾秒淡到 0（依 Server 給的那段長度；0 = 不用）。只對固定長度的段落準
        public float fadeOutAtCueEndSeconds = 0f;

        public int LastCue => untilCue >= cue ? untilCue : cue;
    }

    [Serializable]
    public class CueSoundtracksConfig
    {
        // 每段 CUE 的頭盔聲音、跟 CUE 時間對齊播（兩台頭盔同步）。音檔在 Inspector clips 依 clipId（沒有就依 cue 編號）指定；
        // overrideFile = 頭盔 audio/ 資料夾裡的外部檔名（現場換聲音用，見 ExternalAudio）。
        // 依聲音組「音效需求清單」12 月版（2026-11-20）：CUE4 頭盔播 cue4_boss（＝Q4_final_boss，進 CUE5 停）；
        // CUE5、CUE8 的 cue5_cocoon（＝Q5_Cocoon）改成只走喇叭（Max patch「p CUE5聲音」「p CUE8聲音」），頭盔不播。
        // 要改回頭盔播：playbackLocation 改成 "headset"
        public CueSoundtrackEntry[] tracks =
        {
            // amb 音量統一（使用者 2026-11-21：CUE0 太大聲、每段 amb 小聲一點且一致）：各檔實測平均音量（RMS）不同，
            // volume = 把每一軌拉到 -34 dBFS（CUE0 是雙手全開時）。換音檔要重新量：volume = 10^((-34 - 實測dBFS)/20)
            //   cue0_amb_crowd -16.5 → 0.133、cue1_amb_womb -20.7 → 0.216、cue3_amb_underwater -29.3 → 0.582、cue3_amb_raindrop -30.6 → 0.676
            //   2026-11-21 使用者：人群聲是最大的，抓 -26 dBFS → 0.335（其他維持 -34）；SCENE1 WombSound 再特別小聲 -40 dBFS → 0.108
            // CUE0 暖身：人群說話聲（freesound 824267 Lerevi，CC BY 4.0，要在 credit 標註），64 秒循環，體驗者雙手張越開越大聲、合起來沒聲音
            new() { cue = 0, clipId = "amb_crowd", audio = new CueAudioConfig { overrideFile = "cue0_amb_crowd", volume = 0.335f }, loop = true, fadeInSeconds = 3f, releaseSeconds = 2f, handsControl = true },
            // amb（聲音組 2026-11-20「應該會有聲音吧」資料夾）：CUE1 S1_WombSound（134 秒）循環，
            // 跟 Scene1Content 的 cue1_有機空間（綁在表演者身上）一起播；持續到 CUE2 結束、最後 6 秒淡出（使用者 2026-11-21）
            new() { cue = 1, clipId = "amb_womb", audio = new CueAudioConfig { overrideFile = "cue1_amb_womb", volume = 0.108f }, loop = true, fadeInSeconds = 3f, releaseSeconds = 3f, untilCue = 2, fadeOutAtCueEndSeconds = 6f },
            // CUE3（SCENE2）S2_UnderWater／S2_RainDrop（各 150 秒）：頭在海面下播 underwater、水面上播 raindrop（各台頭盔看自己的頭），交叉淡化
            // 持續到 CUE5 結束、最後 6 秒淡出（使用者 2026-11-21；海也是 CUE3–5）
            new() { cue = 3, clipId = "amb_underwater", audio = new CueAudioConfig { overrideFile = "cue3_amb_underwater", volume = 0.582f }, loop = true, fadeInSeconds = 3f, releaseSeconds = 4f, seaMix = "underwater", untilCue = 5, fadeOutAtCueEndSeconds = 6f },
            new() { cue = 3, clipId = "amb_raindrop", audio = new CueAudioConfig { overrideFile = "cue3_amb_raindrop", volume = 0.676f }, loop = true, fadeInSeconds = 3f, releaseSeconds = 4f, seaMix = "above", untilCue = 5, fadeOutAtCueEndSeconds = 6f },
            new() { cue = 4, audio = new CueAudioConfig { overrideFile = "cue4_boss" } },
            // 每次播都要淡入淡出（使用者指示）：CUE5 開頭淡入、聲音最後幾秒淡出
            new() { cue = 5, audio = new CueAudioConfig { playbackLocation = "speaker", overrideFile = "cue5_cocoon" }, fadeInSeconds = 2f, fadeOutAtClipEndSeconds = 3f },
            // CUE7 合掌 → 進 CUE8 開頭繭溶解消失，同一個聲音再從頭播，跟著繭一起淡出、繭消失就停（使用者指示）。
            // 淡出時間跟 cue5_config.json 的 fadeOutStartSeconds／fadeOutSeconds（繭溶解）一樣，改一邊要一起改
            new() { cue = 8, audio = new CueAudioConfig { playbackLocation = "speaker", overrideFile = "cue5_cocoon" }, fadeInSeconds = 1f, fadeOutStartSeconds = 0f, fadeOutSeconds = 4f },
        };

        // seaMix：水面上下交界這麼厚的範圍內按深度混兩軌（公尺），再用 seaCrossfadeSeconds 平滑（浪打過頭時不會一直跳）
        public float seaCrossfadeBandMeters = 0.1f;
        public float seaCrossfadeSeconds = 0.8f;

        // handsControl：雙手比例 → 分貝（20 → 比例 0.5 = -10dB；SCENE1 用 40）；0 = 直接用比例。音量變化平滑秒數。
        // 2026-11-21 真機：40dB 時一般雙手張開（20～40cm）只剩 -27～-13dB，加上人群聲原檔很小聲，幾乎聽不到，改 20
        public float handsVolumeRangeDb = 20f;
        public float handsSmoothingSeconds = 0.15f;

        // 體驗者合掌（雙手音量 0）時 amb 也一起關掉（使用者指示 2026-11-21：關掉的聲音要包含 amb）：
        // "mute" = 合掌就淡出到 0、打開就回來（平常音量不變）；"follow" = 跟 handsControl 一樣整段跟著雙手大小聲；"off" = 不管雙手。
        // 只套在 amb（SCENE1 WombSound、SCENE2 水下／水上），新欄位，頭盔上舊的設定檔不用刪
        public string ambHandsMode = "mute";
        public float ambHandsMuteFadeSeconds = 0.3f;
    }

    /// <summary>
    /// 各段 CUE 的頭盔聲音：amb（CUE1 WombSound；CUE3 水下／水上兩軌依頭在不在海面下交叉淡化）與
    /// 只需要「這段 CUE 播一軌聲音」的段落（CUE4 分身顯現 cue4_boss；CUE5 繭縮小破洞、CUE8 開頭繭溶解消失
    /// 兩段是 cue5_cocoon，目前設定成喇叭播、頭盔不播）。
    /// 跟 CUE1／CUE2 一樣在頭盔播、依 CUE 已過時間對齊（中途進入從對的位置開始）；離開那段 CUE 就停或依 releaseSeconds 淡出；
    /// 不循環的聲音比 CUE 長的部分會被切掉。可設淡入、淡出（CUE5 開頭淡入、聲音結尾淡出；CUE8 開頭淡入、跟繭溶解一起淡出，繭消失就停）。
    /// </summary>
    public sealed class CueSoundtracks : MonoBehaviour
    {
        public const string ConfigFileName = "cue_soundtracks_config.json";

        [Serializable]
        public class Clip
        {
            public int cue;
            public string id = "";
            public AudioClip clip;
        }

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;

        [Tooltip("海（seaMix 的軌判斷頭在不在水面下用）。沒指定 = 一律當成在水面上。")]
        [SerializeField] private SeaVisual sea;

        [Tooltip("體驗者雙手距離音量（handsControl 的軌用）。")]
        [SerializeField] private ExperiencerHandsLink handsLink;

        [Tooltip("表演者頭盔用：收到的體驗者姿態（算體驗者雙手距離）。")]
        [SerializeField] private RemotePoseSmoother remotePose;

        [Tooltip("各 CUE 的聲音（CUE1 amb_womb = cue1_amb_womb.wav；CUE3 amb_underwater／amb_raindrop；CUE4 = cue4_boss.wav；CUE5、CUE8 = cue5_cocoon.wav，目前設定成喇叭播、頭盔不播）。")]
        [SerializeField] private Clip[] clips;

        private CueSoundtracksConfig _config;
        private CueSyncedAudio[] _audio;
        private float[] _lastGain;
        private float[] _lastClipTime;
        private float[] _release; // 離開 CUE 後還剩幾秒（> 0 = 正在淡出）
        private bool[] _active; // 上一幀有在範圍內（跨段接著播用）
        private float _underwater; // 0 = 水面上、1 = 水面下（平滑後）
        private float _hands = 1f; // 體驗者雙手音量（分貝換算＋平滑後）
        private float _handsOpen = 1f; // 合掌 = 0、沒合掌 = 1（平滑後，amb 的 "mute" 模式用）

        // 面板可以關掉的 amb（/amb/enabled，使用者 2026-11-21）：哪幾軌屬於哪一組寫死在這裡（依 clipId），
        // 不放設定檔，頭盔上舊的設定檔不用重建。沒連 Server 時都開
        private const float AmbToggleFadeSeconds = 1f;
        private bool _scene1On = true, _scene2On = true;
        private float _scene1Gain = 1f, _scene2Gain = 1f;

        private static int AmbGroup(CueSoundtrackEntry track) => track.clipId switch
        {
            "amb_womb" => 1,
            "amb_underwater" or "amb_raindrop" => 2,
            _ => 0,
        };

        private float AmbGain(CueSoundtrackEntry track) => AmbGroup(track) switch
        {
            1 => _scene1Gain,
            2 => _scene2Gain,
            _ => 1f,
        };

        private void OnAmbEnabled(bool scene1, bool scene2)
        {
            if (scene1 != _scene1On || scene2 != _scene2On)
            {
                Debug.Log($"[CueSoundtracks] amb 開關：SCENE1 {(scene1 ? "開" : "關")}、SCENE2 {(scene2 ? "開" : "關")}");
            }

            _scene1On = scene1;
            _scene2On = scene2;
        }

        private void OnDestroy()
        {
            if (networkClient != null)
            {
                networkClient.AmbEnabledReceived -= OnAmbEnabled;
            }
        }

        private void Start()
        {
            _config = ContentConfigLoader.Load<CueSoundtracksConfig>(ConfigFileName);
            networkClient.AmbEnabledReceived += OnAmbEnabled;
            var n = _config.tracks.Length;
            _audio = new CueSyncedAudio[n];
            _lastGain = new float[n];
            _lastClipTime = new float[n];
            _release = new float[n];
            _active = new bool[n];
            for (var i = 0; i < n; i++)
            {
                var track = _config.tracks[i];
                var name = string.IsNullOrEmpty(track.clipId) ? $"Cue{track.cue}Sound" : $"Cue{track.cue}_{track.clipId}";
                _audio[i] = new CueSyncedAudio(transform, name, FindClip(track), track.audio.resyncThresholdSeconds) { Loop = track.loop };
                ExternalAudio.TryOverride(this, _audio[i], track.audio.overrideFile);
            }
        }

        private void Update()
        {
            var started = networkClient.HasStarted && cueClock.HasCue;
            UpdateUnderwater();
            UpdateHands();
            var step = Time.deltaTime / AmbToggleFadeSeconds;
            _scene1Gain = Mathf.MoveTowards(_scene1Gain, _scene1On ? 1f : 0f, step);
            _scene2Gain = Mathf.MoveTowards(_scene2Gain, _scene2On ? 1f : 0f, step);
            for (var i = 0; i < _audio.Length; i++)
            {
                var track = _config.tracks[i];
                var clip = _audio[i].Source.clip;
                var onRole = track.audio.PlaysOn(networkClient.LocalRole);
                var cue = cueClock.CurrentCue;
                if (started && onRole && cue >= track.cue && cue <= track.LastCue)
                {
                    var first = cue == track.cue;
                    // 第一段跟 CUE 時間對齊；之後的段落接著上一幀的位置往下播（中途才進來就從這段已過時間開始）
                    // （接著播時直接用聲音自己目前的位置，不會因為幀時間和音訊時鐘的誤差累積而跳一下）
                    var src = _audio[i].Source;
                    var clipTime = first ? cueClock.Elapsed
                        : src.isPlaying ? src.time
                        : _active[i] ? _lastClipTime[i] + Time.deltaTime
                        : cueClock.Elapsed;
                    var fade = first ? FadeGain(track, cueClock.Elapsed, clip != null && !track.loop ? clip.length : 0f) : 1f;
                    if (track.fadeOutAtCueEndSeconds > 0f && cue == track.LastCue && cueClock.Duration > 0f)
                    {
                        fade *= Smooth((cueClock.Duration - cueClock.Elapsed) / track.fadeOutAtCueEndSeconds);
                    }

                    _lastGain[i] = track.audio.volume * fade;
                    _lastClipTime[i] = clipTime;
                    _release[i] = track.releaseSeconds;
                    _active[i] = true;
                    _audio[i].Update(fade > 0f, clipTime, _lastGain[i] * SeaGain(track) * HandsGain(track) * AmbGain(track));
                }
                else if (started && onRole && _release[i] > 0f && _lastGain[i] > 0f)
                {
                    _active[i] = false;
                    // 剛離開這段 CUE：照原本的速度繼續播、淡出（水下／水上照樣跟著頭的位置交叉淡化）
                    _release[i] -= Time.deltaTime;
                    _lastClipTime[i] += Time.deltaTime;
                    var t = Mathf.Clamp01(_release[i] / Mathf.Max(track.releaseSeconds, 0.01f));
                    _audio[i].Update(_release[i] > 0f, _lastClipTime[i], _lastGain[i] * Smooth(t) * SeaGain(track) * HandsGain(track) * AmbGain(track));
                }
                else
                {
                    _release[i] = 0f;
                    _active[i] = false;
                    _audio[i].Update(false, 0f, 0f);
                }
            }
        }

        // 頭在水面下的比例：交界 band 公尺內按深度線性混，再隨時間平滑
        private void UpdateUnderwater()
        {
            var depth = sea != null ? sea.HeadDepthMeters : float.NegativeInfinity;
            var band = Mathf.Max(_config.seaCrossfadeBandMeters, 0.001f);
            var target = float.IsNegativeInfinity(depth) ? 0f : Mathf.Clamp01(depth / band + 0.5f);
            _underwater = _config.seaCrossfadeSeconds > 0f
                ? Mathf.MoveTowards(_underwater, target, Time.deltaTime / _config.seaCrossfadeSeconds)
                : target;
        }

        private void UpdateHands()
        {
            if (handsLink == null)
            {
                return;
            }

            var v = networkClient.LocalRole == Role.Performer ? handsLink.RemoteVolume(remotePose) : handsLink.Volume;
            _handsOpen = Mathf.MoveTowards(_handsOpen, v <= 0f ? 0f : 1f,
                Time.deltaTime / Mathf.Max(_config.ambHandsMuteFadeSeconds, 0.01f));
            var target = _config.handsVolumeRangeDb <= 0f ? Mathf.Clamp01(v)
                : v <= 0f ? 0f : Mathf.Pow(10f, (Mathf.Clamp01(v) - 1f) * _config.handsVolumeRangeDb / 20f);
            _hands = _config.handsSmoothingSeconds > 0f
                ? Mathf.Lerp(_hands, target, 1f - Mathf.Exp(-Time.deltaTime / _config.handsSmoothingSeconds))
                : target;
        }

        private float HandsGain(CueSoundtrackEntry track)
        {
            if (track.handsControl)
            {
                return _hands;
            }

            if (AmbGroup(track) == 0)
            {
                return 1f;
            }

            return _config.ambHandsMode switch
            {
                "mute" => _handsOpen,
                "follow" => _hands,
                _ => 1f,
            };
        }

        // 等功率交叉淡化（兩軌加起來的響度大致不變）
        private float SeaGain(CueSoundtrackEntry track) => track.seaMix switch
        {
            "underwater" => Mathf.Sin(_underwater * Mathf.PI * 0.5f),
            "above" => Mathf.Cos(_underwater * Mathf.PI * 0.5f),
            _ => 1f,
        };

        // 淡入、淡出、聲音結尾淡出三者相乘（smoothstep，不會一下子變大聲或小聲）
        private static float FadeGain(CueSoundtrackEntry track, float elapsed, float clipLength)
        {
            var gain = 1f;
            if (track.fadeInSeconds > 0f)
            {
                gain *= Smooth(elapsed / track.fadeInSeconds);
            }

            if (track.fadeOutSeconds > 0f)
            {
                gain *= 1f - Smooth((elapsed - track.fadeOutStartSeconds) / track.fadeOutSeconds);
            }

            if (track.fadeOutAtClipEndSeconds > 0f && clipLength > 0f)
            {
                gain *= Smooth((clipLength - elapsed) / track.fadeOutAtClipEndSeconds);
            }

            return gain;
        }

        private static float Smooth(float x)
        {
            var t = Mathf.Clamp01(x);
            return t * t * (3f - 2f * t);
        }

        private AudioClip FindClip(CueSoundtrackEntry track)
        {
            if (clips == null)
            {
                return null;
            }

            var id = track.clipId ?? "";
            foreach (var c in clips)
            {
                if (id != "" ? c.id == id : c.cue == track.cue && string.IsNullOrEmpty(c.id))
                {
                    return c.clip;
                }
            }

            return null;
        }
    }
}
