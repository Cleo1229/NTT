using System;
using System.Collections.Concurrent;
using OscJack;
using UnityEngine;

namespace NTT.Network
{
    /// <summary>
    /// 對應 docs/04_Unity頭盔端規格.md 第二節第 1 小節（NetworkClient）：
    /// 讀設定、每秒送 /hello、接收 Server 廣播轉成 C# 事件。
    /// 頭盔端不自己推進 CUE，只依這裡收到的狀態切換（CueDirector 之後再做）。
    ///
    /// OscJack 的 OscServer 在背景執行緒呼叫回呼，不能直接碰 Unity API；
    /// 這裡的 On*Raw 只解析資料，實際觸發事件都丟進佇列、在 Update()（主執行緒）才執行。
    /// </summary>
    public sealed class NetworkClient : MonoBehaviour
    {
        public event Action<int, float, float> CueStateReceived; // cue, elapsed, duration
        public event Action<PoseData> RemotePoseReceived;
        public event Action<int, Vector3, Quaternion> MocopiTrackerReceived; // index, position, rotation
        public event Action<int, Vector3, string, bool> ObjectStateReceived; // id, position, hand, muted
        public event Action<bool> WaveformVisibleReceived;
        public event Action<bool, bool> AmbEnabledReceived; // 頭盔 amb 開關 scene1, scene2（/amb/enabled，面板切換）
        public event Action<bool> ExperiencerUiHiddenReceived; // 面板隱藏體驗者開場畫面（/ui/experiencer_hidden）
        public event Action<string> HandsStyleReceived; // 體驗者雙手效果 "auto"（依 CUE）／"threads"／"slime"（/hands/style，面板切換）
        public event Action<float> SeaStateReceived; // 海平面高度 0–1（/sea/state）
        // SCENE2 物件輪替聲音（/layer/state，2026-11-24 改在頭盔播）：每組 物件 id, 槽, 音檔編號（0＝沒有）, 這軌在 CUE 第幾秒開始
        public event Action<LayerSlotState[]> LayerStateReceived;
        // /remote/body（doc/02）：role, 送出端時間, 送出端追蹤空間原點（錨點座標系）, Movement SDK 序列化資料（base64）
        public event Action<Role, float, Vector3, Quaternion, string> RemoteBodyReceived;

        public bool IsConnected { get; private set; }
        public float TimeSinceLastCueState => Time.unscaledTime - _lastCueStateTime;
        public Role LocalRole { get; private set; }
        public bool HasStarted => _started;

        private NetworkConfig _config;
        private OscClient _client;
        private OscMixedSender _mixedSender;
        private OscServer _server;
        private ServerDiscoveryListener _discovery;
        private float _lastCurrentServerBeaconTime;
        private readonly ConcurrentQueue<Action> _mainThreadQueue = new();
        private float _lastCueStateTime;
        private float _helloTimer;
        private bool _started;
        private float _lastSocketRecreateTime = float.NegativeInfinity;

        public void StartWithRole(NetworkConfig config, Role role)
        {
            if (_started)
            {
                Debug.LogWarning($"{nameof(NetworkClient)} 已經啟動過了，忽略重複呼叫。");
                return;
            }

            _config = config;
            LocalRole = role;
            _started = true;

            CreateSockets();
            StartDiscovery();

            // 剛啟動時先當作連線中，避免還沒收到第一個 /cue/state 就立刻顯示斷線警告。
            _lastCueStateTime = Time.unscaledTime;
            _lastSocketRecreateTime = Time.unscaledTime;
            IsConnected = true;

            SendHello();
        }

