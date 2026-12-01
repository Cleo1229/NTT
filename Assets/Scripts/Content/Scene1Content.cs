using System;
using NTT.Body;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class Scene1Config
    {
        // 聲音播放位置（doc/06 第五節第 1 點，待確認）："headset" = 頭盔本機播；"speaker" = 由 Max 送喇叭，頭盔不播
        public string playbackLocation = "headset";

        // 在哪些角色的頭盔上播（playbackLocation = "headset" 時才有用）。
        // 盤點確認：體驗者聽得到的聲音表演者也要聽到；兩台都依 CUE 時間對齊播放，所以是同步的
        public string[] playOnRoles = { "experiencer", "performer" };

        // 環境音綁在表演者身上（盤點確認）：Unity 3D 音效。2026-11-24 使用者指示分成三層：頭／腰／腳各一個聲源，
        // 各自一個音檔（先都放原本的 cue1_有機空間，命名三種，之後換成不同的聲音）
        public float ambientBaseVolume = 1f;
        public Scene1AmbientLayer[] ambientLayers =
        {
            new() { name = "head", overrideFile = "cue1_ambient_head", bodyPart = "head", volume = 0.34f, fallbackBelowHeadMeters = 0f },
            new() { name = "waist", overrideFile = "cue1_ambient_waist", bodyPart = "hips", volume = 0.34f, fallbackBelowHeadMeters = 0.7f },
            new() { name = "feet", overrideFile = "cue1_ambient_feet", bodyPart = "feet", volume = 0.34f, fallbackBelowHeadMeters = 1.5f },
        };
        // 靠近表演者、改由雙手控制音量的判斷用哪一層的位置（舊版是胸口）
        public string handsControlLayer = "waist";
        // Unity 3D 音效的距離衰減："logarithmic" | "linear"；minDistance 以內不衰減，maxDistance 以外不再變小
        public string ambientRolloff = "logarithmic";
        public float ambientMinDistanceMeters = 1f;
        public float ambientMaxDistanceMeters = 15f;

        // 靠近表演者到觸發距離內，改由雙手距離控制音量（盤點確認的互動邏輯）
        public ProximityHandsGainConfig handsControl = new();

        // 敘事聲音在 CUE1 開始後幾秒播放（doc/06 第五節第 6 點，待確認）
        public float narrationDelaySeconds = 0f;
        public float narrationVolume = 1f;

        // 播放位置跟 CUE 時間差超過這麼多秒就跳過去對齊（中途跳段、卡頓）
        public float resyncThresholdSeconds = 0.3f;
    }

    [Serializable]
    public class Scene1AmbientLayer
    {
        // 名字（對應 Inspector 的 head／waist／feet 聲音）
        public string name = "head";
        // 現場換聲音（不用重新 build）：頭盔 audio/ 資料夾裡這個檔名（.wav／.ogg／.mp3）存在就用它（ExternalAudio）
        public string overrideFile = "";
        // 跟著表演者身體哪裡："head"＝頭／"hips"＝骨盆／"feet"＝兩腳中間（Body Tracking＋mocopi 腿）
        public string bodyPart = "head";
        // 三層都是同一個音檔時，三個加起來大約等於原本一個的大小（0.34 × 3）；換成不同音檔後再各自調
        public float volume = 0.34f;
        // 沒有表演者身體資料時，改放在頭往下這麼多公尺
        public float fallbackBelowHeadMeters;
    }

    /// <summary>
    /// CUE1→2 SCENE1 有機空間（doc/06 第三節）的聲音：
    /// - 環境音：CUE1 開始播放，綁在表演者身上用 Unity 3D 音效；靠近到觸發距離內後由體驗者雙手距離控制大小
    ///   （盤點確認）。中途進入/跳段時從 CUE 已過時間的位置開始播。
    /// - 敘事聲音：素材還沒有，先留介面（clip 沒指定就不播）。
    /// 空間蠕動由 OrganicWaveDriver 依 <see cref="IsSoundPlaying"/> 控制；波形 avatar 由 PerformerWaveformAvatar 負責。
    /// 表演者頭盔也播（同步）：音量一律從「體驗者」的角度算——表演者頭盔用收到的體驗者頭與雙手位置，
    /// 兩邊聽到的大小才會一樣。
    /// </summary>
    public sealed class Scene1Content : MonoBehaviour, IContentSound
    {
        public const string ConfigFileName = "scene1_config.json";
        private const int Cue = 1;

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;

        [Tooltip("表演者位置（環境音聲源跟著它）。")]
        [SerializeField] private RemotePoseSmoother remotePose;

        [Tooltip("雙手距離音量來源。")]
        [SerializeField] private ExperiencerHandsLink handsLink;

        [Tooltip("CenterEyeAnchor（體驗者的頭，用來判斷是否進入觸發距離）。")]
        [SerializeField] private Transform localHead;

        [Tooltip("舊版單一環境音；三層哪一層沒指定就用它。")]
        [SerializeField] private AudioClip ambientClip;

        [Tooltip("三層環境音：頭／腰／腳（Assets/SFX/cue1_ambient_head|waist|feet.wav）。")]
        [SerializeField] private AudioClip ambientHeadClip;
        [SerializeField] private AudioClip ambientWaistClip;
        [SerializeField] private AudioClip ambientFeetClip;

        [Tooltip("表演者的身體（腰、腳的位置）；沒有資料就用頭往下推。")]
        [SerializeField] private BodyTrackingSync bodySync;

        // PLACEHOLDER: 敘事聲音（素材還沒有）
        [Tooltip("敘事聲音，素材還沒有，空著就不播。")]
        [SerializeField] private AudioClip narrationClip;

        /// <summary>環境音或敘事聲音是否正在播（喇叭模式時＝CUE1 進行中）。</summary>
        public bool IsSoundPlaying { get; private set; }

        /// <summary>體驗者是否在觸發距離內、正用雙手控制環境音。</summary>
        public bool HandsControlling => _handsGain != null && _handsGain.InRange;

        private Scene1Config _config;
        private CueSyncedAudio[] _layers;
        private CueSyncedAudio _narration;
        private ProximityHandsGain _handsGain;
        private GameObject _bodyCharacter;
        private Animator _bodyAnimator;

        private void Start()
        {
            _config = ContentConfigLoader.Load<Scene1Config>(ConfigFileName);
            _layers = new CueSyncedAudio[_config.ambientLayers.Length];
            for (var i = 0; i < _layers.Length; i++)
            {
                var layer = _config.ambientLayers[i];
                var layerAudio = new CueSyncedAudio(transform, $"Ambient_{layer.name}", ClipFor(layer.name) ?? ambientClip,
                    _config.resyncThresholdSeconds, spatialBlend: 1f);
                layerAudio.Source.rolloffMode = _config.ambientRolloff == "linear" ? AudioRolloffMode.Linear : AudioRolloffMode.Logarithmic;
                layerAudio.Source.minDistance = _config.ambientMinDistanceMeters;
                layerAudio.Source.maxDistance = _config.ambientMaxDistanceMeters;
                ExternalAudio.TryOverride(this, layerAudio, layer.overrideFile);
                _layers[i] = layerAudio;
            }
            _narration = new CueSyncedAudio(transform, "Narration", narrationClip, _config.resyncThresholdSeconds);
            _handsGain = new ProximityHandsGain(_config.handsControl);
        }

        private void Update()
        {
            var inCue = networkClient.HasStarted && cueClock.HasCue && cueClock.CurrentCue == Cue;
            var playHere = inCue && _config.playbackLocation == "headset" &&
                Array.IndexOf(_config.playOnRoles, networkClient.LocalRole.ToWireString()) >= 0;

            // 三層聲源跟著表演者的頭／腰／腳：體驗者頭盔用收到的表演者，表演者頭盔就是自己
            var performerIsLocal = networkClient.LocalRole == Role.Performer;
            var head = performerIsLocal ? localHead.position : remotePose.Head.position;
            if (performerIsLocal || remotePose.HasPose)
            {
                var animator = PerformerAnimator(performerIsLocal);
                for (var i = 0; i < _layers.Length; i++)
                {
                    _layers[i].Source.transform.position = LayerPosition(_config.ambientLayers[i], head, animator);
                }
            }

            // 音量從體驗者的角度算：體驗者頭盔用自己的頭與雙手；表演者頭盔用收到的體驗者頭與雙手
            Vector3 experiencerHead;
            float experiencerHandsVolume;
            if (networkClient.LocalRole == Role.Experiencer)
            {
                experiencerHead = localHead.position;
                experiencerHandsVolume = handsLink.Volume;
            }
            else
            {
                experiencerHead = remotePose.Head.position;
                experiencerHandsVolume = handsLink.RemoteVolume(remotePose);
            }

            var gain = _handsGain.Update(experiencerHead, HandsControlPosition(head), experiencerHandsVolume, Time.deltaTime);
            var anyPlaying = false;
            for (var i = 0; i < _layers.Length; i++)
            {
                var layerAudio = _layers[i];
                var volume = _config.ambientBaseVolume * _config.ambientLayers[i].volume * gain;
                if (performerIsLocal)
                {
                    // 表演者頭盔照體驗者聽到的音量播（盤點確認）：聲源就在表演者自己身上，用 3D 音效的話
                    // 表演者永遠聽到最大聲；改成 2D，距離衰減依「體驗者到聲源」的距離自己算（跟 Unity 3D 音效同一套公式）
                    layerAudio.Source.spatialBlend = 0f;
                    volume *= DistanceAttenuation(Vector3.Distance(experiencerHead, layerAudio.Source.transform.position));
                }
                else
                {
                    layerAudio.Source.spatialBlend = 1f;
                }

                layerAudio.Update(playHere, cueClock.Elapsed, volume);
                anyPlaying |= layerAudio.IsPlaying;
            }

            _narration.Update(playHere, cueClock.Elapsed - _config.narrationDelaySeconds, _config.narrationVolume);

            IsSoundPlaying = _config.playbackLocation == "speaker"
                ? inCue
                : anyPlaying || _narration.IsPlaying;
        }

        private AudioClip ClipFor(string layerName) => layerName switch
        {
            "head" => ambientHeadClip,
            "waist" => ambientWaistClip,
            "feet" => ambientFeetClip,
            _ => null,
        };

        private Vector3 HandsControlPosition(Vector3 head)
        {
            for (var i = 0; i < _layers.Length; i++)
            {
                if (_config.ambientLayers[i].name == _config.handsControlLayer)
                {
                    return _layers[i].Source.transform.position;
                }
            }

            return head;
        }

        // 表演者的 Body Tracking 角色（表演者頭盔＝自己的身體、體驗者頭盔＝收到的身體）；沒有有效資料就回傳 null
        private Animator PerformerAnimator(bool performerIsLocal)
        {
            if (bodySync == null)
            {
                return null;
            }

            var character = performerIsLocal ? bodySync.LocalCharacter : bodySync.RemoteCharacter;
            if (character != _bodyCharacter)
            {
                _bodyCharacter = character;
                _bodyAnimator = null;
                if (character != null)
                {
                    foreach (var a in character.GetComponentsInChildren<Animator>(true))
                    {
                        if (a.isHuman)
                        {
                            _bodyAnimator = a;
                            break;
                        }
                    }
                }
            }

            if (_bodyAnimator == null)
            {
                return null;
            }

            if (performerIsLocal)
            {
                var provider = character.GetComponent<Meta.XR.Movement.Retargeting.MetaSourceDataProvider>();
                return provider != null && provider.IsPoseValid() ? _bodyAnimator : null;
            }

            return bodySync.HasRemoteBody ? _bodyAnimator : null;
        }

        private static Vector3 LayerPosition(Scene1AmbientLayer layer, Vector3 head, Animator animator)
        {
            if (animator != null)
            {
                if (layer.bodyPart == "hips")
                {
                    var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                    if (hips != null)
                    {
                        return hips.position;
                    }
                }
                else if (layer.bodyPart == "feet")
                {
                    var left = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                    var right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                    if (left != null && right != null)
                    {
                        return (left.position + right.position) * 0.5f;
                    }
                }
            }

            return head + Vector3.down * layer.fallbackBelowHeadMeters;
        }

        private float DistanceAttenuation(float distance) =>
            AudioRolloff.Attenuation(_config.ambientRolloff, _config.ambientMinDistanceMeters, _config.ambientMaxDistanceMeters, distance);
    }
}
