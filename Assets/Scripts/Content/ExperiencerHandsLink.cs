using System;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class ExperiencerHandsLinkConfig
    {
        // 兩手之間的連線在這些 CUE 顯示：CUE0 暖身出現後一直保留到最後（使用者指示，原本只有 CUE0、CUE7）
        public int[] linkCues = { 0, 1, 2, 3, 4, 5, 6, 7 };

        // 連線的樣子："threads" = 美術的手指絲線（HandThreadsBridge），"beads" = 原本的 Ball 珠子，
        // "slime" = 雙手中間的 slime 泡泡（HandSlime：手拉開變大、合掌壓破成小泡泡、CUE7 合掌化成黑煙），"none" = 都不顯示，
        // "auto" = 依 CUE 用 styleByCue（預設）。面板的 /hands/style 會蓋過這個值（auto／threads／slime）
        public string linkStyle = "auto";

        // linkStyle = "auto" 時每段 CUE 用哪一種（第 n 個 = CUE n；使用者指示 2026-11-21：CUE0–2 slime、CUE3–5 絲線、
        // CUE6 不出現、CUE7 slime（合掌化成黑煙）、CUE8 slime（還在的話進場就化成黑煙））
        public string[] styleByCue = { "slime", "slime", "slime", "threads", "threads", "threads", "none", "slime", "slime" };

        // CUE8 開頭連線與手上標記跟繭、分身一起溶解消失（使用者指示）：從第幾秒開始、花幾秒
        // 標記放在手掌中心（Meta 手部骨架的 XRHand_Palm），不放手腕（使用者指示：從手腕往上移到手掌）
        public bool markersAtPalm = true;

        public int linkFadeOutCue = 8;
        public float linkFadeOutStartSeconds = 0f;
        public float linkFadeOutSeconds = 4f;

        // 在這些 CUE，手上標記的亮度改成「離表演者多近」（越近越亮），不跟雙手音量（盤點確認，SCENE1）
        public int[] proximityBrightnessCues = { 1 };

        // 在這些 CUE，手上標記的亮度改成「離最近的聲音物件多近」（盤點確認：靠近表演者或發聲物件都要有亮度提示）
        public int[] objectProximityBrightnessCues = { 3, 4, 5, 6 };

        // 雙手距離 → 音量的換算（預設跟 Server config.json 的 volume_curves.hands 一樣）
        public DistanceVolumeCurve volumeCurve = new() { minDist = 0f, maxDist = 0.6f, curve = "linear" };

        // 合掌＝完全沒聲音（使用者指示 2026-11-21）：兩手錨點（手腕附近）距離小於這個值音量就是 0，
        // 之後才從 0 漸漸變大到 maxDist＝1（跟 hands_open_close 的合掌門檻 closeThresholdMeters 0.15 同一個值）。
        // 原本要距離 0 才會 0，合掌時手腕還隔 5–8cm，永遠不會真的沒聲音
        public float silentBelowMeters = 0.15f;

        // 手靠近時追蹤常常斷掉：任一手沒追蹤到、而且最後偵測到的距離小於這個值 → 當成合起來（音量 0）；
        // 距離比較遠時斷掉就照舊維持最後的音量
        public float lostTrackingSilentBelowMeters = 0.25f;
    }

    /// <summary>
    /// 體驗者左右手的「標記＋連線」（doc/06 二之一第 1 點的第一種配對）。
    /// 標記：體驗者常駐顯示；連線：只在設定檔列出的 CUE 顯示。表演者頭盔上不顯示。
    /// 合起判定與 /hands/closed 仍由系統的 HandsOpenClose 負責，這支只管外觀與雙手音量。
    ///
    /// 雙手距離音量在頭盔本機算（盤點確認：兩手位置本機就有，控制的也是頭盔裡 Unity 播的聲音,
    /// 不需要繞 Server）。<see cref="Volume"/> 公開給之後播聲音的內容模組用。
    /// </summary>
    public sealed class ExperiencerHandsLink : MonoBehaviour
    {
        public const string ConfigFileName = "experiencer_hands_link_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private MarkerLink markerLink;

        [Tooltip("接近程度來源（proximityBrightnessCues 內用它決定手上標記亮度）。")]
        [SerializeField] private PlayersLink playersLink;

        [Tooltip("聲音物件的接近程度來源（objectProximityBrightnessCues 內用它決定手上標記亮度）。")]
        [SerializeField] private ObjectSounds objectSounds;

        [Tooltip("手指絲線（linkStyle = \"threads\" 時取代珠子連線）。")]
        [SerializeField] private HandThreadsBridge threadsBridge;

        [Tooltip("slime 泡泡（linkStyle = \"slime\" 時取代連線）。")]
        [SerializeField] private HandSlime slime;

        [Tooltip("OVRCameraRig 的 LeftHandAnchorDetached。")]
        [SerializeField] private Transform leftHandAnchor;

        [Tooltip("OVRCameraRig 的 RightHandAnchorDetached。")]
        [SerializeField] private Transform rightHandAnchor;

        [Tooltip("左手是否在追蹤中的判定來源（沒追蹤到時音量維持最後的值）。")]
        [SerializeField] private OVRHand leftHand;

        [Tooltip("右手是否在追蹤中的判定來源。")]
        [SerializeField] private OVRHand rightHand;


        /// <summary>雙手距離換算的音量 0–1（合掌＝0）；手沒追蹤到時維持最後的值（兩手很近時斷掉＝0）。</summary>
        public float Volume { get; private set; } = 1f;

        /// <summary>兩手錨點距離（公尺）；手沒追蹤到時維持最後的值（跟 <see cref="Volume"/> 同一個來源）。</summary>
        public float HandsDistance { get; private set; } = 1f;

        /// <summary>目前實際用的雙手效果（threads／slime／beads／none）。</summary>
        public string CurrentStyle { get; private set; } = "none";

        /// <summary>用同一條曲線把任意雙手距離換成音量。</summary>
        public float EvaluateVolume(float handsDistance)
        {
            var cfg = _config ?? new ExperiencerHandsLinkConfig();
            var c = cfg.volumeCurve;
            var lo = Mathf.Max(c.minDist, cfg.silentBelowMeters);
            if (handsDistance <= lo)
            {
                return 0f;
            }

            if (handsDistance >= c.maxDist)
            {
                return 1f;
            }

            var t = (handsDistance - lo) / Mathf.Max(c.maxDist - lo, 1e-5f);
            return c.curve == "exponential" ? t * t : t;
        }

        private float _remoteDistance = 1f;

        private float _remoteVolume = 1f;

        /// <summary>
        /// 表演者頭盔用：從收到的體驗者雙手算音量。跟本機一樣，任一手沒在追蹤時維持最後的值（盤點確認）。
        /// </summary>
        public float RemoteVolume(RemotePoseSmoother remote)
        {
            if (remote != null && remote.HasPose && remote.LeftHandTracked && remote.RightHandTracked)
            {
                _remoteDistance = Vector3.Distance(remote.LeftHand.position, remote.RightHand.position);
                _remoteVolume = EvaluateVolume(_remoteDistance);
            }
            else if (remote != null && remote.HasPose && _config != null && _remoteDistance < _config.lostTrackingSilentBelowMeters)
            {
                _remoteVolume = 0f;
            }

            return _remoteVolume;
        }

        private ExperiencerHandsLinkConfig _config;

        private void Start()
        {
            _config = ContentConfigLoader.Load<ExperiencerHandsLinkConfig>(ConfigFileName);
            // 面板可以在演出中切換絲線／slime（Server 變動時＋每秒送 /hands/style，蓋過設定檔的 linkStyle；沒連上 Server 就用設定檔）
            networkClient.HandsStyleReceived += OnHandsStyle;
            markerLink.EndpointA = _config.markersAtPalm ? HandJoints.Find(leftHand, OVRSkeleton.BoneId.XRHand_Palm) ?? leftHandAnchor : leftHandAnchor;
            markerLink.EndpointB = _config.markersAtPalm ? HandJoints.Find(rightHand, OVRSkeleton.BoneId.XRHand_Palm) ?? rightHandAnchor : rightHandAnchor;
        }

        private void OnDestroy()
        {
            if (networkClient != null)
            {
                networkClient.HandsStyleReceived -= OnHandsStyle;
            }
        }

        private void OnHandsStyle(string style)
        {
            if ((style == "threads" || style == "slime" || style == "auto") && _config != null && _config.linkStyle != style)
            {
                Debug.Log($"[ExperiencerHandsLink] 雙手效果切換：{_config.linkStyle} → {style}");
                _config.linkStyle = style;
            }
        }

        private void Update()
        {
            var isExperiencer = networkClient.HasStarted && networkClient.LocalRole == Role.Experiencer;
            // 手沒偵測到時手部錨點會跑到奇怪的位置（使用者回報），所以那隻手的標記不顯示，連線要兩手都偵測到才顯示
            var leftTracked = leftHand == null || leftHand.IsTracked;
            var rightTracked = rightHand == null || rightHand.IsTracked;
            markerLink.MarkerAVisible = isExperiencer && leftTracked;
            markerLink.MarkerBVisible = isExperiencer && rightTracked;

            var fadingOut = cueClock.HasCue && cueClock.CurrentCue == _config.linkFadeOutCue;
            markerLink.LinkReveal = fadingOut
                ? 1f - cueClock.Progress(_config.linkFadeOutStartSeconds + Cue8Timing.DelayFor(_config.linkFadeOutCue), _config.linkFadeOutSeconds)
                : 1f;
            markerLink.MarkerReveal = markerLink.LinkReveal;
            var linkOn = isExperiencer && cueClock.HasCue &&
                (Array.IndexOf(_config.linkCues, cueClock.CurrentCue) >= 0 || (fadingOut && markerLink.LinkReveal > 0f));
            var style = _config.linkStyle;
            if (style == "auto")
            {
                var c = cueClock.HasCue ? cueClock.CurrentCue : 0;
                style = _config.styleByCue != null && c >= 0 && c < _config.styleByCue.Length ? _config.styleByCue[c] : "threads";
            }
            CurrentStyle = style;
            var useThreads = threadsBridge != null && style == "threads";
            var useSlime = slime != null && style == "slime";
            markerLink.LinkVisible = style == "beads" && linkOn && leftTracked && rightTracked;
            if (slime != null)
            {
                slime.Visible = useSlime && linkOn;
            }
            if (threadsBridge != null)
            {
                // 絲線自己判斷兩手有沒有追蹤到（沒追蹤到就收回），這裡只給 CUE 條件與溶解程度
                threadsBridge.Visible = useThreads && linkOn;
                threadsBridge.Reveal = markerLink.LinkReveal;
            }

            // 雙手都在追蹤中才更新；任一手沒偵測到時聲音不要突然消失，維持最後偵測到的音量（盤點確認）。
            // 也因為這樣，手沒追蹤到不會被誤判成「合起來」而把物件靜音
            var bothTracked = (leftHand == null || leftHand.IsTracked) && (rightHand == null || rightHand.IsTracked);
            if (bothTracked)
            {
                HandsDistance = Vector3.Distance(leftHandAnchor.position, rightHandAnchor.position);
                Volume = EvaluateVolume(HandsDistance);
            }
            else if (HandsDistance < _config.lostTrackingSilentBelowMeters)
            {
                // 合掌時追蹤斷掉：當成合起來
                Volume = 0f;
            }
            markerLink.Volume = Volume;

            var cue = cueClock.HasCue ? cueClock.CurrentCue : -1;
            if (playersLink != null && Array.IndexOf(_config.proximityBrightnessCues, cue) >= 0)
            {
                markerLink.Brightness01 = playersLink.Proximity;
            }
            else if (objectSounds != null && Array.IndexOf(_config.objectProximityBrightnessCues, cue) >= 0)
            {
                // 平常：越靠近物件越亮；正在控制某個物件：漸漸換成跟物件同一個顏色，亮度跟著雙手音量
                var w = objectSounds.HighlightWeight;
                markerLink.Brightness01 = Mathf.Lerp(objectSounds.Proximity, objectSounds.HandsVolume, w);
                markerLink.TintColor = objectSounds.HighlightColor;
                markerLink.TintWeight = w;
                return;
            }
            else
            {
                markerLink.Brightness01 = null;
            }

            markerLink.TintWeight = 0f;
        }
    }
}