        /// <summary>
        /// 建立 OscClient／OscMixedSender／OscServer 三個 socket。StartWithRole() 第一次呼叫,
        /// 之後若送出一直失敗（<see cref="RecreateSockets"/>）或收不到任何回應太久時會重新呼叫一次。
        /// </summary>
        private void CreateSockets()
        {
            _client = new OscClient(_config.serverIp, _config.serverPort);
            _mixedSender = new OscMixedSender(_config.serverIp, _config.serverPort);
            _server = new OscServer(_config.localListenPort);

            _server.MessageDispatcher.AddCallback("/cue/state", OnCueStateRaw);
            _server.MessageDispatcher.AddCallback("/remote/pose", OnRemotePoseRaw);
            _server.MessageDispatcher.AddCallback("/mocopi/tracker", OnMocopiTrackerRaw);
            _server.MessageDispatcher.AddCallback("/object/state", OnObjectStateRaw);
            _server.MessageDispatcher.AddCallback("/waveform/visible", OnWaveformVisibleRaw);
            _server.MessageDispatcher.AddCallback("/hands/style", OnHandsStyleRaw);
            _server.MessageDispatcher.AddCallback("/amb/enabled", OnAmbEnabledRaw);
            _server.MessageDispatcher.AddCallback("/ui/experiencer_hidden", OnExperiencerUiHiddenRaw);
            _server.MessageDispatcher.AddCallback("/remote/body", OnRemoteBodyRaw);
            _server.MessageDispatcher.AddCallback("/sea/state", OnSeaStateRaw);
            _server.MessageDispatcher.AddCallback("/layer/state", OnLayerStateRaw);
        }

        /// <summary>
        /// 關掉目前的三個 socket、重新建一組新的。用在送出一直丟
        /// SocketException（<see cref="TrySend"/>）或太久沒收到任何 /cue/state
        /// （<see cref="Update"/> 裡的 persistent-disconnect 檢查）的時候——
        /// 不會動到 role/設定，只是讓底層的 socket／背景執行緒重新開始,
        /// 避免某個 socket 卡在 Android 網路剛恢復那一刻快取到的失效路由上，
        /// 從此之後永遠送不出去／收不到（實際發生過，見 SendHello 的呼叫路徑）。
        /// </summary>
        private void RecreateSockets()
        {
            _lastSocketRecreateTime = Time.unscaledTime;

            try { _server?.Dispose(); } catch (Exception e) { Debug.LogWarning(e); }
            try { _client?.Dispose(); } catch (Exception e) { Debug.LogWarning(e); }
            try { _mixedSender?.Dispose(); } catch (Exception e) { Debug.LogWarning(e); }

            CreateSockets();

            // 重建後讓斷線計時重新起算，避免舊的 timeout 立刻又判定成斷線
            // （新 socket 需要一點時間才會收到第一個 /cue/state)。
            _lastCueStateTime = Time.unscaledTime;

            Debug.LogWarning($"{nameof(NetworkClient)} 重新建立了 UDP socket（上一組可能卡在失效的路由上）。");
        }

        /// <summary>
        /// 包住每一次送出：送出失敗（最常見是 Android 在 Wi-Fi 剛恢復那一刻
        /// Connect() 到一個失效路由的 SocketException: Network is unreachable，
        /// 之後同一個 socket 送什麼都會一直失敗）時，不要讓例外整個往外丟炸掉
        /// Update()，而是記錄一次、冷卻時間內只重建一次。
        /// </summary>
        private void TrySend(Action send)
        {
            try
            {
                send();
            }
            catch (System.Net.Sockets.SocketException e)
            {
                Debug.LogWarning($"{nameof(NetworkClient)} 送出失敗（{e.SocketErrorCode}）：{e.Message}");
                RequestSocketRecreateIfCooledDown();
            }
        }

        private void RequestSocketRecreateIfCooledDown()
        {
            if (Time.unscaledTime - _lastSocketRecreateTime < _config.socketRecreateCooldownSeconds)
            {
                return;
            }

            RecreateSockets();
        }

        private void Update()
        {
            while (_mainThreadQueue.TryDequeue(out var action))
            {
                action();
            }

            if (!_started)
            {
                return;
            }

            _helloTimer += Time.unscaledDeltaTime;
            if (_helloTimer >= _config.helloIntervalSeconds)
            {
                _helloTimer = 0f;
                SendHello();
            }

            IsConnected = TimeSinceLastCueState <= _config.cueTimeoutSeconds;
            UpdateDiscovery();

            // 送 hello 本身一直成功,不代表收得到 Server 的廣播——兩個方向是獨立的 UDP 流。
            // 斷線太久（遠超過正常 timeout）時主動重建一次 socket,
            // 防範接收端背景執行緒因為某次例外悄悄死掉、之後永遠收不到任何東西的狀況
            // （OscServer.ServerLoop 遇到非預期例外會直接跳出迴圈,不會自己重試）。
            if (!IsConnected && TimeSinceLastCueState > _config.cueTimeoutSeconds * 3f)
            {
                RequestSocketRecreateIfCooledDown();
            }
        }

