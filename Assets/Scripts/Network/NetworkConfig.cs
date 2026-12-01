using System;

namespace NTT.Network
{
    /// <summary>
    /// 可調數值放這裡，不寫死在程式裡。開發期 role 設 "ask" 會跳選單；
    /// 演出前把 role 直接改成 "experiencer" 或 "performer" 就不會再跳選單。
    /// </summary>
    [Serializable]
    public class NetworkConfig
    {
        public string role = "ask";

        public string serverIp = "192.168.10.2";
        public int serverPort = 9000;

        // 自動連線（doc/02 第六節）：聽 Server 在區網廣播的 /server/here。目前設定的 serverIp 超過
        // discoveryStaleSeconds 沒有廣播，就改連正在廣播的那台並存回這個檔案。場地網路擋廣播時就只能靠上面手動填的 serverIp
        public bool autoDiscoverServer = true;
        public int discoveryPort = 9002;
        public float discoveryStaleSeconds = 3f;
        public int localListenPort = 9001;

        public float helloIntervalSeconds = 1f;
        public float cueTimeoutSeconds = 2f;

        // 送出失敗（例如 Android 在 Wi-Fi 剛恢復/喚醒那一刻 Connect() 的 UDP socket
        // 卡到一個失效的路由，之後送什麼都是 SocketException: Network is unreachable）
        // 時，重建 socket 的最短間隔，避免短時間內一直重建。
        public float socketRecreateCooldownSeconds = 2f;

        // 開發用斷線提示；演出時可關閉（見 docs/04 第二節第 1 小節）。
        public bool showDisconnectWarning = true;
    }
}
