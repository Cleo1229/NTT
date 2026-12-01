using System;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class PlayersLinkConfig
    {
        // 連線顯示的 CUE（doc/06：SCENE1 = CUE1）
        public int[] visibleCues = { 1 };

        // 標記放在頭往下這麼多（公尺）的位置，大約胸口；放在頭上的話自己的標記會在眼睛裡
        public float markerBelowHeadMeters = 0.35f;

        // 標記＋連線只在表演者波形 avatar 顯示時出現（波形的 visible 值超過這個門檻才算顯示）。
        // requireWaveformVisible = false 時在 visibleCues 內一律顯示。
        public bool requireWaveformVisible = true;
        public float waveformVisibleThreshold = 0.01f;

        // 體驗者頭盔上要不要顯示雙人的標記＋連線。盤點確認：SCENE1 不用連線畫出距離，
        // 改成體驗者手上標記的亮度提示（ExperiencerHandsLink 讀 Proximity），所以預設不顯示。
        public bool experiencerSeesLink = false;

        // 表演者頭盔要不要也看到連線；不看的話只顯示體驗者身上的標記（doc/01 第五節：表演者看到「體驗者位置」）
        public bool performerSeesLink = false;

        // 雙人水平距離 → 接近程度 0–1（給手上標記亮度用）：minDist 以內 = 1（最亮），maxDist 以外 = 0
        public float proximityNearMeters = 0.5f;
        public float proximityFarMeters = 4f;

        // 雙人「水平」距離 → 音量（預設跟 Server config.json 的 volume_curves.players 一樣）
        public DistanceVolumeCurve volumeCurve = new() { minDist = 0.5f, maxDist = 4f, curve = "linear" };
    }

    /// <summary>
    /// 體驗者 ↔ 表演者的「標記＋連線」（doc/06 二之一第 1 點的第二種配對，SCENE1）與接近程度。
    /// 盤點確認後 SCENE1 體驗者不顯示連線，改由手上標記亮度（<see cref="Proximity"/>）提示；表演者仍看到體驗者身上的標記。
    /// 雙人距離音量在頭盔本機算（盤點確認 A 方案：本機頭位置 + 平滑後的對方頭位置，
    /// 跟 Server 一樣用水平距離與同一條曲線），<see cref="Volume"/> 公開給 SCENE1 的聲音用。
    /// A 端 = 自己，B 端 = 對方。
    /// </summary>
    public sealed class PlayersLink : MonoBehaviour
    {
        public const string ConfigFileName = "players_link_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private MarkerLink markerLink;
        [SerializeField] private RemotePoseSmoother remotePose;

        [Tooltip("波形 avatar 的顯示狀態來源（requireWaveformVisible = true 時用）。")]
        [SerializeField] private PerformerWaveformAvatar waveformAvatar;

        [Tooltip("CenterEyeAnchor（自己的頭）。")]
        [SerializeField] private Transform localHead;

        /// <summary>雙人水平距離換算的音量 0–1；沒有對方姿態時為 0。</summary>
        public float Volume { get; private set; }

        /// <summary>接近程度 0–1（越近越大）；沒有對方姿態時為 0。</summary>
        public float Proximity { get; private set; }

        private PlayersLinkConfig _config;
        private Transform _localPoint;
        private Transform _remotePoint;

        private void Start()
        {
            _config = ContentConfigLoader.Load<PlayersLinkConfig>(ConfigFileName);
            _localPoint = new GameObject("LocalPoint").transform;
            _localPoint.SetParent(transform, false);
            _remotePoint = new GameObject("RemotePoint").transform;
            _remotePoint.SetParent(transform, false);
            markerLink.EndpointA = _localPoint;
            markerLink.EndpointB = _remotePoint;
        }

        private void Update()
        {
            var down = Vector3.down * _config.markerBelowHeadMeters;
            _localPoint.position = localHead.position + down;
            if (remotePose.HasPose)
            {
                _remotePoint.position = remotePose.Head.position + down;
            }

            var a = localHead.position;
            var b = remotePose.Head.position;
            var horizontal = new Vector2(a.x - b.x, a.z - b.z).magnitude;
            Volume = remotePose.HasPose ? _config.volumeCurve.Evaluate(horizontal) : 0f;
            Proximity = remotePose.HasPose
                ? 1f - Mathf.InverseLerp(_config.proximityNearMeters, _config.proximityFarMeters, horizontal)
                : 0f;

            var waveformShown = !_config.requireWaveformVisible ||
                (waveformAvatar != null && waveformAvatar.VisibleAmount > _config.waveformVisibleThreshold);
            var active = networkClient.HasStarted && remotePose.HasPose && cueClock.HasCue &&
                Array.IndexOf(_config.visibleCues, cueClock.CurrentCue) >= 0 && waveformShown;
            var isExperiencer = networkClient.LocalRole == Role.Experiencer;

            var seesLink = isExperiencer ? _config.experiencerSeesLink : _config.performerSeesLink;
            markerLink.MarkerAVisible = active && isExperiencer && _config.experiencerSeesLink;
            markerLink.MarkerBVisible = active && (!isExperiencer || _config.experiencerSeesLink);
            markerLink.LinkVisible = active && seesLink;
            markerLink.Volume = Volume;
        }
    }
}