        private void StartDiscovery()
        {
            if (!_config.autoDiscoverServer)
            {
                return;
            }

            // 啟動後先等一段時間看設定的 Server 有沒有在廣播，再考慮換
            _lastCurrentServerBeaconTime = Time.unscaledTime;
            try
            {
                _discovery = new ServerDiscoveryListener(_config.discoveryPort);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{nameof(NetworkClient)} 自動連線監聽（埠 {_config.discoveryPort}）開不起來，只用設定檔的 serverIp：{e.Message}");
            }
        }

        /// <summary>
        /// 收到 Server 廣播時：設定的那台還在廣播就不動；它超過 discoveryStaleSeconds 沒廣播、而別台在廣播，
        /// 就改連過去並存檔。不看「有沒有收到 /cue/state」：Server 在第一次 /hello 之前會送到 config 裡的備用 IP，
        /// 頭盔可能收得到 /cue/state、自己送的 /hello 卻送錯地方。區網同時開兩個 Server 也不會跳來跳去。
        /// </summary>
        private void UpdateDiscovery()
        {
            if (_discovery == null)
            {
                return;
            }

            string otherIp = null;
            var otherPort = 0;
            while (_discovery.TryDequeue(out var ip, out var port))
            {
                if (ip == _config.serverIp && port == _config.serverPort)
                {
                    _lastCurrentServerBeaconTime = Time.unscaledTime;
                }
                else
                {
                    (otherIp, otherPort) = (ip, port);
                }
            }

            if (otherIp == null || Time.unscaledTime - _lastCurrentServerBeaconTime < _config.discoveryStaleSeconds)
            {
                return;
            }


            Debug.Log($"{nameof(NetworkClient)} 自動找到 Server：{otherIp}:{otherPort}（原本設定 {_config.serverIp}:{_config.serverPort}）");
            _config.serverIp = otherIp;
            _config.serverPort = otherPort;
            NetworkConfigLoader.Save(_config);
            _lastCurrentServerBeaconTime = Time.unscaledTime;
            RecreateSockets();
            SendHello();
        }

        private void SendHello() => TrySend(() => _client.Send("/hello", LocalRole.ToWireString()));

        public void SendCalibDone() => TrySend(() => _client?.Send("/calib/done", LocalRole.ToWireString()));

        public void SendAnchorGroup(string groupUuid) => TrySend(() => _client?.Send("/anchor/group", groupUuid));

        public void SendAnchorReset() => TrySend(() => _client?.Send("/anchor/reset", LocalRole.ToWireString()));

        /// <summary>
        /// 送 /hands/closed（docs/02 第二節）。role(s) + closed(i) 是混合型別,
        /// OscClient 的固定多載送不出來,一樣走 <see cref="OscMixedSender"/>。
        /// </summary>
        public void SendHandsClosed(bool closed)
        {
            if (_mixedSender == null)
            {
                return;
            }

            TrySend(() =>
            {
                _mixedSender.BeginMessage("/hands/closed");
                _mixedSender.AddString(LocalRole.ToWireString());
                _mixedSender.AddInt(closed ? 1 : 0);
                _mixedSender.Send();
            });
        }

        // OscMixedSender 的緩衝區是 4096 bytes，扣掉位址/型別標籤/其他參數後字串最多約這麼長
        private const int MaxBodyDataLength = 3800;

