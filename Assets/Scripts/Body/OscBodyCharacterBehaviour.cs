using System;
using Meta.XR.Movement.Networking;
using NTT.Calibration;
using NTT.Network;
using Unity.Collections;
using UnityEngine;

namespace NTT.Body
{
    /// <summary>
    /// 對應 doc/04 第二節第 7 小節（Body Tracking）：把 Movement SDK 的網路角色（NetworkCharacterHandler）
    /// 接到我們的 OSC。SDK 官方範例用 NGO/Photon，這裡實作同一個介面 <see cref="INetworkCharacterBehaviour"/>，
    /// 改走 NetworkClient 的 /body、/remote/body（doc/02）。
    ///
    /// - Host（自己的身體）：SDK 序列化好的位元組 → base64 → /body，附上送出端時間與
    ///   「自己追蹤空間原點在錨點座標系的位姿」。角色根節點掛在 TrackingSpace 底下，姿態才是相對追蹤空間原點。
    /// - Client（對方的身體）：/remote/body → 解 base64 → 交給 SDK；角色根節點放到對方追蹤空間原點
    ///   換算回本機世界座標的位置。SDK 內插用送出端的時間戳，所以這裡用收到的 time 估計兩台時鐘差，
    ///   換算出「送出端時鐘下的目前時間」當 RenderTime。
    /// - 不回傳 ack（prefab 上已關閉差量壓縮），每包都是完整姿態。
    ///
    /// 由 <see cref="BodyTrackingSync"/> 在角色啟用前呼叫 <see cref="Initialize"/>。
    /// </summary>
    public sealed class OscBodyCharacterBehaviour : MonoBehaviour, INetworkCharacterBehaviour
    {
        private const ulong HostClientId = 0;
        private const ulong RemoteClientId = 1;

        public bool HasInputAuthority => _isHost;
        public GameObject CharacterPrefab => gameObject;
        public ulong MetaId => 0;
        public int CharacterId => 0;
        public float NetworkTime => Time.time;
        public float RenderTime => _isHost ? Time.time : Time.time + _clockOffset - _config.interpolationDelaySeconds;
        public float DeltaTime => Time.deltaTime;
        public ulong[] ClientIds { get; private set; } = Array.Empty<ulong>();
        public ulong LocalClientId => _isHost ? HostClientId : RemoteClientId;

        /// <summary>Client：最近一次收到對方身體資料的時間（Time.time）；沒收過是負無限大。</summary>
        public float LastReceiveTime { get; private set; } = float.NegativeInfinity;

        private NetworkClient _networkClient;
        private CalibrationService _calibration;
        private NetworkCharacterHandler _handler;
        private BodyTrackingConfig _config;
        private bool _isHost;
        private bool _hasClockOffset;
        private float _clockOffset;
        private float _lastSenderTime = float.NegativeInfinity;

        public void Initialize(NetworkClient networkClient, CalibrationService calibration, BodyTrackingConfig config, bool isHost)
        {
            _networkClient = networkClient;
            _calibration = calibration;
            _config = config;
            _isHost = isHost;
            ClientIds = isHost ? new[] { RemoteClientId } : Array.Empty<ulong>();

            var retargeter = GetComponent<NetworkCharacterRetargeter>();
            retargeter.Owner = isHost ? NetworkCharacterRetargeter.Ownership.Host : NetworkCharacterRetargeter.Ownership.Client;

            // 對方的身體不需要本機的 Body Tracking 資料來源（OVRBody），關掉避免多開一份追蹤
            if (!isHost && TryGetComponent<OVRBody>(out var body))
            {
                body.enabled = false;
            }
        }

        private void Start()
        {
            _handler = GetComponent<NetworkCharacterHandler>();
            _handler.Setup(false);
            if (!_isHost)
            {
                _networkClient.RemoteBodyReceived += OnRemoteBody;
            }
        }

        private void OnDestroy()
        {
            if (_networkClient != null)
            {
                _networkClient.RemoteBodyReceived -= OnRemoteBody;
            }
        }

        // Host：SDK 每到送出間隔呼叫一次（對每個 ClientIds）
        public void ReceiveStreamData(ulong clientId, bool isReliable, NativeArray<byte> bytes)
        {
            if (!_isHost || _calibration == null || !_calibration.IsCalibrated)
            {
                return;
            }

            // 自己的追蹤空間原點 = 角色根節點的父物件（TrackingSpace）
            var origin = transform.parent != null ? transform.parent : transform;
            _networkClient.SendBody(
                NetworkTime,
                _calibration.WorldToAnchorSpace(origin.position),
                _calibration.WorldToAnchorRotation(origin.rotation),
                Convert.ToBase64String(bytes.ToArray()));
        }

        // Client 收到後 SDK 會回 ack，我們不回傳（每包都是完整姿態）
        public void ReceiveStreamAck(ulong clientId, int ack)
        {
        }

        private void OnRemoteBody(Role role, float senderTime, Vector3 originAnchor, Quaternion originAnchorRotation, string data)
        {
            if (role == _networkClient.LocalRole || _calibration == null || !_calibration.IsCalibrated)
            {
                return;
            }

            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(data);
            }
            catch (FormatException)
            {
                Debug.LogWarning($"{nameof(OscBodyCharacterBehaviour)}：/remote/body 的資料不是有效的 base64，略過。");
                return;
            }

            // 時鐘差：送出端時間 - 本機收到時間（含單程延遲）。平滑追蹤，差太多（對方重開）就直接重設。
            // 診斷：送出端時間倒退（對方 App 重開等）。SDK 內插是照送出端時間排的，倒退可能讓身體卡住
            if (senderTime < _lastSenderTime - 1f)
            {
                Debug.LogWarning($"[BodyClock] 對方身體資料的時間倒退 {_lastSenderTime:F1} → {senderTime:F1}");
            }

            _lastSenderTime = senderTime;
            var sample = senderTime - Time.time;
            if (!_hasClockOffset || Mathf.Abs(sample - _clockOffset) > _config.clockResetThresholdSeconds)
            {
                _clockOffset = sample;
                _hasClockOffset = true;
            }
            else
            {
                _clockOffset = Mathf.Lerp(_clockOffset, sample, _config.clockSmoothing);
            }

            transform.SetPositionAndRotation(
                _calibration.AnchorSpaceToWorld(originAnchor),
                _calibration.AnchorToWorldRotation(originAnchorRotation));

            var native = new NativeArray<byte>(bytes, Allocator.Temp);
            _handler.ReceiveData(native); // handler 會自己複製一份
            native.Dispose();
            LastReceiveTime = Time.time;
        }
    }
}
