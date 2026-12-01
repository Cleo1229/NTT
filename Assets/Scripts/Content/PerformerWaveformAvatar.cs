using System;
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using NTT.Body;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class PerformerWaveformAvatarConfig
    {
        // 體驗者頭盔上在這些 CUE 顯示表演者的波形 avatar（doc/06：SCENE1 = CUE1）
        public int[] visibleCues = { 1 };

        // /waveform/visible 切換時，材質 visible slider 在 0↔1 之間過渡的秒數（doc/06 二之一第 4 點）
        public float visibleTransitionSeconds = 1.5f;

        // 還沒收到任何 /waveform/visible 之前的狀態（Server 重置時預設是隱藏）
        public bool initialVisible = false;

        // prefab 裡執行時要關掉的子物件（盤點確認：只留波形人體與 WaveSDF）
        public string[] hiddenChildNames = { "Ball", "Star" };

        // WaveSDF（波形人體旁邊那團黑色星形的 VFX）要不要出現。使用者指示（2026-11-15）：從頭到尾都不用出現
        public bool showWaveVfx = false;

        // avatar 根節點（腳底）放在對方頭的正下方地面；找不到 MRUK 地板時用「頭高 - 這個值」
        public float fallbackEyeHeightMeters = 1.6f;
        public float avatarScale = 1f;
    }

    /// <summary>
    /// SCENE1 表演者的波形 avatar（doc/06 二之一第 4 點），只在體驗者頭盔上顯示。
    /// 顯示/隱藏依 /waveform/visible，把 Performer 材質的 visible slider 在 0↔1 之間平滑過渡；
    /// 用 MaterialPropertyBlock 改，不動材質檔。
    ///
    /// avatar 用 BodyTrackingSync 的「對方身體」（Movement SDK 網路角色，上半身由表演者頭盔的 Body Tracking 驅動）。
    /// 有收到身體資料時位置與姿態都由 Body Tracking 決定；還沒收到（或逾時）時退回舊做法：
    /// 停在 T-pose、腳底放在平滑後的對方頭（RemotePoseSmoother）正下方。下半身 mocopi 還沒接。
    /// 顯示/隱藏只切 Renderer，不停用物件，身體同步才會一直跑。
    /// </summary>
    public sealed class PerformerWaveformAvatar : MonoBehaviour
    {
        public const string ConfigFileName = "performer_waveform_avatar_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private RemotePoseSmoother remotePose;

        [Tooltip("對方身體的來源（Body Tracking）。")]
        [SerializeField] private BodyTrackingSync bodySync;

        [Tooltip("Performer 材質上控制顯示的屬性名稱（WaveShader 的 visible slider）。")]
        [SerializeField] private string visibleProperty = "_visible";

        /// <summary>目前的 visible 值 0–1（給之後美術綁其他效果用）。</summary>
        public float VisibleAmount { get; private set; }

        private PerformerWaveformAvatarConfig _config;
        private GameObject _avatar;
        private readonly List<Renderer> _waveRenderers = new();
        private readonly List<GameObject> _vfxObjects = new();
        private readonly List<Renderer> _allRenderers = new();
        private Transform _hips;
        private bool _shown;
        private MaterialPropertyBlock _block;
        private int _visibleId;
        private bool _targetVisible;

        private void Start()
        {
            _config = ContentConfigLoader.Load<PerformerWaveformAvatarConfig>(ConfigFileName);
            _targetVisible = _config.initialVisible;
            VisibleAmount = _targetVisible ? 1f : 0f;
            _block = new MaterialPropertyBlock();
            _visibleId = Shader.PropertyToID(visibleProperty);
            networkClient.WaveformVisibleReceived += OnWaveformVisible;
        }

        private void OnDestroy()
        {
            if (networkClient != null)
            {
                networkClient.WaveformVisibleReceived -= OnWaveformVisible;
            }
        }

        private void OnWaveformVisible(bool visible) => _targetVisible = visible;

        private void Update()
        {
            var step = _config.visibleTransitionSeconds > 0f ? Time.deltaTime / _config.visibleTransitionSeconds : 1f;
            VisibleAmount = Mathf.MoveTowards(VisibleAmount, _targetVisible ? 1f : 0f, step);

            if (_avatar == null)
            {
                // 對方身體在角色決定後才由 BodyTrackingSync 建立
                if (bodySync == null || bodySync.RemoteCharacter == null)
                {
                    return;
                }

                SetupAvatar(bodySync.RemoteCharacter);
            }

            var hasBody = bodySync.HasRemoteBody;
            var show = networkClient.HasStarted && networkClient.LocalRole == Role.Experiencer &&
                (hasBody || remotePose.HasPose) && cueClock.HasCue &&
                Array.IndexOf(_config.visibleCues, cueClock.CurrentCue) >= 0;

            SetShown(show);
            if (!show)
            {
                // 不在 SCENE1 時歸零：不然上一輪留下的「顯示」（重置前一直是 1）會在下一輪進 CUE1 時先閃出來再淡掉
                VisibleAmount = 0f;
                return;
            }

            if (!hasBody)
            {
                PlaceUnderRemoteHead();
            }
            foreach (var r in _waveRenderers)
            {
                r.GetPropertyBlock(_block);
                _block.SetFloat(_visibleId, VisibleAmount);
                r.SetPropertyBlock(_block);
            }

            // VFX（WaveSDF）沒有 visible slider，跟著波形一起：完全隱藏時關掉，開始出現就打開
            var vfxOn = _config.showWaveVfx && VisibleAmount > 0.001f;
            foreach (var vfx in _vfxObjects)
            {
                if (vfx.activeSelf != vfxOn)
                {
                    vfx.SetActive(vfxOn);
                }
            }
        }

        private void SetupAvatar(GameObject avatar)
        {
            _avatar = avatar;
            foreach (var t in _avatar.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.EndsWith("Hips", StringComparison.Ordinal))
                {
                    _hips = t;
                    break;
                }
            }

            foreach (var t in _avatar.GetComponentsInChildren<Transform>(true))
            {
                if (Array.IndexOf(_config.hiddenChildNames, t.name) >= 0)
                {
                    t.gameObject.SetActive(false);
                }
            }

            foreach (var r in _avatar.GetComponentsInChildren<Renderer>(true))
            {
                if (r.sharedMaterial != null && r.sharedMaterial.HasProperty(_visibleId))
                {
                    _waveRenderers.Add(r);
                }
            }

            foreach (var vfx in _avatar.GetComponentsInChildren<UnityEngine.VFX.VisualEffect>(true))
            {
                if (vfx.gameObject.activeSelf)
                {
                    _vfxObjects.Add(vfx.gameObject);
                }
            }

            // 只管波形身體自己的網格（材質有 _visible）：同一個角色上的文字人網格（CUE4 之後）由 AvatarReveal 管（2026-11-15 改成
            // 兩個角色都是文字人模型 NetworkedAvatar_TextPerson，波形身體是同骨架上的另一個網格 WaveBody）
            _allRenderers.AddRange(_waveRenderers);

            _shown = true;
            SetShown(false);
        }

        private void SetShown(bool shown)
        {
            if (_shown == shown)
            {
                return;
            }

            _shown = shown;
            foreach (var r in _allRenderers)
            {
                r.enabled = shown;
            }

            if (!shown)
            {
                foreach (var vfx in _vfxObjects)
                {
                    vfx.SetActive(false);
                }
            }
        }

        private void PlaceUnderRemoteHead()
        {
            var head = remotePose.Head;
            var floorY = head.position.y - _config.fallbackEyeHeightMeters;
            var room = MRUK.Instance != null ? MRUK.Instance.GetCurrentRoom() : null;
            if (room != null && room.FloorAnchors.Count > 0 && room.FloorAnchors[0] != null)
            {
                floorY = room.FloorAnchors[0].transform.position.y;
            }

            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            var rotation = forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
            _avatar.transform.SetPositionAndRotation(new Vector3(head.position.x, floorY, head.position.z), rotation);
            _avatar.transform.localScale = Vector3.one * _config.avatarScale;

            // 美術 prefab 裡人體不在根節點正中（約偏 0.85m），用骨盆對齊到頭的正下方
            if (_hips != null)
            {
                var offset = _hips.position - _avatar.transform.position;
                _avatar.transform.position -= new Vector3(offset.x, 0f, offset.z);
            }
        }
    }
}
