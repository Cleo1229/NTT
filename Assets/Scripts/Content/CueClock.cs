using NTT.Cue;
using UnityEngine;

namespace NTT.Content
{
    /// <summary>
    /// 內容層用的平滑 CUE 時間。CueDirector 忠實反映 Server 5Hz 廣播的 elapsed（不外插）,
    /// 直接拿來驅動溶解/淡入會一頓一頓的；這裡在兩次 /cue/state 之間用本機時間往前推，
    /// 收到新值時再對回 Server 的權威值。只讀 CueDirector 的事件，不改它的對時邏輯（doc/06 第一節第 4 點）。
    /// </summary>
    public sealed class CueClock : MonoBehaviour
    {
        [SerializeField] private CueDirector cueDirector;

        [Tooltip("本機推算值跟 Server 差超過這麼多秒就直接跳過去（跳段、卡頓）,否則慢慢修正。")]
        [SerializeField] private float resyncThresholdSeconds = 0.3f;

        [Tooltip("小誤差的修正速度（每秒修正掉多少比例）。")]
        [SerializeField] private float correctionRate = 4f;

        public int CurrentCue { get; private set; } = -1;
        public float Elapsed { get; private set; }
        public float Duration { get; private set; }
        public bool HasCue => CurrentCue >= 0;

        /// <summary>CUE 切換時觸發（跟 CueDirector.CueEntered 同步）：(cue, startElapsed)。</summary>
        public event System.Action<int, float> CueEntered;

        private float _serverElapsed;
        private float _lastReceivedElapsed = -1f;

        /// <summary>Server 的時間停住了（演出開始前、或操作員按暫停）：這時不在本機往前推。</summary>
        public bool ServerPaused { get; private set; }

        /// <summary>從這個 CUE 第 startSeconds 秒開始、長 lengthSeconds 秒的轉場進度 0–1。</summary>
        public float Progress(float startSeconds, float lengthSeconds)
        {
            if (lengthSeconds <= 0f)
            {
                return Elapsed >= startSeconds ? 1f : 0f;
            }

            return Mathf.Clamp01((Elapsed - startSeconds) / lengthSeconds);
        }

        private void OnEnable()
        {
            cueDirector.CueEntered += OnCueEntered;
            cueDirector.CueStateUpdated += OnCueStateUpdated;
        }

        private void OnDisable()
        {
            cueDirector.CueEntered -= OnCueEntered;
            cueDirector.CueStateUpdated -= OnCueStateUpdated;
        }

        private void OnCueEntered(int cue, float startElapsed)
        {
            _lastReceivedElapsed = -1f;
            CurrentCue = cue;
            Elapsed = startElapsed;
            _serverElapsed = startElapsed;
            CueEntered?.Invoke(cue, startElapsed);
        }

        private void OnCueStateUpdated(int cue, float elapsed, float duration)
        {
            Duration = duration;
            // 連續兩包已過時間一樣 = Server 沒在走（開始前停在 0、或暫停）；不然本機會一直往前推再被拉回來，
            // 內容（例如 CUE0 的 Passthrough 褪白）就會在 0~0.3 秒之間來回跳
            ServerPaused = Mathf.Approximately(elapsed, _lastReceivedElapsed);
            _lastReceivedElapsed = elapsed;
            _serverElapsed = elapsed;
            if (ServerPaused || Mathf.Abs(Elapsed - elapsed) > resyncThresholdSeconds)
            {
                Elapsed = elapsed;
            }
        }

        private void Update()
        {
            if (!HasCue)
            {
                return;
            }

            if (ServerPaused)
            {
                Elapsed = _serverElapsed;
                return;
            }

            Elapsed += Time.deltaTime;
            _serverElapsed += Time.deltaTime;
            Elapsed = Mathf.Lerp(Elapsed, _serverElapsed, 1f - Mathf.Exp(-correctionRate * Time.deltaTime));
            if (Duration > 0f)
            {
                Elapsed = Mathf.Min(Elapsed, Duration);
            }
        }
    }
}
