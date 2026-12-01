using NTT.Common;
using NTT.Network;
using TMPro;
using UnityEngine;

namespace NTT.Cue
{
    /// <summary>
    /// 對應 docs/04 第二節第 4 小節（CueDirector）：依 /cue/state 切換場景狀態，
    /// 頭盔端不自己推進 CUE，只依 Server 廣播的狀態顯示/切換——這支腳本不跑計時器、
    /// 不猜測下一個 CUE,單純忠實反映最後一次收到的 /cue/state。
    ///
    /// 每個 CUE 實際對應的內容（Timeline／腳本）還沒做（docs/04 開發順序第 7 項的範圍,
    /// 現在都還是佔位視覺）,這裡先把「目前是哪個 CUE、進行到幾秒」這個狀態機跟對外事件
    /// 建好——之後掛 Timeline 的模組訂閱 <see cref="CueEntered"/>/<see cref="CueStateUpdated"/>
    /// 就好,不用碰這支腳本。
    ///
    /// 「跳轉與對時」：收到的 CUE 跟本地記的不同時（中途重開、操作員跳段都會這樣）,
    /// 直接視為切到新 CUE,<see cref="CueEntered"/> 會把 Server 給的 elapsed 一併帶出去,
    /// 讓訂閱者知道要從這個時間點（不是從 0）開始播放/顯示。
    /// </summary>
    public sealed class CueDirector : MonoBehaviour
    {
        public static CueDirector Instance { get; private set; }

        [Tooltip("訂閱 CueStateReceived 的對象。")]
        [SerializeField] private NetworkClient networkClient;

        [Tooltip("開發用：要不要在 HUD 顯示目前 CUE/經過時間,方便測試對時。")]
        [SerializeField] private bool showDevHud = true;

        [Tooltip("體驗者頭盔也顯示 CUE（使用者指示：演出時體驗者不要看到，只有表演者看得到）。")]
        [SerializeField] private bool showHudOnExperiencer = false;

        [Tooltip("開發用 HUD 文字要掛在哪個攝影機下面,通常是 CenterEyeAnchor。")]
        [SerializeField] private Transform cameraTransform;

        [Tooltip("開發用 HUD 文字的世界座標高度（公尺）。")]
        [SerializeField] private float hudTextHeight = 0.03f;

        /// <summary>目前的 CUE 編號。還沒收到任何 /cue/state 之前是 -1。</summary>
        public int CurrentCue { get; private set; } = -1;

        /// <summary>目前這個 CUE 已經進行的秒數（Server 權威值，這裡不本地外插）。</summary>
        public float Elapsed { get; private set; }

        /// <summary>目前這個 CUE 的總長度（秒）。</summary>
        public float Duration { get; private set; }

        /// <summary>是否已經收過至少一次 /cue/state。</summary>
        public bool HasReceivedCueState { get; private set; }

        /// <summary>CUE 真的切換時才觸發（不是每次 5Hz 收到都觸發）:(newCue, startElapsed)。
        /// 之後掛 Timeline 的模組訂閱這個去切換內容、並跳轉到 startElapsed 的位置。</summary>
        public event System.Action<int, float> CueEntered;

        /// <summary>每次收到 /cue/state 都觸發:(cue, elapsed, duration),
        /// 給需要持續跟 Server 對時（不只是切換瞬間）的模組用。</summary>
        public event System.Action<int, float, float> CueStateUpdated;

        private TextMeshPro _hudText;

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnEnable() => networkClient.CueStateReceived += OnCueStateReceived;

        private void OnDisable() => networkClient.CueStateReceived -= OnCueStateReceived;

        private void OnCueStateReceived(int cue, float elapsed, float duration)
        {
            var changed = !HasReceivedCueState || cue != CurrentCue;

            HasReceivedCueState = true;
            CurrentCue = cue;
            Elapsed = elapsed;
            Duration = duration;

            if (changed)
            {
                CueEntered?.Invoke(cue, elapsed);
            }

            CueStateUpdated?.Invoke(cue, elapsed, duration);
            UpdateHud();
        }

        private void UpdateHud()
        {
            // 體驗者頭盔不顯示（沉浸感）；角色還沒決定前也先不顯示
            var visible = showDevHud && networkClient.HasStarted &&
                (networkClient.LocalRole == Role.Performer || showHudOnExperiencer);
            if (!visible)
            {
                if (_hudText != null)
                {
                    _hudText.gameObject.SetActive(false);
                }

                return;
            }

            var text = $"CUE {CurrentCue}\n{Elapsed:F1}s / {Duration:F1}s";
            if (_hudText == null)
            {
                _hudText = HudTextFactory.Create(
                    cameraTransform, text, HudLayout.CueState, hudTextHeight, Color.yellow);
                if (networkClient.LocalRole == Role.Performer)
                {
                    HudTextFactory.SetAlpha(_hudText, PerformerUi.Alpha);
                }
            }
            else
            {
                _hudText.text = text;
                _hudText.gameObject.SetActive(true);
            }
        }
    }
}
