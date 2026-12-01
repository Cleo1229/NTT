using System;

namespace NTT.Objects
{
    /// <summary>
    /// 對應 docs/04 第三節第 2 小節、第四節第 2 小節的可調數值，不寫死在程式裡。
    /// 物件本身的清單（id、連哪隻手）不在這裡——那是 Server 端的設定，Unity 只接收
    /// /object/state 裡已經算好的 hand 欄位,不自己猜。
    /// </summary>
    [Serializable]
    public class SoundObjectsConfig
    {
        // 抓著物件移動時，/object/move 的送出頻率（Hz），對應 docs/02 的 30Hz。
        public float moveSendRateHz = 30f;

        // 物件在這些 CUE 顯示（SCENE2 = CUE3 起出現，SCENE3 = CUE6 可互動）
        public int[] visibleCues = { 3, 4, 5, 6 };

        // 使用者指示（2026-11-15）：進場時溶解出現、最後溶解消失（美術 shader Custom/object_Patched 加了 _DissolveReveal）。
        // 出現：visibleCues 第一個 CUE（CUE3）開頭 appearSeconds 秒；直接跳進後面的 CUE 就直接完整顯示。
        // 消失：disappearCue（CUE7，SCENE3 結束）開頭 disappearSeconds 秒內溶解掉，期間不能互動
        public float appearStartSeconds = 0f;
        public float appearSeconds = 3f;
        public int disappearCue = 7;
        public float disappearSeconds = 3f;
        public float dissolveNoiseScale = 25f;   // 每公尺幾格（物件約 18cm）
        public float dissolveEdgeWidth = 0.06f;
        public UnityEngine.Color dissolveEdgeColor = new(1.5f, 1.5f, 1.5f, 1f);

        // 使用者指示（2026-11-15）：每個物件下面一盞點光源，跟著溶解一起淡入（CUE3 開頭）、淡出（CUE7 開頭）。
        // CUE3–4 平行光是關的（SceneLighting），這時主要的光就是它們。不投影（Quest 效能）
        public bool pointLight = true;
        public UnityEngine.Vector3 pointLightOffset = new(0f, -0.15f, 0f); // 相對物件（公尺），負的＝下方
        public float pointLightRange = 1.2f;
        public float pointLightIntensity = 1.5f;
        public UnityEngine.Color pointLightColor = new(1f, 0.95f, 0.85f, 1f);

        // 表演者用波形圓環抓到物件後，物件飛到手上花幾秒
        public float flyToHandSeconds = 0.35f;

        // 物件模型（美術 Geometric Objects Variant prefab）裡用哪些子物件：id 1 用第 1 個、id 2 用第 2 個……，超過就循環
        // （使用者指示：用 01–05，06 Ball 不用）
        public string[] modelChildNames = { "01", "02", "03", "04", "05" };

        // 美術模型的大小：false = 縮放到 artModelDiameterMeters（使用者指示：原本 0.5–1m 太大，縮到約一個手掌）；
        // true = 用美術模型原本的大小。材質：true = 用美術材質，false = 換成 objectGlowMaterial（舊的 Star 做法）
        public bool keepModelSize = false;
        public float artModelDiameterMeters = 0.18f;
        // 整體放大倍率（乘在上面的直徑上，絲線落點半徑跟著縮放）。2026-11-24 使用者指示放大 1.5 倍；
        // 用新欄位而不是直接改直徑，頭盔上已存在的設定檔不用刪（新欄位自動用預設值）。碰觸距離在 ObjectSoundsConfig.touchScale
        public float sizeScale = 1.5f;
        public bool keepModelMaterials = true;

        // 物件外觀：直徑（公尺，keepModelSize = false 時才用）、像星球一樣自轉（度/秒、轉軸傾斜角度）
        public float objectDiameterMeters = 0.15f;
        public float spinDegreesPerSecond = 12f;
        public float spinAxisTiltDegrees = 23.5f;

        // 發光亮度（Twinkle shader 的 _Brightness）：未靜音、靜音、碰觸瞬間
        public float brightnessOpen = 4f;
        public float brightnessMuted = 0.6f;
        public float brightnessFlash = 8f;

        // 材質沒有 _Brightness（美術 DeformableObject shader）時，亮度改成乘在 _Color 上：倍率 = 亮度 / brightnessOpen
        public float colorBrightnessMax = 2f;

        // Twinkle shader 本身的閃爍（美術材質是速度 0.6、深度 2，深度超過 1 會過衝，看起來一直在閃，不舒服）。
        // 執行時改成緩慢、輕微的微光；深度 0 = 完全不閃。只改物件的實例，不動材質檔
        public float twinkleSpeed = 0.2f;
        public float twinkleDepth = 0.25f;
        public float twinkleMinBrightness = 1f;
    }
}
