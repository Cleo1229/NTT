using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 蜘蛛絲／蠶絲的外觀參數（NTT 加，使用者指示：手的線改成很多細絲聚成一束，兩端在手指散開）。
/// HandThreadsBridge 從設定檔 hand_threads_bridge_config.json 讀進來再交給 HandThreads。
/// </summary>
[Serializable]
public class SilkSettings
{
    [Tooltip("主幹模式（使用者指示）：每根指尖冒出很多細絲，在離指尖 gatherLength 處匯聚成一個點，從那個點延伸出一條主幹線到另一端"
             + "（另一端同樣散成細絲接到指尖）；五條主幹之間用細絲連成網。中間只有五條線，比每根細絲都畫一整條省很多。"
             + "false = 舊的單束模式（所有絲聚成一束）")]
    public bool trunkMode = true;
    [Tooltip("細絲從指尖到匯聚點的距離（公尺）")]
    public float gatherLength = 0.1f;
    [Tooltip("每根指尖冒出幾根細絲、每根幾個點")]
    public int fanFibersPerTip = 8;
    public int fanPoints = 14;
    [Tooltip("細絲往外彎的程度（公尺），不要每根都是直線")]
    public float fanBow = 0.008f;
    [Tooltip("主幹線的粗細（公尺）與點數")]
    public float trunkWidth = 0.0016f;
    public int trunkPoints = 40;
    [Tooltip("指尖出絲點散開的範圍（公尺）")]
    public float tipSpread = 0.014f;
    [Tooltip("主幹的粗細（細絲聚在一起的半徑，公尺）")]
    public float trunkRadius = 0.0018f;
    [Tooltip("五條主幹在中段往外分開多少（公尺），中間才有空間結網")]
    public float trunkSpread = 0.025f;
    [Tooltip("主幹之間的網狀細絲：每一束幾條、最長多長（公尺）、下垂、粗細與透明度倍率")]
    public int webCount = 60;
    public float webMaxLength = 0.09f;
    public float webSag = 0.12f;
    public float webWidthScale = 0.5f;
    public float webAlphaScale = 0.75f;
    [Tooltip("網狀細絲兩端在各自主幹上錯開多少（u），錯開才會斜斜交錯像網")]
    public float webSkew = 0.06f;

    [Tooltip("每一束幾根細絲（主幹模式：平均分給五根手指）")]
    public int fiberCount = 45;
    [Tooltip("每根絲的點數（越多越平滑）")]
    public int pointsPerFiber = 64;

    [Tooltip("細絲寬度（公尺），每根在範圍內隨機")]
    public float widthMin = 0.0004f;
    public float widthMax = 0.0011f;
    [Tooltip("沿著每根絲的粗細起伏：0 = 均勻，1 = 最細的地方幾乎沒有；頻率 = 沿線每公尺起伏幾次")]
    [Range(0f, 1f)] public float widthVariation = 0.85f;
    public float widthVariationFrequency = 9f;
    [Tooltip("比例多少的絲整根比較粗（束裡的主要絲線）與倍率")]
    [Range(0f, 1f)] public float thickFraction = 0.12f;
    public float thickScale = 2.5f;
    [Tooltip("細絲透明度，每根在範圍內隨機；疊在一起的地方會比較白")]
    public float alphaMin = 0.2f;
    public float alphaMax = 0.65f;
    public Color color = new Color(0.92f, 0.92f, 0.9f, 1f);

    [Tooltip("聚成一束時的半徑（公尺）")]
    public float bundleRadius = 0.006f;
    [Tooltip("比例多少的絲比較鬆，離束中心較遠（形成毛茸茸的外圈）與倍率")]
    [Range(0f, 1f)] public float looseFraction = 0.3f;
    public float looseRadiusScale = 2.5f;
    [Tooltip("兩端從指尖散開到聚成一束的距離（公尺）")]
    public float fanLength = 0.13f;
    [Tooltip("指尖出絲點的隨機偏移（公尺）")]
    public float tipJitter = 0.01f;
    [Tooltip("束裡的絲互相纏繞：每公尺轉幾圈")]
    public float twistTurnsPerMeter = 1.2f;

    [Tooltip("每根絲的細微毛躁起伏（公尺）與頻率（沿線每公尺幾次），散開處比束裡明顯")]
    public float frizzAmplitude = 0.0025f;
    public float frizzFrequency = 18f;
    public float frizzSpeed = 0.35f;

    [Tooltip("每根絲在束裡的位置沿著長度漂移（0 = 固定，1 = 在整個束裡亂竄）：絲會互相交叉穿梭，看起來像網（參考照片的蠶絲）")]
    [Range(0f, 1f)] public float wander = 0.85f;
    [Tooltip("漂移的頻率（沿線每公尺換位置幾次）")]
    public float wanderFrequency = 5f;

    [Tooltip("捲曲：每根絲細小不規則的折角（公尺）與頻率（沿線每公尺幾個折），蠶絲本來就是捲的")]
    public float crimpAmplitude = 0.0016f;
    public float crimpFrequency = 45f;