        /// <summary>
        /// 送 /body（doc/02 第二節）：role、送出端時間、自己追蹤空間原點在錨點座標系的位姿、
        /// Movement SDK 序列化好的身體姿態（base64）。
        /// </summary>
        public void SendBody(float time, Vector3 originPosition, Quaternion originRotation, string data)
        {
            if (_mixedSender == null)
            {
                return;
            }

            if (data.Length > MaxBodyDataLength)
            {
                Debug.LogWarning($"{nameof(NetworkClient)}：/body 資料太大（{data.Length} 字元），這包不送。");
                return;
            }

            TrySend(() =>
            {
                _mixedSender.BeginMessage("/body");
                _mixedSender.AddString(LocalRole.ToWireString());
                _mixedSender.AddFloat(time);
                _mixedSender.AddFloat(originPosition.x);
                _mixedSender.AddFloat(originPosition.y);
                _mixedSender.AddFloat(originPosition.z);
                _mixedSender.AddFloat(originRotation.x);
                _mixedSender.AddFloat(originRotation.y);
                _mixedSender.AddFloat(originRotation.z);
                _mixedSender.AddFloat(originRotation.w);
                _mixedSender.AddString(data);
                _mixedSender.Send();
            });
        }

        /// <summary>
        /// 送 /pose（docs/02 第二節）。role/頭/雙手都混在同一則訊息裡,OscClient 的固定多載
        /// 送不出這種混合型別,所以走 <see cref="OscMixedSender"/>。
        /// </summary>
        public void SendPose(PoseData pose)
        {
            if (_mixedSender == null)
            {
                return;
            }

            TrySend(() =>
            {
                _mixedSender.BeginMessage("/pose");
                _mixedSender.AddString(pose.Role.ToWireString());
                AppendPoseArgs(pose);
                _mixedSender.Send();
            });
        }

        private void AppendPoseArgs(PoseData pose)
        {
            AppendPosition(pose.HeadPosition);
            AppendRotation(pose.HeadRotation);
            AppendPosition(pose.LeftHandPosition);
            AppendRotation(pose.LeftHandRotation);
            AppendPosition(pose.RightHandPosition);
            AppendRotation(pose.RightHandRotation);
            _mixedSender.AddInt(pose.LeftHandTracked ? 1 : 0);
            _mixedSender.AddInt(pose.RightHandTracked ? 1 : 0);
        }

        private void AppendPosition(Vector3 position)
        {
            _mixedSender.AddFloat(position.x);
            _mixedSender.AddFloat(position.y);
            _mixedSender.AddFloat(position.z);
        }

        private void AppendRotation(Quaternion rotation)
        {
            _mixedSender.AddFloat(rotation.x);
            _mixedSender.AddFloat(rotation.y);
            _mixedSender.AddFloat(rotation.z);
            _mixedSender.AddFloat(rotation.w);
        }

        /// <summary>
        /// 送 /event object_touch（docs/02 事件表）：體驗者連線手碰到物件。
        /// role(s)+name(s)+id(i)+hand(s) 混合型別,走 <see cref="OscMixedSender"/>。
        /// </summary>
        public void SendObjectTouch(int id, string hand)
        {
            if (_mixedSender == null)
            {
                return;
            }

            TrySend(() =>
            {
                _mixedSender.BeginMessage("/event");
                _mixedSender.AddString(LocalRole.ToWireString());
                _mixedSender.AddString("object_touch");
                _mixedSender.AddInt(id);
                _mixedSender.AddString(hand);
                _mixedSender.Send();
            });
        }

        /// <summary>送 /event object_interact（docs/02 事件表）：體驗者對物件雙手合起再打開（SCENE2 疊加聲音）。</summary>
        public void SendObjectInteract(int id)
        {
            if (_mixedSender == null)
            {
                return;
            }

            TrySend(() =>
            {
                _mixedSender.BeginMessage("/event");
                _mixedSender.AddString(LocalRole.ToWireString());
                _mixedSender.AddString("object_interact");
                _mixedSender.AddInt(id);
                _mixedSender.Send();
            });
        }

        /// <summary>送 /event object_reopen（docs/02 事件表）：表演者重新打開已靜音物件。</summary>
        public void SendObjectReopen(int id)
        {
            if (_mixedSender == null)
            {
                return;
            }

            TrySend(() =>
            {
                _mixedSender.BeginMessage("/event");
                _mixedSender.AddString(LocalRole.ToWireString());
                _mixedSender.AddString("object_reopen");
                _mixedSender.AddInt(id);
                _mixedSender.Send();
            });
        }

