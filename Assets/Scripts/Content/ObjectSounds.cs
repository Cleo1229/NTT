using System;
using System.Collections.Generic;
using NTT.Network;
using NTT.Objects;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class ObjectSoundsConfig
    {
        // 聲音在哪裡播：使用者指示改成 "max"（頭盔不出聲，體驗者頭盔把算好的音量送給 Server→Max）；
        // "headset" = 舊做法，兩台頭盔自己播（playOnRoles）
        public string soundOutput = "max";
        public string[] playOnRoles = { "experiencer", "performer" };

        // 體驗者頭盔送 /object/control（每個物件的音量＋拇指小指數值）給 Server 的頻率
        public float controlSendHz = 20f;

        // 拇指指尖與小指指尖的距離換成 0–1（使用者指示：靠近物件時用它調變聲音，數值給 Max）：
        // min 以下 = 0、max 以上 = 1。只在這些 CUE 更新（SCENE2：CUE3–4），其他時候維持最後的值
        public int[] modCues = { 3, 4 };
        public float modMinMeters = 0.02f;
        public float modMaxMeters = 0.15f;

        // 手（手掌中心）碰到物件：距離小於 trigger 就送一次 /object/trigger（Max 播提示音），
        // 離開到 rearm 以外才能再觸發。只在這些 CUE
        public int[] triggerCues = { 3, 4 };
        public float triggerDistanceMeters = 0.2f;
        public float triggerRearmMeters = 0.25f;
        // 碰觸距離倍率（乘在 trigger／rearm 上）：2026-11-24 物件放大 1.5 倍（SoundObjectsConfig.sizeScale），碰觸範圍跟著放大。
        // 新欄位，頭盔上舊設定檔不用刪
        public float touchScale = 1.5f;
        public float baseVolume = 1f;

        // Unity 3D 音效的距離衰減（每個物件一個聲源，聽得出是哪個物件在響）
        public string rolloff = "logarithmic";
        public float minDistanceMeters = 0.3f;
        public float maxDistanceMeters = 6f;

        // 靠近物件（體驗者頭到物件的水平距離小於這個值）後，最近的那一個物件改由雙手距離控制音量
        public ProximityHandsGainConfig handsControl = new() { triggerDistanceMeters = 0.5f, gainSmoothingSeconds = 0.3f };

        // 雙手音量低於這個值、持續這麼久 → 把那個物件靜音（SCENE3 才生效；靜音後要表演者拿起來才打開）
        public float muteBelowHandsVolume = 0.05f;
        public float muteHoldSeconds = 0.3f;

        // SCENE2 物件疊加聲音（doc/01）：正在控制某個物件時，雙手合起（兩手距離小於 close 並停留 closeMinSeconds）
        // 再打開（距離大於 open）＝對那個物件互動一次，送 /event object_interact id；加軌、換軌、結束都由 Server 決定。
        // 用兩手錨點（手腕附近）距離判斷，跟 CUE0／CUE7 合掌（hands_open_close closeThresholdMeters 0.15）同一個尺度。
        // 2026-11-21 現場：原本用「雙手音量 < 0.05」＝兩手錨點 3cm 以內，合掌時手腕還隔 5–8cm、追蹤又常斷，幾乎永遠判定不到，
        // 第二軌一直沒加上去；改成距離（欄位改名，頭盔上舊設定檔的舊欄位自動不用）
        public int[] interactCues = { 3 };
        public float interactCloseBelowMeters = 0.15f;
        public float interactCloseMinSeconds = 0.1f;
        public float interactOpenAboveMeters = 0.25f;

        // 體驗者手上標記的亮度提示：離最近的（未靜音）物件 near 以內最亮、far 以外最暗（盤點確認，跟 SCENE1 靠近表演者同一套）
        public float proximityNearMeters = 0.3f;
        public float proximityFarMeters = 2f;

        // 可以控制某個物件時，物件跟手上標記一起漸亮成同一個顏色（盤點確認），亮度跟著雙手音量變化
        public Color highlightColor = new(0.55f, 0.85f, 1f, 1f);
        public float highlightFadeSeconds = 0.5f;
        // 物件的發光亮度（Twinkle _Brightness）：雙手音量 0 → 1 對應 min → max
        public float highlightObjectBrightnessMin = 1f;
        public float highlightObjectBrightnessMax = 8f;
        // 物件亮度跟著雙手音量時的平滑（每秒往目標靠多少比例），避免手部追蹤小抖動讓亮度一直跳
        public float highlightBrightnessSmoothing = 8f;

        // 播放位置跟 CUE 時間差超過這麼多秒就對齊
        public float resyncThresholdSeconds = 0.3f;
    }

    /// <summary>
    /// SCENE2/3 聲音物件的聲音（盤點確認的互動邏輯，跟 SCENE1 表演者身上的聲音同一套）：
    /// - 每個物件一個 Unity 3D 聲源，跟著物件位置，兩台頭盔依 CUE 時間同步循環播放。
    /// - 體驗者靠近某個物件到觸發距離內，最近的那一個改由體驗者雙手距離控制音量。
    /// - 在範圍內雙手合起（音量趨近 0）並停一下 → 送靜音請求（Server 決定），之後維持靜音，
    ///   要表演者用波形圓環拿起來才重新打開。靜音只在 SCENE3 生效（系統的互動閘門）。
    /// - SCENE2（CUE3）在範圍內雙手合起再打開 → 送 /event object_interact，Server 依此在 Max 疊加／替換音軌。
    /// - 聲音改在 Max 播（使用者指示）：體驗者頭盔把每個物件算好的音量（雙手控制 × 距離衰減，靜音 = 0）
    ///   和拇指小指數值用 /object/control 送給 Server→Max；手掌碰到物件時送 /object/trigger（Max 播提示音）。
    ///   soundOutput 設成 "headset" 時才回到頭盔自己播的舊做法。
    /// </summary>
    public sealed class ObjectSounds : MonoBehaviour
    {
        public const string ConfigFileName = "object_sounds_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private SoundObjectsController objects;
        [SerializeField] private ExperiencerHandsLink handsLink;
        [SerializeField] private RemotePoseSmoother remotePose;

        [Tooltip("CenterEyeAnchor（自己的頭）。")]
        [SerializeField] private Transform localHead;

        [Tooltip("體驗者自己的左右手（拇指小指距離、手掌碰物件用）。")]
        [SerializeField] private OVRHand leftHand;
        [SerializeField] private OVRHand rightHand;

        // PLACEHOLDER: 各物件的聲音（素材還沒有）
        [Tooltip("各物件的聲音，第 0 個給 id 1、第 1 個給 id 2……；空著的物件不出聲。")]
        [SerializeField] private AudioClip[] objectClips;

        /// <summary>目前被雙手控制音量的物件 id（沒有則 -1）。</summary>
        public int ControlledObjectId { get; private set; } = -1;

        /// <summary>體驗者離最近的未靜音物件有多近 0–1（越近越大），給手上標記亮度用；沒有物件時 0。</summary>
        public float Proximity { get; private set; }

        /// <summary>手上標記的高亮程度 0–1（正在控制某個物件時漸亮到 1），跟物件的高亮同步。</summary>
        public float HighlightWeight { get; private set; }

        /// <summary>高亮顏色（物件跟手上標記同一個）。</summary>
        public Color HighlightColor => _config != null ? _config.highlightColor : Color.white;

        /// <summary>目前雙手音量 0–1（高亮時標記亮度跟著它）。</summary>
        public float HandsVolume { get; private set; }

        /// <summary>
        /// 某個物件現在的音量（給頭盔播的 SCENE2 輪替聲音 ObjectLayerSounds 用）：
        /// gain＝雙手控制（只有被控制的那個）× 靜音（靜音 = 0），不含距離衰減（體驗者頭盔用 3D 音效自己衰減）；
        /// heard＝體驗者實際聽到的大小（再乘體驗者到物件的距離衰減，表演者頭盔 2D 播用這個）。
        /// </summary>
        public bool TryGetObjectVolume(int id, out float gain, out float heard)
        {
            var ok = _gainVolume.TryGetValue(id, out gain);
            _sendVolume.TryGetValue(id, out heard);
            return ok;
        }

        /// <summary>3D 音效距離衰減設定（ObjectLayerSounds 跟物件聲音用同一套）。</summary>
        public string Rolloff => _config != null ? _config.rolloff : "logarithmic";
        public float MinDistanceMeters => _config != null ? _config.minDistanceMeters : 0.3f;
        public float MaxDistanceMeters => _config != null ? _config.maxDistanceMeters : 6f;

        /// <summary>各物件目前的拇指小指數值 0–1（給 Max 調變聲音）。</summary>
        public IReadOnlyDictionary<int, float> ModValues => _mod;

        private readonly Dictionary<int, float> _highlight = new();
        private readonly Dictionary<int, float> _mod = new();
        private readonly Dictionary<int, float> _sendVolume = new();
        private readonly Dictionary<int, float> _gainVolume = new();
        private readonly HashSet<int> _touching = new();
        private float _sendTimer;
        private float _smoothedHandsVolume = -1f;

        private ObjectSoundsConfig _config;
        private readonly List<SoundObjectsController.ObjectInfo> _list = new();
        private readonly Dictionary<int, Voice> _voices = new();

        private sealed class Voice
        {
            public AudioSource Source;
            public ProximityHandsGain Gain;
            public float ClosedTime;
            public bool MuteRequested;
            public float InteractClosedTime;
            public bool InteractArmed;
        }

        private void Start()
        {
            _config = ContentConfigLoader.Load<ObjectSoundsConfig>(ConfigFileName);
        }

        private void Update()
        {
            objects.CollectObjects(_list);
            var started = networkClient.HasStarted && cueClock.HasCue;
            var isExperiencer = networkClient.LocalRole == Role.Experiencer;
            var playHere = started && objects.ObjectsVisible && _config.soundOutput == "headset" &&
                Array.IndexOf(_config.playOnRoles, networkClient.LocalRole.ToWireString()) >= 0;

            // 一律從體驗者的角度算（表演者頭盔用收到的體驗者頭與雙手）
            Vector3 experiencerHead;
            float handsVolume;
            if (isExperiencer)
            {
                experiencerHead = localHead.position;
                handsVolume = handsLink.Volume;
            }
            else
            {
                experiencerHead = remotePose.Head.position;
                handsVolume = handsLink.RemoteVolume(remotePose);
            }

            // 觸發範圍內最近的（未靜音）物件才受雙手控制
            ControlledObjectId = -1;
            var nearest = float.MaxValue;
            var nearestId = -1;
            foreach (var o in _list)
            {
                if (o.Muted || !objects.ObjectsVisible)
                {
                    continue;
                }

                var p = o.Transform.position;
                var d = new Vector2(experiencerHead.x - p.x, experiencerHead.z - p.z).magnitude;
                if (d < nearest)
                {
                    nearest = d;
                    nearestId = o.Id;
                }
            }

            if (nearestId >= 0 && nearest < _config.handsControl.triggerDistanceMeters)
            {
                ControlledObjectId = nearestId;
            }

            Proximity = nearestId >= 0
                ? 1f - Mathf.InverseLerp(_config.proximityNearMeters, _config.proximityFarMeters, nearest)
                : 0f;

            HandsVolume = handsVolume;
            UpdateHighlights(handsVolume);

            foreach (var o in _list)
            {
                var voice = GetVoice(o.Id);
                voice.Source.transform.position = o.Visual.position;

                // 只有被控制的那個用雙手音量；其他的增益回到 1（跨邊界時平滑）
                var controlled = o.Id == ControlledObjectId;
                var gain = voice.Gain.Update(experiencerHead, controlled ? o.Transform.position : experiencerHead + Vector3.one * 1000f,
                    handsVolume, Time.deltaTime);

                var volume = o.Muted ? 0f : _config.baseVolume * gain;
                _gainVolume[o.Id] = volume;

                // 送給 Max 的音量：體驗者聽到的大小（雙手控制 × 跟物件的距離衰減，靜音 = 0）
                _sendVolume[o.Id] = volume * AudioRolloff.Attenuation(_config.rolloff, _config.minDistanceMeters, _config.maxDistanceMeters,
                    Vector3.Distance(experiencerHead, o.Transform.position));

                if (!isExperiencer)
                {
                    voice.Source.spatialBlend = 0f;
                    volume *= AudioRolloff.Attenuation(_config.rolloff, _config.minDistanceMeters, _config.maxDistanceMeters,
                        Vector3.Distance(experiencerHead, o.Transform.position));
                }
                else
                {
                    voice.Source.spatialBlend = 1f;
                }

                UpdatePlayback(voice.Source, playHere && !o.Muted, volume);

                // 靜音判定只在體驗者頭盔做（送事件，Server 決定）
                if (isExperiencer && controlled && objects.InteractionEnabled && !o.Muted)
                {
                    voice.ClosedTime = handsVolume < _config.muteBelowHandsVolume ? voice.ClosedTime + Time.deltaTime : 0f;
                    if (voice.ClosedTime >= _config.muteHoldSeconds && !voice.MuteRequested)
                    {
                        objects.RequestMute(o.Id);
                        voice.MuteRequested = true;
                    }
                }
                else
                {
                    voice.ClosedTime = 0f;
                }

                if (isExperiencer && controlled && !o.Muted && Array.IndexOf(_config.interactCues, cueClock.CurrentCue) >= 0)
                {
                    UpdateInteract(o.Id, voice, handsLink.HandsDistance);
                }
                else
                {
                    voice.InteractClosedTime = 0f;
                    voice.InteractArmed = false;
                }

                // 請求已生效（變靜音）或離開控制範圍 → 清掉，之後表演者重新打開時可以再靜音一次；
                // 還在範圍內但 Server 沒接受就先不重送，避免每幀狂送
                if (o.Muted || !controlled)
                {
                    voice.MuteRequested = false;
                }
            }

            if (isExperiencer && started && objects.ObjectsVisible)
            {
                UpdateMod();
                UpdateTriggers();
                SendControl();
            }
            else
            {
                _touching.Clear();
            }
        }

        // 雙手合起停一下 → 打開的那一刻送一次互動（中間值不動，避免在門檻附近抖動重複觸發）
        private void UpdateInteract(int id, Voice voice, float handsDistance)
        {
            if (handsDistance < _config.interactCloseBelowMeters)
            {
                voice.InteractClosedTime += Time.deltaTime;
                if (voice.InteractClosedTime >= _config.interactCloseMinSeconds)
                {
                    voice.InteractArmed = true;
                }
            }
            else if (handsDistance > _config.interactOpenAboveMeters)
            {
                if (voice.InteractArmed)
                {
                    Debug.Log($"[ObjectSounds] 物件 {id} 互動（合起再打開）→ /event object_interact");
                    networkClient.SendObjectInteract(id);
                }

                voice.InteractClosedTime = 0f;
                voice.InteractArmed = false;
            }
        }

        // 被控制的物件：離它比較近的那隻手的拇指與小指距離 → 0–1（手沒追蹤到時維持最後的值）
        private void UpdateMod()
        {
            if (ControlledObjectId < 0 || Array.IndexOf(_config.modCues, cueClock.CurrentCue) < 0)
            {
                return;
            }

            var target = Vector3.zero;
            foreach (var o in _list)
            {
                if (o.Id == ControlledObjectId)
                {
                    target = o.Visual.position;
                }
            }

            OVRHand best = null;
            var bestDistance = float.MaxValue;
            foreach (var hand in new[] { leftHand, rightHand })
            {
                var palm = HandJoints.Find(hand, OVRSkeleton.BoneId.XRHand_Palm);
                if (hand == null || !hand.IsTracked || palm == null)
                {
                    continue;
                }

                var d = Vector3.Distance(palm.position, target);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = hand;
                }
            }

            var thumb = HandJoints.Find(best, OVRSkeleton.BoneId.XRHand_ThumbTip);
            var pinky = HandJoints.Find(best, OVRSkeleton.BoneId.XRHand_LittleTip);
            if (thumb != null && pinky != null)
            {
                _mod[ControlledObjectId] = Mathf.InverseLerp(_config.modMinMeters, _config.modMaxMeters,
                    Vector3.Distance(thumb.position, pinky.position));
            }
        }

        // 手掌碰到物件（0.2m 內）的那一刻送一次 trigger；離開到 rearm 以外才能再觸發
        private void UpdateTriggers()
        {
            var active = Array.IndexOf(_config.triggerCues, cueClock.CurrentCue) >= 0;
            foreach (var o in _list)
            {
                var nearest = float.MaxValue;
                foreach (var hand in new[] { leftHand, rightHand })
                {
                    var palm = HandJoints.Find(hand, OVRSkeleton.BoneId.XRHand_Palm);
                    if (hand != null && hand.IsTracked && palm != null)
                    {
                        nearest = Mathf.Min(nearest, Vector3.Distance(palm.position, o.Visual.position));
                    }
                }

                if (_touching.Contains(o.Id))
                {
                    if (nearest > _config.triggerRearmMeters * _config.touchScale)
                    {
                        _touching.Remove(o.Id);
                    }
                }
                else if (nearest < _config.triggerDistanceMeters * _config.touchScale)
                {
                    _touching.Add(o.Id);
                    if (active)
                    {
                        networkClient.SendObjectTrigger(o.Id);
                    }
                }
            }
        }

        private void SendControl()
        {
            _sendTimer += Time.deltaTime;
            if (_config.controlSendHz <= 0f || _sendTimer < 1f / _config.controlSendHz)
            {
                return;
            }

            _sendTimer = 0f;
            foreach (var o in _list)
            {
                _sendVolume.TryGetValue(o.Id, out var volume);
                _mod.TryGetValue(o.Id, out var mod);
                networkClient.SendObjectControl(o.Id, Mathf.Clamp01(volume), mod);
            }
        }

        // 被控制的物件漸亮、其他漸暗；物件亮度跟著雙手音量。手上標記用最亮的那個權重
        private void UpdateHighlights(float handsVolume)
        {
            var step = _config.highlightFadeSeconds > 0f ? Time.deltaTime / _config.highlightFadeSeconds : 1f;
            _smoothedHandsVolume = _smoothedHandsVolume < 0f || _config.highlightBrightnessSmoothing <= 0f
                ? handsVolume
                : Mathf.Lerp(_smoothedHandsVolume, handsVolume, 1f - Mathf.Exp(-_config.highlightBrightnessSmoothing * Time.deltaTime));
            var brightness = Mathf.Lerp(_config.highlightObjectBrightnessMin, _config.highlightObjectBrightnessMax, _smoothedHandsVolume);
            var maxWeight = 0f;
            foreach (var o in _list)
            {
                _highlight.TryGetValue(o.Id, out var w);
                w = Mathf.MoveTowards(w, o.Id == ControlledObjectId ? 1f : 0f, step);
                _highlight[o.Id] = w;
                objects.SetHighlight(o.Id, w, _config.highlightColor, brightness);
                maxWeight = Mathf.Max(maxWeight, w);
            }

            HighlightWeight = maxWeight;
        }

        private Voice GetVoice(int id)
        {
            if (_voices.TryGetValue(id, out var voice))
            {
                return voice;
            }

            var go = new GameObject($"ObjectSound_{id}");
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            var index = id - 1;
            source.clip = objectClips != null && index >= 0 && index < objectClips.Length ? objectClips[index] : null;
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 1f;
            source.rolloffMode = _config.rolloff == "linear" ? AudioRolloffMode.Linear : AudioRolloffMode.Logarithmic;
            source.minDistance = _config.minDistanceMeters;
            source.maxDistance = _config.maxDistanceMeters;

            voice = new Voice { Source = source, Gain = new ProximityHandsGain(_config.handsControl) };
            _voices[id] = voice;
            return voice;
        }

        // 循環播放、跟 CUE 時間對齊（兩台頭盔播到同一個位置）
        private void UpdatePlayback(AudioSource source, bool shouldPlay, float volume)
        {
            source.volume = Mathf.Clamp01(volume);
            if (source.clip == null || !shouldPlay)
            {
                if (source.isPlaying)
                {
                    source.Stop();
                }

                return;
            }

            var clipTime = Mathf.Repeat(cueClock.Elapsed, source.clip.length);
            if (!source.isPlaying)
            {
                source.time = clipTime;
                source.Play();
            }
            else if (Mathf.Abs(source.time - clipTime) > _config.resyncThresholdSeconds &&
                     Mathf.Abs(source.time - clipTime) < source.clip.length - _config.resyncThresholdSeconds)
            {
                source.time = clipTime;
            }
        }
    }
}