    [Tooltip("根部亂絲：每隻手的指尖附近幾根短短、繞小圈的絲（參考照片繭旁邊的毛邊）")]
    public int fuzzPerEnd = 16;
    [Tooltip("亂絲長度（公尺）與繞圈半徑（公尺）、圈數")]
    public float fuzzLengthMin = 0.02f;
    public float fuzzLengthMax = 0.06f;
    public float fuzzCurlRadius = 0.006f;
    public float fuzzLoops = 2.5f;

    [Tooltip("中段鬆脫出來繞一小段再回去的絲：比例、離開束的距離（公尺）")]
    [Range(0f, 1f)] public float strayFraction = 0.25f;
    public float strayAmplitude = 0.014f;

    [Tooltip("絲與絲之間的連接絲（使用者指示：像蜘蛛網／吐絲，線跟線之間有連接線）：每一束幾條")]
    public int linkCount = 0;
    [Tooltip("連接絲比例多少落在兩端散開的地方（那裡絲分得開，網狀最明顯）；其餘在整條上隨機")]
    [Range(0f, 1f)] public float linkEndBias = 0.6f;
    [Tooltip("兩點距離超過這個值（公尺）就不畫，避免拉出橫跨畫面的長線")]
    public float linkMaxLength = 0.12f;
    [Tooltip("連接絲兩端在各自的絲上可以錯開多少（u，0~1），錯開才會斜斜的像網")]
    public float linkSkew = 0.08f;
    [Tooltip("連接絲中間下垂（長度的比例）")]
    public float linkSag = 0.25f;
    [Tooltip("連接絲的粗細與透明度 = 主絲的幾倍")]
    public float linkWidthScale = 0.8f;
    public float linkAlphaScale = 1f;
    public int linkSegments = 7;

    [Tooltip("每根絲在畫面上至少幾個像素寬（太細會斷成虛線、閃爍）；被加寬時會自動變淡，看起來一樣細")]
    public float minPixelWidth = 2f;
}

/// <summary>
/// 把一束絲（很多細絲：一端從起點各指尖散出，中間聚成一束，另一端散到終點各指尖／物件落點）
/// 組成面向相機的細長條網格。所有束寫進同一個 Mesh，一次繪製。
/// </summary>
public class SilkBundle
{
    struct Fiber
    {
        public int startFinger, endFinger;
        public Vector3 startJitter, endJitter;
        public float radius, angle, width, alpha;
        public float seed;
        public float strayFrom, strayTo, strayAmp;
    }

    struct Fuzz
    {
        public bool atEnd;      // false = 起點那隻手，true = 終點那一端
        public int finger;
        public Vector3 jitter;
        public float length, curl, loops, phase, width, alpha, seed;
    }

    struct Link
    {
        public int a, b;
        public float ua, ub, width, alpha, seed;
    }

    // 每根絲沿線、不隨時間變的部分（漂移後在束裡的位置、捲曲、粗細）先算好，每幀只算會動的部分（效能：Quest CPU）。
    // 沿線位置用固定的名目長度換算，實際兩端距離改變時形狀不跟著重算（看不出差別）
    const float NominalLength = 0.45f;

    sealed class FiberShape
    {
        public float[] bundleX, bundleY;   // 束裡相對中心線的位置（N1、N2 方向，公尺，未含 twist）
        public float[] twist;              // 纏繞角度（弧度）
        public float[] crimpX, crimpY;     // 捲曲（N1、N2 方向，公尺）
        public float[] width;              // 粗細倍率
    }

    struct FanFiber
    {
        public int finger;
        public bool atEnd;
        public Vector3 jitter;
        public float bowAngle, bowAmount, width, alpha, seed;
    }

    struct Web
    {
        public int a, b;
        public float ua, ub, width, alpha, seed;
    }

    readonly Fiber[] fibers;
    readonly Web[] webs;
    readonly FanFiber[] fans;
    Vector3[] fanPts = new Vector3[0];
    float[] fanWidths = new float[0];
    Vector3[] trunkPts = new Vector3[0];
    float[] trunkWidths = new float[0];
    Vector3[][] trunkCenter = new Vector3[0][];
    FiberShape[] shapes = new FiberShape[0];
    readonly Fuzz[] fuzz;
    readonly Link[] links;
    readonly SilkSettings s;
    Vector3[] pts = new Vector3[0];
    float[] widths = new float[0];
    Vector3[][] fiberPts = new Vector3[0][];
    Vector3[] linkPts = new Vector3[0];
    float[] linkWidths = new float[0];

