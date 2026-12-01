using UnityEngine;

namespace NTT.Common
{
    /// <summary>
    /// 開發用 HUD 文字的固定版位，集中放一個地方，不要讓四個各自獨立的腳本
    /// （RoleSelector、CalibrationService 的指示/手部座標、DisconnectIndicator）
    /// 各自猜座標，結果疊在一起。
    ///
    /// RoleSelector 跟 CalibrationService 的指示文字會在角色還沒選完、Server 還沒連上時
    /// 同時出現，所以上下分層；斷線警告跟手部座標只在各自的時機出現，放角落即可。
    /// 這裡只是版面配置，不是最終美術。
    /// </summary>
    public static class HudLayout
    {
        public const float Distance = 1f;

        // 四個版位都置中（x=0），用垂直間距疊成一直欄，避免用猜的文字寬度
        // 去算水平要留多少間距結果還是疊在一起（之前右上角版位就是這樣疊到選單上）。
        // 由上到下：斷線警告 → 選角色選單 → 校準進度指示 → 手部座標讀出。
        private const float Step = 0.3f;

        // 最上方：斷線警告（角色還沒選完、Server 還沒連上時最可能跟選單同時出現，
        // 所以放在選單上面而不是旁邊）。
        public static readonly Vector3 DisconnectWarning = new(0f, Step * 2f, Distance);

        // 選角色選單（啟動時最先看到的東西）。
        public static readonly Vector3 RoleMenu = new(0f, Step, Distance);

        // 演出前的角色大字（RoleBadge）：角色選完才出現，跟選單不會同時存在，共用同一個版位。
        public static readonly Vector3 RoleBadge = RoleMenu;

        // 校準進度指示（請看 QR code／手動校準步驟）。
        public static readonly Vector3 CalibrationInstruction = new(0f, 0f, Distance);

        // 即時手部錨點座標讀出（只在校準完成後顯示，不會跟上面兩個同時出現）。
        public static readonly Vector3 HandReadout = new(0f, -Step, Distance);

        // 最下方：開發用 CUE 狀態讀出（目前第幾個 CUE、經過時間），方便測試對時。
        public static readonly Vector3 CueState = new(0f, -Step * 2f, Distance);
    }
}