        /// <summary>送 /event waveform_toggle（docs/02 事件表）：表演者切換自己身上的波形顯示。</summary>
        public void SendWaveformToggle(bool visible)
        {
            if (_mixedSender == null)
            {
                return;
            }

            TrySend(() =>
            {
                _mixedSender.BeginMessage("/event");
                _mixedSender.AddString(LocalRole.ToWireString());
                _mixedSender.AddString("waveform_toggle");
                _mixedSender.AddInt(visible ? 1 : 0);
                _mixedSender.Send();
            });
        }

        /// <summary>
        /// 送 /object/control（doc/02 第二節）：體驗者頭盔算好的物件聲音控制值，Server 轉給 Max。
        /// volume＝雙手控制後的音量（含距離衰減與靜音）0–1；mod＝拇指與小指距離 0–1。
        /// </summary>
        public void SendObjectControl(int id, float volume, float mod)
        {
            if (_mixedSender == null)
            {
                return;
            }

            TrySend(() =>
            {
                _mixedSender.BeginMessage("/object/control");
                _mixedSender.AddInt(id);
                _mixedSender.AddFloat(volume);
                _mixedSender.AddFloat(mod);
                _mixedSender.Send();
            });
        }

        /// <summary>送 /object/trigger（doc/02 第二節）：體驗者的手碰到物件的那一刻，Max 播提示音。</summary>
        public void SendObjectTrigger(int id) => TrySend(() => _client?.Send("/object/trigger", id));

        /// <summary>送 /sea/move（doc/02 第二節）：表演者讓海上升 +1、下降 -1、停止 0。</summary>
        public void SendSeaMove(int direction) => TrySend(() => _client?.Send("/sea/move", direction));

        /// <summary>
        /// 送 /object/move（docs/02 第二節）：表演者抓取移動物件中,30Hz。
        /// id(i)+位置(fff) 混合型別,走 <see cref="OscMixedSender"/>。position 要是錨點座標系
        /// （呼叫端自己先用 CalibrationService.WorldToAnchorSpace 轉換）。
        /// </summary>
        public void SendObjectMove(int id, Vector3 anchorSpacePosition)
        {
            if (_mixedSender == null)
            {
                return;
            }

            TrySend(() =>
            {
                _mixedSender.BeginMessage("/object/move");
                _mixedSender.AddInt(id);
                _mixedSender.AddFloat(anchorSpacePosition.x);
                _mixedSender.AddFloat(anchorSpacePosition.y);
                _mixedSender.AddFloat(anchorSpacePosition.z);
                _mixedSender.Send();
            });
        }

        private void OnCueStateRaw(string address, OscDataHandle data)
        {
            var cue = data.GetElementAsInt(0);
            var elapsed = data.GetElementAsFloat(1);
            var duration = data.GetElementAsFloat(2);

            _mainThreadQueue.Enqueue(() =>
            {
                _lastCueStateTime = Time.unscaledTime;
                CueStateReceived?.Invoke(cue, elapsed, duration);
            });
        }

        private void OnRemotePoseRaw(string address, OscDataHandle data)
        {
            if (!RoleExtensions.TryParse(data.GetElementAsString(0), out var role))
            {
                return;
            }

            var i = 1;
            Vector3 ReadPosition()
            {
                var v = new Vector3(data.GetElementAsFloat(i), data.GetElementAsFloat(i + 1), data.GetElementAsFloat(i + 2));
                i += 3;
                return v;
            }

            Quaternion ReadRotation()
            {
                var q = new Quaternion(
                    data.GetElementAsFloat(i), data.GetElementAsFloat(i + 1),
                    data.GetElementAsFloat(i + 2), data.GetElementAsFloat(i + 3));
                i += 4;
                return q;
            }

            var headPos = ReadPosition();
            var headRot = ReadRotation();
            var leftPos = ReadPosition();
            var leftRot = ReadRotation();
            var rightPos = ReadPosition();
            var rightRot = ReadRotation();
            var leftTracked = data.GetElementAsInt(i++) != 0;
            var rightTracked = data.GetElementAsInt(i++) != 0;

            var pose = new PoseData(
                role,
                headPos, headRot,
                leftPos, leftRot, leftTracked,
                rightPos, rightRot, rightTracked);

            _mainThreadQueue.Enqueue(() => RemotePoseReceived?.Invoke(pose));
        }