    public SilkBundle(SilkSettings settings, int seed)
    {
        s = settings;
        var rng = new System.Random(seed);
        float R() => (float)rng.NextDouble();
        fibers = new Fiber[Mathf.Max(1, s.fiberCount)];
        for (int i = 0; i < fibers.Length; i++)
        {
            var f = new Fiber
            {
                startFinger = i % 5,
                endFinger = s.trunkMode ? i % 5 : rng.Next(5),
                startJitter = new Vector3(R() - 0.5f, R() - 0.5f, R() - 0.5f) * 2f,
                endJitter = new Vector3(R() - 0.5f, R() - 0.5f, R() - 0.5f) * 2f,
                // 半徑偏向中心（sqrt 讓束的截面均勻），角度隨機
                radius = Mathf.Sqrt(R()) * (R() < s.looseFraction ? s.looseRadiusScale : 1f),
                angle = R() * Mathf.PI * 2f,
                width = Mathf.Lerp(s.widthMin, s.widthMax, R()) * (R() < s.thickFraction ? s.thickScale : 1f),
                alpha = Mathf.Lerp(s.alphaMin, s.alphaMax, R()),
                seed = R() * 100f,
            };
            if (R() < s.strayFraction)
            {
                f.strayFrom = Mathf.Lerp(0.2f, 0.6f, R());
                f.strayTo = Mathf.Min(0.95f, f.strayFrom + Mathf.Lerp(0.1f, 0.3f, R()));
                f.strayAmp = s.strayAmplitude * Mathf.Lerp(0.4f, 1f, R());
            }
            fibers[i] = f;
        }

        BuildShapes();

        // 主幹模式的扇形細絲：每根指尖、兩端各 fanFibersPerTip 根
        fans = new FanFiber[s.trunkMode ? 5 * 2 * Mathf.Max(0, s.fanFibersPerTip) : 0];
        for (int i = 0; i < fans.Length; i++)
        {
            fans[i] = new FanFiber
            {
                finger = i % 5,
                atEnd = (i / 5) % 2 == 1,
                jitter = new Vector3(R() - 0.5f, R() - 0.5f, R() - 0.5f) * 2f,
                bowAngle = R() * Mathf.PI * 2f,
                bowAmount = s.fanBow * Mathf.Lerp(0.2f, 1f, R()),
                width = Mathf.Lerp(s.widthMin, s.widthMax, R()) * (R() < s.thickFraction ? s.thickScale : 1f),
                alpha = Mathf.Lerp(s.alphaMin, s.alphaMax, R()),
                seed = R() * 100f,
            };
        }

        // 主幹之間的網：多半連隔壁那條主幹，偶爾跳一條
        webs = new Web[s.trunkMode ? Mathf.Max(0, s.webCount) : 0];
        for (int i = 0; i < webs.Length; i++)
        {
            int a = rng.Next(5);
            int step = R() < 0.8f ? 1 : 2;
            int b = R() < 0.5f ? a + step : a - step;
            if (b < 0 || b > 4) b = a + (a + step <= 4 ? step : -step);
            float u = Mathf.Lerp(0.12f, 0.88f, R());
            webs[i] = new Web
            {
                a = a,
                b = b,
                ua = u,
                ub = Mathf.Clamp(u + (R() * 2f - 1f) * s.webSkew, 0.05f, 0.95f),
                width = Mathf.Lerp(s.widthMin, s.widthMax, R()) * s.webWidthScale,
                alpha = Mathf.Lerp(s.alphaMin, s.alphaMax, R()) * s.webAlphaScale,
                seed = R() * 100f,
            };
        }

        // 根部亂絲：兩端各 fuzzPerEnd 根
        fuzz = new Fuzz[Mathf.Max(0, s.fuzzPerEnd) * 2];
        for (int i = 0; i < fuzz.Length; i++)
        {
            fuzz[i] = new Fuzz
            {
                atEnd = i >= fuzz.Length / 2,
                finger = rng.Next(5),
                jitter = new Vector3(R() - 0.5f, R() - 0.5f, R() - 0.5f) * 2f,
                length = Mathf.Lerp(s.fuzzLengthMin, s.fuzzLengthMax, R()),
                curl = s.fuzzCurlRadius * Mathf.Lerp(0.4f, 1.3f, R()),
                loops = s.fuzzLoops * Mathf.Lerp(0.5f, 1.5f, R()),
                phase = R() * Mathf.PI * 2f,
                width = Mathf.Lerp(s.widthMin, s.widthMax, R()) * 0.8f,
                alpha = Mathf.Lerp(s.alphaMin, s.alphaMax, R()),
                seed = R() * 100f,
            };
        }

        // 連接絲：隨機兩根絲之間，位置多半落在兩端散開處
        links = new Link[fibers.Length > 1 ? Mathf.Max(0, s.linkCount) : 0];
        for (int i = 0; i < links.Length; i++)
        {
            int a = rng.Next(fibers.Length);
            int b = (a + 1 + rng.Next(fibers.Length - 1)) % fibers.Length;
            float u;
            if (R() < s.linkEndBias)
            {
                float t = R() * R();   // 偏向最末端
                u = R() < 0.5f ? 0.02f + t * 0.25f : 0.98f - t * 0.25f;
            }
            else
            {
                u = Mathf.Lerp(0.1f, 0.9f, R());
            }
            links[i] = new Link
            {
                a = a,
                b = b,
                ua = u,
                ub = Mathf.Clamp01(u + (R() * 2f - 1f) * s.linkSkew),
                width = Mathf.Lerp(s.widthMin, s.widthMax, R()) * s.linkWidthScale,
                alpha = Mathf.Lerp(s.alphaMin, s.alphaMax, R()) * s.linkAlphaScale,
                seed = R() * 100f,
            };
        }
    }

