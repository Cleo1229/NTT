using System;
using System.Collections.Generic;
using NTT.Network;
using NTT.Objects;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class ObjectLayerSoundsConfig
    {
        // 在哪些角色的頭盔上播（兩台都播、依 Server 給的開始時間對齊，所以是同步的）
        public string[] playOnRoles = { "experiencer", "performer" };

        // 只在這個 CUE 播（Server 的 object_layers.cue）；離開就 endFadeSeconds 淡出
        public int cue = 3;

        public float volume = 1f;

        // 換軌時舊的淡出、新的淡入（交叉淡化）的秒數
        public float crossfadeSeconds = 0.3f;

        // 結束（Server 把那一槽清成 0，或離開 CUE3）時淡出的秒數：原本 Max 在 CUE4 開頭 6 秒淡出，跟 CUE4 聲音重疊
        public float endFadeSeconds = 6f;

        // 現場換聲音（不用重新 build）：頭盔 audio/ 資料夾裡 <prefix><兩位數編號>.wav／.ogg／.mp3，例如 scene2_07.wav
        public string overrideFilePrefix = "scene2_";

        // 播放位置跟 Server 給的時間差超過這麼多秒就對齊（中途連上、卡頓）
        public float resyncThresholdSeconds = 0.3f;
    }

    /// <summary>
    /// SCENE2（CUE3）物件輪替聲音，2026-11-24 使用者指示從 Max 改到頭盔播：
    /// - 抽哪一軌、什麼時候換、什麼時候結束都由 Server 決定（object_layers，/layer/state 變動時＋每 1 秒）。
    /// - 每個物件一個 3D 聲源跟著物件畫面位置，音軌從 Server 給的開始時間對齊、循環播放，兩台頭盔同步。
    /// - 音量跟物件原本的互動一樣（ObjectSounds）：體驗者靠近最近的物件時由雙手距離控制、靜音的物件 0；
    ///   表演者頭盔照體驗者聽到的大小 2D 播（跟其他頭盔聲音同一套）。
    /// - 換軌 0.3 秒交叉淡化；那一槽清空或離開 CUE3 時 6 秒淡出。
    /// 音檔：Inspector 的 tracks（第 0 個 = 01 號……），可用頭盔 audio/scene2_NN 替換。
    /// </summary>
    public sealed class ObjectLayerSounds : MonoBehaviour
    {
        public const string ConfigFileName = "object_layer_sounds_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private SoundObjectsController objects;
        [SerializeField] private ObjectSounds objectSounds;

        [Tooltip("輪替音檔，第 0 個 = 01 號、第 1 個 = 02 號……（Server object_layers.track_count 要一樣多）。")]
        [SerializeField] private AudioClip[] tracks;

        /// <summary>目前有沒有任何一軌在出聲（含淡出中）。</summary>
        public bool IsSoundPlaying { get; private set; }

        private ObjectLayerSoundsConfig _config;
        private AudioClip[] _clips;
        private LayerSlotState[] _state = Array.Empty<LayerSlotState>();
        private readonly Dictionary<(int, int), Channel> _channels = new();
        private readonly List<SoundObjectsController.ObjectInfo> _list = new();

        private sealed class Voice
        {
            public AudioSource Source;
            public int Track;
            public float Start;
            public float Fade;
            public float FadeTarget;
            public float FadeSeconds;
        }

        // 一個物件的一個槽：兩個聲源輪流用，換軌時交叉淡化
        private sealed class Channel
        {
            public int ObjectId;
            public Voice Active;
            public Voice Other;
        }

        private void Start()
        {
            _config = ContentConfigLoader.Load<ObjectLayerSoundsConfig>(ConfigFileName);
            _clips = tracks != null ? (AudioClip[])tracks.Clone() : Array.Empty<AudioClip>();
            for (var i = 0; i < _clips.Length; i++)
            {
                var index = i;
                ExternalAudio.TryOverride(this, $"{_config.overrideFilePrefix}{i + 1:00}", clip => ReplaceTrack(index, clip));
            }

            networkClient.LayerStateReceived += OnLayerState;
        }

        private void OnDestroy()
        {
            if (networkClient != null)
            {
                networkClient.LayerStateReceived -= OnLayerState;
            }
        }

        private void OnLayerState(LayerSlotState[] state) => _state = state;

        private void ReplaceTrack(int index, AudioClip clip)
        {
            _clips[index] = clip;
            foreach (var channel in _channels.Values)
            {
                foreach (var voice in new[] { channel.Active, channel.Other })
                {
                    if (voice.Track == index + 1)
                    {
                        voice.Source.Stop();
                        voice.Source.clip = clip;
                    }
                }
            }
        }

        private void Update()
        {
            var playHere = networkClient.HasStarted && cueClock.HasCue &&
                Array.IndexOf(_config.playOnRoles, networkClient.LocalRole.ToWireString()) >= 0;
            var inCue = playHere && cueClock.CurrentCue == _config.cue;
            var isExperiencer = networkClient.LocalRole == Role.Experiencer;

            // Server 給的目標：不在 CUE3 一律當成清空（離開 CUE3 時 /layer/state 掉包也會淡出）
            foreach (var s in _state)
            {
                var channel = GetChannel(s.ObjectId, s.Slot);
                var track = inCue ? s.Track : 0;
                Retarget(channel, track, s.StartElapsed);
            }

            if (!inCue)
            {
                foreach (var channel in _channels.Values)
                {
                    Retarget(channel, 0, 0f);
                }
            }

            objects.CollectObjects(_list);
            var paused = cueClock.ServerPaused;
            var any = false;
            foreach (var channel in _channels.Values)
            {
                Transform visual = null;
                foreach (var o in _list)
                {
                    if (o.Id == channel.ObjectId)
                    {
                        visual = o.Visual;
                    }
                }

                var gain = 0f;
                var heard = 0f;
                objectSounds.TryGetObjectVolume(channel.ObjectId, out gain, out heard);

                foreach (var voice in new[] { channel.Active, channel.Other })
                {
                    if (visual != null)
                    {
                        voice.Source.transform.position = visual.position;
                    }

                    // 體驗者：3D 音效自己衰減；表演者：2D，照體驗者聽到的大小
                    voice.Source.spatialBlend = isExperiencer ? 1f : 0f;
                    var objectVolume = isExperiencer ? gain : heard;
                    any |= UpdateVoice(voice, playHere && visual != null, paused, objectVolume);
                }
            }

            IsSoundPlaying = any;
        }

        private void Retarget(Channel channel, int track, float start)
        {
            var active = channel.Active;
            var same = active.Track == track && (track == 0 || Mathf.Abs(active.Start - start) < 0.5f);
            if (same)
            {
                return;
            }

            if (track == 0)
            {
                // 清空：目前這軌慢慢淡出
                FadeTo(active, 0f, _config.endFadeSeconds);
                active.Track = 0;
                return;
            }

            // 換軌：舊的交叉淡出（換到另一個聲源），新的從 Server 給的時間開始淡入
            var old = channel.Active;
            channel.Active = channel.Other;
            channel.Other = old;
            if (old.Track != 0 || old.Fade > 0f)
            {
                FadeTo(old, 0f, _config.crossfadeSeconds);
            }

            var next = channel.Active;
            next.Source.Stop();
            next.Track = track;
            next.Start = start;
            next.Source.clip = track >= 1 && track <= _clips.Length ? _clips[track - 1] : null;
            next.Fade = 0f;
            FadeTo(next, 1f, _config.crossfadeSeconds);
        }

        private static void FadeTo(Voice voice, float target, float seconds)
        {
            voice.FadeTarget = target;
            voice.FadeSeconds = seconds;
        }

        // 回傳這個聲源是否在出聲
        private bool UpdateVoice(Voice voice, bool playHere, bool paused, float objectVolume)
        {
            var step = voice.FadeSeconds > 0f ? Time.deltaTime / voice.FadeSeconds : 1f;
            voice.Fade = Mathf.MoveTowards(voice.Fade, voice.FadeTarget, step);

            var source = voice.Source;
            var clip = source.clip;
            if (!playHere || clip == null || voice.Fade <= 0f)
            {
                if (source.isPlaying)
                {
                    source.Stop();
                }

                return false;
            }

            source.volume = Mathf.Clamp01(_config.volume * objectVolume * voice.Fade);

            if (paused)
            {
                if (source.isPlaying)
                {
                    source.Pause();
                }

                return false;
            }

            // 淡出中（已清空或換掉）就讓它自然播完淡出，不再對時間（離開 CUE3 後 CUE 時間會歸零）
            var target = voice.FadeTarget > 0f;
            var clipTime = Mathf.Repeat(cueClock.Elapsed - voice.Start, clip.length);
            if (!source.isPlaying)
            {
                if (source.time > 0f && !target)
                {
                    source.UnPause();
                }
                else
                {
                    source.time = clipTime;
                    source.Play();
                }
            }
            else if (target)
            {
                var d = Mathf.Abs(source.time - clipTime);
                if (Mathf.Min(d, clip.length - d) > _config.resyncThresholdSeconds)
                {
                    source.time = clipTime;
                }
            }

            return true;
        }

        private Channel GetChannel(int objectId, int slot)
        {
            if (_channels.TryGetValue((objectId, slot), out var channel))
            {
                return channel;
            }

            channel = new Channel { ObjectId = objectId, Active = CreateVoice(objectId, slot, "A"), Other = CreateVoice(objectId, slot, "B") };
            _channels[(objectId, slot)] = channel;
            return channel;
        }

        private Voice CreateVoice(int objectId, int slot, string suffix)
        {
            var go = new GameObject($"LayerSound_{objectId}_{slot}{suffix}");
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 1f;
            source.rolloffMode = objectSounds.Rolloff == "linear" ? AudioRolloffMode.Linear : AudioRolloffMode.Logarithmic;
            source.minDistance = objectSounds.MinDistanceMeters;
            source.maxDistance = objectSounds.MaxDistanceMeters;
            return new Voice { Source = source };
        }
    }
}