        private void OnMocopiTrackerRaw(string address, OscDataHandle data)
        {
            var index = data.GetElementAsInt(0);
            var position = new Vector3(data.GetElementAsFloat(1), data.GetElementAsFloat(2), data.GetElementAsFloat(3));
            var rotation = new Quaternion(
                data.GetElementAsFloat(4), data.GetElementAsFloat(5),
                data.GetElementAsFloat(6), data.GetElementAsFloat(7));

            _mainThreadQueue.Enqueue(() => MocopiTrackerReceived?.Invoke(index, position, rotation));
        }

        private void OnObjectStateRaw(string address, OscDataHandle data)
        {
            var id = data.GetElementAsInt(0);
            var position = new Vector3(data.GetElementAsFloat(1), data.GetElementAsFloat(2), data.GetElementAsFloat(3));
            var hand = data.GetElementAsString(4);
            var muted = data.GetElementAsInt(5) != 0;

            _mainThreadQueue.Enqueue(() => ObjectStateReceived?.Invoke(id, position, hand, muted));
        }

        private void OnRemoteBodyRaw(string address, OscDataHandle data)
        {
            if (!RoleExtensions.TryParse(data.GetElementAsString(0), out var role))
            {
                return;
            }

            var time = data.GetElementAsFloat(1);
            var origin = new Vector3(data.GetElementAsFloat(2), data.GetElementAsFloat(3), data.GetElementAsFloat(4));
            var rotation = new Quaternion(
                data.GetElementAsFloat(5), data.GetElementAsFloat(6),
                data.GetElementAsFloat(7), data.GetElementAsFloat(8));
            var body = data.GetElementAsString(9);

            _mainThreadQueue.Enqueue(() => RemoteBodyReceived?.Invoke(role, time, origin, rotation, body));
        }

        private void OnLayerStateRaw(string address, OscDataHandle data)
        {
            var count = data.GetElementCount() / 4;
            var slots = new LayerSlotState[count];
            for (var i = 0; i < count; i++)
            {
                slots[i] = new LayerSlotState
                {
                    ObjectId = data.GetElementAsInt(i * 4),
                    Slot = data.GetElementAsInt(i * 4 + 1),
                    Track = data.GetElementAsInt(i * 4 + 2),
                    StartElapsed = data.GetElementAsFloat(i * 4 + 3),
                };
            }

            _mainThreadQueue.Enqueue(() => LayerStateReceived?.Invoke(slots));
        }

        private void OnSeaStateRaw(string address, OscDataHandle data)
        {
            var level = data.GetElementAsFloat(0);
            _mainThreadQueue.Enqueue(() => SeaStateReceived?.Invoke(level));
        }

        private void OnWaveformVisibleRaw(string address, OscDataHandle data)
        {
            var visible = data.GetElementAsInt(0) != 0;
            _mainThreadQueue.Enqueue(() => WaveformVisibleReceived?.Invoke(visible));
        }

        private void OnAmbEnabledRaw(string address, OscDataHandle data)
        {
            var scene1 = data.GetElementAsInt(0) != 0;
            var scene2 = data.GetElementAsInt(1) != 0;
            _mainThreadQueue.Enqueue(() => AmbEnabledReceived?.Invoke(scene1, scene2));
        }

        private void OnExperiencerUiHiddenRaw(string address, OscDataHandle data)
        {
            var hidden = data.GetElementAsInt(0) != 0;
            _mainThreadQueue.Enqueue(() => ExperiencerUiHiddenReceived?.Invoke(hidden));
        }

        private void OnHandsStyleRaw(string address, OscDataHandle data)
        {
            var style = data.GetElementAsString(0);
            _mainThreadQueue.Enqueue(() => HandsStyleReceived?.Invoke(style));
        }

        private void OnDestroy()
        {
            _discovery?.Dispose();
            _server?.Dispose();
            _client?.Dispose();
            _mixedSender?.Dispose();
        }
    }
}