    void BuildShapes()
    {
        int n = Mathf.Max(4, s.pointsPerFiber);
        shapes = new FiberShape[fibers.Length];
        for (int fi = 0; fi < fibers.Length; fi++)
        {
            var f = fibers[fi];
            var sh = new FiberShape
            {
                bundleX = new float[n], bundleY = new float[n], twist = new float[n],
                crimpX = new float[n], crimpY = new float[n], width = new float[n],
            };
            for (int i = 0; i < n; i++)
            {
                float d = i / (float)(n - 1) * NominalLength;
                // 漂移：半徑與角度沿線變化，絲互相交叉穿梭
                float wr = (Mathf.PerlinNoise(d * s.wanderFrequency + f.seed, f.seed * 0.37f) - 0.5f) * 2f;
                float wa = (Mathf.PerlinNoise(d * s.wanderFrequency * 0.8f + f.seed + 51.3f, f.seed * 0.53f) - 0.5f) * 2f;
                float ang = f.angle + wa * Mathf.PI * s.wander;
                float r = Mathf.Clamp(f.radius + wr * 1.2f * s.wander, 0.05f, s.looseRadiusScale) * s.bundleRadius;
                sh.bundleX[i] = Mathf.Cos(ang) * r;
                sh.bundleY[i] = Mathf.Sin(ang) * r;
                sh.twist[i] = d * s.twistTurnsPerMeter * Mathf.PI * 2f;
                // 捲曲：sign·√|x| 讓轉折比較尖
                float c1 = (Mathf.PerlinNoise(d * s.crimpFrequency + f.seed * 1.7f, f.seed) - 0.5f) * 2f;
                float c2 = (Mathf.PerlinNoise(d * s.crimpFrequency * 1.13f + f.seed * 2.3f + 13.7f, f.seed) - 0.5f) * 2f;
                sh.crimpX[i] = Mathf.Sign(c1) * Mathf.Sqrt(Mathf.Abs(c1)) * s.crimpAmplitude;
                sh.crimpY[i] = Mathf.Sign(c2) * Mathf.Sqrt(Mathf.Abs(c2)) * s.crimpAmplitude;
                float wn = Mathf.PerlinNoise(d * s.widthVariationFrequency + f.seed * 3.7f, f.seed);
                sh.width[i] = Mathf.Lerp(1f - s.widthVariation, 1f + s.widthVariation * 0.6f, wn);
            }
            shapes[fi] = sh;
        }
    }

    Vector3[] coreCache = new Vector3[0];

    /// <summary>
    /// 把這一束加進網格資料。core(u) = 絲束中心線（含下垂、波動），u 0→1 從起點到終點；
    /// reveal = 吐絲進度（只畫到 u = reveal）；widthScale、alphaScale 給吸附與溶解用。
    /// </summary>
    public void Append(Vector3[] startTips, Vector3[] endTips, Func<float, Vector3> coreOffset,
                       float reveal, float widthScale, float alphaScale, Vector3 cameraPos, float time,
                       List<Vector3> verts, List<Vector3> sides, List<Color> colors, List<Vector2> uvs, List<Vector2> halfWidths,
                       List<int> tris)
    {
        if (reveal <= 0.001f || widthScale <= 0.001f || alphaScale <= 0.001f) return;

        Vector3 cS = Average(startTips), cE = Average(endTips);
        Vector3 axis = cE - cS;
        float len = axis.magnitude;
        if (len < 1e-4f) return;
        Vector3 T = axis / len;
        Vector3 N1 = Vector3.Cross(T, Vector3.up);
        if (N1.sqrMagnitude < 1e-4f) N1 = Vector3.Cross(T, Vector3.right);
        N1.Normalize();
        Vector3 N2 = Vector3.Cross(T, N1);

        int n = Mathf.Max(4, s.pointsPerFiber);
        if (pts.Length != n) { pts = new Vector3[n]; widths = new float[n]; }
        if (fiberPts.Length != fibers.Length || (fiberPts.Length > 0 && fiberPts[0].Length != n))
        {
            fiberPts = new Vector3[fibers.Length][];
            for (int i = 0; i < fibers.Length; i++) fiberPts[i] = new Vector3[n];
        }
        float fan = Mathf.Min(s.fanLength, len * 0.45f);

        // 整束共用的中心線擺動：每個點算一次，不要每根絲各算一遍
        if (coreCache.Length != n) coreCache = new Vector3[n];
        for (int i = 0; i < n; i++) coreCache[i] = coreOffset(i / (float)(n - 1) * reveal);
        float t = time * s.frizzSpeed;

        // 主幹模式：五條主幹的中心線（一根手指對一根手指），中段沿著手指張開的方向再往外分開一點
        if (s.trunkMode)
        {
            if (trunkCenter.Length != 5 || trunkCenter[0].Length != n)
            {
                trunkCenter = new Vector3[5][];
                for (int k = 0; k < 5; k++) trunkCenter[k] = new Vector3[n];
            }
            for (int k = 0; k < 5; k++)
            {
                Vector3 spreadDir = (startTips[k] - cS) + (endTips[k] - cE);
                spreadDir -= T * Vector3.Dot(spreadDir, T);
                spreadDir = spreadDir.sqrMagnitude > 1e-8f ? spreadDir.normalized : (k % 2 == 0 ? N1 : -N1);
                float breathe = 0.75f + 0.25f * Mathf.Sin(t * 0.9f + k * 1.7f);
                for (int i = 0; i < n; i++)
                {
                    float u = i / (float)(n - 1) * reveal;
                    trunkCenter[k][i] = Vector3.Lerp(startTips[k], endTips[k], u) + coreCache[i]
                                        + spreadDir * (s.trunkSpread * Mathf.Sin(Mathf.PI * u) * breathe);
                }
            }
        }

        if (s.trunkMode)
        {
            AppendTrunks(startTips, endTips, T, N1, N2, n, reveal, widthScale, alphaScale, cameraPos, t,
                         verts, sides, colors, uvs, halfWidths, tris);
            AppendWeb(n, reveal, widthScale, alphaScale, cameraPos, time, verts, sides, colors, uvs, halfWidths, tris);
            AppendFuzz(startTips, endTips, T, N1, N2, reveal, widthScale, alphaScale, cameraPos, time,
                       verts, sides, colors, uvs, halfWidths, tris);
            return;
        }

        for (int fi = 0; fi < fibers.Length; fi++)
        {
            var f = fibers[fi];
            float jit = s.trunkMode ? s.tipSpread : s.tipJitter;
            Vector3 pS = startTips[f.startFinger] + f.startJitter * jit;
            Vector3 pE = endTips[f.endFinger] + f.endJitter * jit;
            float lenF = s.trunkMode ? Mathf.Max(Vector3.Distance(startTips[f.startFinger], endTips[f.endFinger]), 1e-3f) : len;
            float fanF = s.trunkMode ? Mathf.Min(s.gatherLength, lenF * 0.45f) : fan;
            float radiusScale = s.trunkMode ? s.trunkRadius / Mathf.Max(s.bundleRadius, 1e-5f) : 1f;
            var trunk = s.trunkMode ? trunkCenter[f.startFinger] : null;

            var sh = shapes[fi];
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)(n - 1) * reveal;
                float d = u * lenF;
                Vector3 wave = coreCache[i];

                // 散開 → 聚攏：兩端 g = 0（在自己的指尖），中間 g = 1（在束／主幹裡）
                float g = Smooth01(d / Mathf.Max(fanF, 1e-4f)) * Smooth01((lenF - d) / Mathf.Max(fanF, 1e-4f));

                // 束裡的位置：預先算好的漂移位置，再整體纏繞（旋轉 twist）
                float tw = sh.twist[i], cs = Mathf.Cos(tw), sn = Mathf.Sin(tw);
                float bx = sh.bundleX[i] * cs - sh.bundleY[i] * sn;
                float by = sh.bundleX[i] * sn + sh.bundleY[i] * cs;
                Vector3 inBundle = trunk != null
                    ? trunk[i] + (N1 * bx + N2 * by) * radiusScale
                    : cS + axis * u + wave + N1 * bx + N2 * by;
                Vector3 own = Vector3.Lerp(pS, pE, u) + wave;
                Vector3 p = Vector3.Lerp(own, inBundle, g);

                // 毛躁：每根絲自己的細微起伏，散開處比較明顯
                float fz = s.frizzAmplitude * (1f - 0.65f * g);
                // 用幾個不同頻率的正弦疊加（比 Perlin 便宜很多，Quest CPU）
                float fa = d * s.frizzFrequency;
                float fx = Mathf.Sin(fa + f.seed + t * 1.3f) * 0.6f + Mathf.Sin(fa * 2.17f + f.seed * 1.9f - t) * 0.4f;
                float fy = Mathf.Sin(fa * 1.31f + f.seed * 2.7f - t * 0.9f) * 0.6f + Mathf.Sin(fa * 2.63f + f.seed * 0.7f + t * 1.1f) * 0.4f;
                p += N1 * (fx * fz) + N2 * (fy * fz);

                // 捲曲（預先算好），束裡稍微弱一點
                float ck = 1f - 0.4f * g;
                p += N1 * (sh.crimpX[i] * ck) + N2 * (sh.crimpY[i] * ck);

                // 鬆脫的絲：在 strayFrom~strayTo 之間鼓出去一個弧
                if (f.strayAmp > 0f && u > f.strayFrom && u < f.strayTo)
                {
                    float k = Mathf.Sin(Mathf.PI * (u - f.strayFrom) / (f.strayTo - f.strayFrom));
                    p += (N1 * Mathf.Cos(f.angle) + N2 * Mathf.Sin(f.angle)) * (f.strayAmp * k * k);
                }

                pts[i] = p;
                widths[i] = sh.width[i];
            }

            Array.Copy(pts, fiberPts[fi], n);
            AppendRibbon(pts, f.width * widthScale, f.alpha * alphaScale, cameraPos, verts, sides, colors, uvs, halfWidths, tris);
        }

        AppendLinks(n, reveal, len, widthScale, alphaScale, cameraPos, time, verts, sides, colors, uvs, halfWidths, tris);
        if (s.trunkMode)
            AppendWeb(n, reveal, widthScale, alphaScale, cameraPos, time, verts, sides, colors, uvs, halfWidths, tris);
        AppendFuzz(startTips, endTips, T, N1, N2, reveal, widthScale, alphaScale, cameraPos, time,
                   verts, sides, colors, uvs, halfWidths, tris);
    }

    Vector3[] fuzzPts = new Vector3[0];
    float[] fuzzWidths = new float[0];

    // 根部亂絲：從指尖往束的方向伸出一小段，一邊前進一邊繞小圈，越往外越淡（自由端）
    void AppendFuzz(Vector3[] startTips, Vector3[] endTips, Vector3 T, Vector3 N1, Vector3 N2, float reveal,
                    float widthScale, float alphaScale, Vector3 cameraPos, float time,
                    List<Vector3> verts, List<Vector3> sides, List<Color> colors, List<Vector2> uvs, List<Vector2> halfWidths,
                    List<int> tris)
    {
        const int m = 22;
        if (fuzzPts.Length != m)
        {
            fuzzPts = new Vector3[m];
            fuzzWidths = new float[m];
        }

        foreach (var z in fuzz)
        {
            // 終點那端要等絲吐到才出現；起點那端一開始吐絲就有
            float grow = z.atEnd ? Mathf.InverseLerp(0.9f, 1f, reveal) : Mathf.InverseLerp(0f, 0.15f, reveal);
            if (grow <= 0.001f) continue;
            Vector3 root = (z.atEnd ? endTips[z.finger] : startTips[z.finger]) + z.jitter * s.tipJitter;
            Vector3 dir = z.atEnd ? -T : T;
            for (int i = 0; i < m; i++)
            {
                float t = i / (float)(m - 1) * grow;
                float a = z.phase + t * z.loops * Mathf.PI * 2f;
                float cr = z.curl * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t * 1.4f));   // 根部貼著，往外繞開
                Vector3 q = root + dir * (z.length * t) + (N1 * Mathf.Cos(a) + N2 * Mathf.Sin(a)) * cr;
                float c1 = (Mathf.PerlinNoise(t * 9f + z.seed, time * s.frizzSpeed) - 0.5f) * 2f;
                q += N2 * (c1 * s.crimpAmplitude);
                fuzzPts[i] = q;
                fuzzWidths[i] = 1f - 0.7f * t;   // 往自由端變細
            }
            AppendRibbon(fuzzPts, fuzzWidths, z.width * widthScale, z.alpha * alphaScale, cameraPos,
                         verts, sides, colors, uvs, halfWidths, tris);
        }
    }

    // 連接絲：兩根絲上各取一點，中間微微下垂、帶一點毛躁；距離太遠或還沒吐到那裡就不畫
    void AppendLinks(int n, float reveal, float len, float widthScale, float alphaScale, Vector3 cameraPos, float time,
                     List<Vector3> verts, List<Vector3> sides, List<Color> colors, List<Vector2> uvs, List<Vector2> halfWidths,
                     List<int> tris)
    {
        int m = Mathf.Max(3, s.linkSegments);
        if (linkPts.Length != m)
        {
            linkPts = new Vector3[m];
            linkWidths = new float[m];
            for (int i = 0; i < m; i++) linkWidths[i] = 1f;
        }

        foreach (var l in links)
        {
            if (l.ua > reveal || l.ub > reveal) continue;
            Vector3 a = SampleFiber(fiberPts[l.a], n, l.ua / reveal);
            Vector3 b = SampleFiber(fiberPts[l.b], n, l.ub / reveal);
            Vector3 d = b - a;
            float dist = d.magnitude;
            if (dist < 1e-4f || dist > s.linkMaxLength) continue;

            // 快到上限時漸淡，不要忽然出現／消失
            float fade = 1f - Mathf.InverseLerp(s.linkMaxLength * 0.7f, s.linkMaxLength, dist);
            Vector3 side = Vector3.Cross(d / dist, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(d / dist, Vector3.right);
            side.Normalize();
            for (int i = 0; i < m; i++)
            {
                float t = i / (float)(m - 1);
                float bow = 4f * t * (1f - t);
                float wob = (Mathf.PerlinNoise(t * 3f + l.seed, time * s.frizzSpeed) - 0.5f) * 2f;
                linkPts[i] = Vector3.Lerp(a, b, t)
                             + Vector3.down * (s.linkSag * dist * bow)
                             + side * (wob * s.frizzAmplitude * 0.5f * bow);
            }

            AppendRibbon(linkPts, linkWidths, l.width * widthScale, l.alpha * alphaScale * fade, cameraPos,
                         verts, sides, colors, uvs, halfWidths, tris);
        }
    }

    // 主幹模式：每根手指一條主幹線（兩個匯聚點之間），兩端各一把細絲從指尖匯聚到匯聚點
    void AppendTrunks(Vector3[] startTips, Vector3[] endTips, Vector3 T, Vector3 N1, Vector3 N2, int n, float reveal,
                      float widthScale, float alphaScale, Vector3 cameraPos, float t,
                      List<Vector3> verts, List<Vector3> sides, List<Color> colors, List<Vector2> uvs, List<Vector2> halfWidths,
                      List<int> tris)
    {
        int tp = Mathf.Max(4, s.trunkPoints);
        if (trunkPts.Length != tp) { trunkPts = new Vector3[tp]; trunkWidths = new float[tp]; }
        int fp = Mathf.Max(4, s.fanPoints);
        if (fanPts.Length != fp) { fanPts = new Vector3[fp]; fanWidths = new float[fp]; }

        // 匯聚點在主幹中心線上的位置（u）
        var uStart = new float[5];
        var uEnd = new float[5];
        for (int k = 0; k < 5; k++)
        {
            float lenK = Mathf.Max(Vector3.Distance(startTips[k], endTips[k]), 1e-3f);
            float g = Mathf.Min(s.gatherLength / lenK, 0.45f);
            uStart[k] = g;
            uEnd[k] = 1f - g;
        }

        // 主幹線：從起點匯聚點到終點匯聚點（吐絲時只畫到 reveal）
        for (int k = 0; k < 5; k++)
        {
            float u0 = uStart[k];
            float u1 = Mathf.Min(uEnd[k], reveal);
            if (u1 <= u0 + 1e-3f) continue;
            for (int i = 0; i < tp; i++)
            {
                float u = Mathf.Lerp(u0, u1, i / (float)(tp - 1));
                Vector3 q = SampleFiber(trunkCenter[k], n, u / reveal);
                float a = u * 60f + k * 7.3f;
                q += N1 * (Mathf.Sin(a + t) * 0.6f + Mathf.Sin(a * 2.3f - t) * 0.4f) * s.crimpAmplitude * 0.5f
                   + N2 * (Mathf.Sin(a * 1.4f - t * 0.8f) * 0.6f + Mathf.Sin(a * 2.9f + t) * 0.4f) * s.crimpAmplitude * 0.5f;
                trunkPts[i] = q;
                float wn = Mathf.Sin(u * s.widthVariationFrequency * 2.5f + k * 3.1f) * 0.5f + 0.5f;
                trunkWidths[i] = Mathf.Lerp(1f - s.widthVariation * 0.5f, 1f + s.widthVariation * 0.3f, wn);
            }
            AppendRibbon(trunkPts, trunkWidths, s.trunkWidth * widthScale, s.alphaMax * alphaScale, cameraPos,
                         verts, sides, colors, uvs, halfWidths, tris);
        }

        // 兩端的細絲：指尖（散開）→ 匯聚點；終點那端要等絲吐到才出現
        foreach (var f in fans)
        {
            int k = f.finger;
            float uc = f.atEnd ? uEnd[k] : uStart[k];
            if (f.atEnd && reveal < uc) continue;
            float grow = f.atEnd ? Mathf.InverseLerp(uc, 1f, reveal) : Mathf.Clamp01(reveal / Mathf.Max(uc, 1e-3f));
            if (grow <= 0.001f) continue;
            Vector3 tip = (f.atEnd ? endTips[k] : startTips[k]) + f.jitter * s.tipSpread;
            Vector3 conv = SampleFiber(trunkCenter[k], n, uc / reveal);
            Vector3 bowDir = N1 * Mathf.Cos(f.bowAngle) + N2 * Mathf.Sin(f.bowAngle);
            for (int i = 0; i < fp; i++)
            {
                // 從指尖往匯聚點畫；吐絲中只長到 grow
                float w = i / (float)(fp - 1) * grow;
                Vector3 q = Vector3.Lerp(tip, conv, w);
                float env = Mathf.Sin(Mathf.PI * w);
                float a = w * 25f + f.seed;
                q += bowDir * (f.bowAmount * env)
                   + (N1 * Mathf.Sin(a + t * 1.3f) + N2 * Mathf.Sin(a * 1.7f - t)) * (s.crimpAmplitude * env);
                fanPts[i] = q;
                fanWidths[i] = Mathf.Lerp(1f, 0.7f, w);
            }
            AppendRibbon(fanPts, fanWidths, f.width * widthScale, f.alpha * alphaScale, cameraPos,
                         verts, sides, colors, uvs, halfWidths, tris);
        }
    }

    // 主幹之間的網狀細絲：兩條主幹的中心線上各取一點，拉一條微微下垂、帶點捲曲的細絲
    void AppendWeb(int n, float reveal, float widthScale, float alphaScale, Vector3 cameraPos, float time,
                   List<Vector3> verts, List<Vector3> sides, List<Color> colors, List<Vector2> uvs, List<Vector2> halfWidths,
                   List<int> tris)
    {
        int m = Mathf.Max(3, s.linkSegments);
        if (linkPts.Length != m)
        {
            linkPts = new Vector3[m];
            linkWidths = new float[m];
            for (int i = 0; i < m; i++) linkWidths[i] = 1f;
        }

        foreach (var w in webs)
        {
            if (w.ua > reveal || w.ub > reveal) continue;
            Vector3 a = SampleFiber(trunkCenter[w.a], n, w.ua / reveal);
            Vector3 b = SampleFiber(trunkCenter[w.b], n, w.ub / reveal);
            Vector3 d = b - a;
            float dist = d.magnitude;
            if (dist < 1e-4f || dist > s.webMaxLength) continue;
            float fade = 1f - Mathf.InverseLerp(s.webMaxLength * 0.7f, s.webMaxLength, dist);
            Vector3 side = Vector3.Cross(d / dist, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(d / dist, Vector3.right);
            side.Normalize();
            for (int i = 0; i < m; i++)
            {
                float t = i / (float)(m - 1);
                float bow = 4f * t * (1f - t);
                float wob = Mathf.Sin(t * 9f + w.seed + time * s.frizzSpeed) * 0.6f + Mathf.Sin(t * 17f + w.seed * 1.7f) * 0.4f;
                linkPts[i] = Vector3.Lerp(a, b, t)
                             + Vector3.down * (s.webSag * dist * bow)
                             + side * (wob * s.crimpAmplitude * bow);
            }
            AppendRibbon(linkPts, linkWidths, w.width * widthScale, w.alpha * alphaScale * fade, cameraPos,
                         verts, sides, colors, uvs, halfWidths, tris);
        }
    }

    static Vector3 SampleFiber(Vector3[] p, int n, float u)
    {
        float x = Mathf.Clamp01(u) * (n - 1);
        int i = Mathf.Min((int)x, n - 2);
        return Vector3.Lerp(p[i], p[i + 1], x - i);
    }

    // 每個點放兩個頂點在中心線上，邊方向放法線、半寬放 uv2，實際寬度在 shader 裡展開
    // （shader 會保證至少 minPixelWidth 個像素，被加寬時自動調淡）
    void AppendRibbon(Vector3[] p, float width, float alpha, Vector3 cam, List<Vector3> verts, List<Vector3> sides,
                      List<Color> colors, List<Vector2> uvs, List<Vector2> halfWidths, List<int> tris)
    {
        AppendRibbon(p, widths, width, alpha, cam, verts, sides, colors, uvs, halfWidths, tris);
    }

    void AppendRibbon(Vector3[] p, float[] widthScale, float width, float alpha, Vector3 cam, List<Vector3> verts, List<Vector3> sides,
                      List<Color> colors, List<Vector2> uvs, List<Vector2> halfWidths, List<int> tris)
    {
        int n = p.Length;
        int baseIndex = verts.Count;
        var c = new Color(s.color.r, s.color.g, s.color.b, s.color.a * alpha);
        for (int i = 0; i < n; i++)
        {
            Vector3 tangent = p[Mathf.Min(i + 1, n - 1)] - p[Mathf.Max(i - 1, 0)];
            Vector3 side = Vector3.Cross(tangent, cam - p[i]);
            float m = side.magnitude;
            side = m > 1e-8f ? side / m : Vector3.zero;
            verts.Add(p[i]);
            verts.Add(p[i]);
            sides.Add(-side);
            sides.Add(side);
            float hw = width * 0.5f * (i < widthScale.Length ? widthScale[i] : 1f);
            halfWidths.Add(new Vector2(hw, 0f));
            halfWidths.Add(new Vector2(hw, 0f));
            // 兩端漸細淡出，不要一刀切
            float u = i / (float)(n - 1);
            float endFade = Smooth01(u / 0.04f) * Smooth01((1f - u) / 0.04f);
            var cc = new Color(c.r, c.g, c.b, c.a * Mathf.Lerp(0.35f, 1f, endFade));
            colors.Add(cc);
            colors.Add(cc);
            uvs.Add(new Vector2(u, 0f));
            uvs.Add(new Vector2(u, 1f));
            if (i < n - 1)
            {
                int a = baseIndex + i * 2;
                tris.Add(a); tris.Add(a + 2); tris.Add(a + 1);
                tris.Add(a + 1); tris.Add(a + 2); tris.Add(a + 3);
            }
        }
    }

    static Vector3 Average(Vector3[] v)
    {
        Vector3 sum = Vector3.zero;
        for (int i = 0; i < v.Length; i++) sum += v[i];
        return sum / v.Length;
    }

    static float Smooth01(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }
}
