using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>沿著絲流動的光點參數（NTT 加，hand_threads_bridge_config.json 的 moteSettings）。</summary>
[Serializable]
public class SilkMoteSettings
{
    [Tooltip("樣子：dots = 光點、paper = 文字碎紙片（白底黑字，取自繭的文字貼圖）、ink = 只有墨字（去掉白底）")]
    public string style = "ink";
    [Tooltip("文字碎片（paper / ink）的大小（公尺），每顆在範圍內隨機；字要夠大才認得出來")]
    public float textSizeMin = 0.007f;
    public float textSizeMax = 0.014f;
    [Tooltip("文字碎片的數量上限與冒出速度 = 光點的幾倍（碎片比光點大，太多會糊成一條文字帶）")]
    [Range(0f, 1f)] public float textCountScale = 0.3f;
    [Tooltip("每顆碎片從文字貼圖取多大一塊（貼圖高度的比例），越小字越大、越少")]
    public float textUvSize = 0.09f;
    [Tooltip("碎片的隨機傾斜（度）與旋轉速度（度/秒）")]
    public float textTiltDegrees = 25f;
    public float textSpinDegreesPerSecond = 25f;

    [Tooltip("同時最多幾顆")]
    public int maxParticles = 240;
    [Tooltip("強度 1（手全開）時每秒冒出幾顆；強度 0 時不冒")]
    public float maxRatePerSecond = 110f;
    [Tooltip("同時存在的上限也跟著強度：強度 0 時只剩 maxParticles × 這個比例（讓數量變化看得出來）")]
    [Range(0f, 1f)] public float minCountFraction = 0.15f;
    [Tooltip("強度低於這個值就不冒新的（手快合起來＝快靜音時幾乎沒有）")]
    public float minIntensity = 0.04f;

    [Tooltip("沿著絲流動的速度（公尺/秒）：強度 0 → 1 對應 min → max")]
    public float speedMin = 0.06f;
    public float speedMax = 0.4f;

    [Tooltip("光點直徑（公尺），每顆在範圍內隨機")]
    public float sizeMin = 0.006f;
    public float sizeMax = 0.014f;
    [Tooltip("離絲束中心線多遠（公尺）")]
    public float spread = 0.012f;
    [Tooltip("每顆光點自己飄動的幅度（公尺）與速度")]
    public float wobble = 0.004f;
    public float wobbleSpeed = 1.6f;

    public Color color = new Color(1f, 1f, 1f, 1f);
    [Tooltip("透明度：強度 0 → 1 對應 min → max")]
    public float alphaMin = 0.35f;
    public float alphaMax = 1f;
    [Tooltip("出現、消失的淡入淡出時間（秒）")]
    public float fadeSeconds = 0.25f;
}

/// <summary>
/// 沿著 HandThreads 的絲束流動的細小光點（使用者指示：雙手在做開合判定的時候出現，數量跟著手的開合）。
/// 有沒有、多強由外部設定 <see cref="Active"/>、<see cref="Intensity"/>（NTT 的 HandThreadsBridge）：
/// 控制物件時從手流向物件；只有兩手之間一束時往兩個方向流。所有光點合成一個網格一次繪製。
/// </summary>
[DefaultExecutionOrder(200)]   // 在 HandThreads（算出這一幀的絲）之後
public class SilkMotes : MonoBehaviour
{
    public HandThreads threads;
    [Tooltip("光點（style = dots）")]
    public Material material;
    [Tooltip("文字碎片（style = paper / ink），貼圖 = 繭的文字貼圖")]
    public Material textMaterial;
    public SilkMoteSettings settings = new SilkMoteSettings();

    /// <summary>要不要冒新的光點（已經在飛的會飛完）。</summary>
    public bool Active { get; set; }

    /// <summary>強度 0–1（雙手控制的音量：手越開越多、越快、越亮）。</summary>
    public float Intensity { get; set; }

    /// <summary>目前有幾顆（除錯用）。</summary>
    public int Count => motes.Count;

    struct Mote
    {
        public int bundle;
        public float u, dir, speed, size, alpha, age, life, seed;
        public Vector2 offset;
        public Vector2 texUv;     // 文字碎片在貼圖上的左下角
        public float angle, spin; // 文字碎片的傾斜與旋轉
    }

    readonly List<Mote> motes = new List<Mote>();
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<Color> colors = new List<Color>();
    readonly List<Vector2> uvs = new List<Vector2>();
    readonly List<Vector2> texUvs = new List<Vector2>();
    readonly List<Vector2> seeds = new List<Vector2>();
    readonly List<int> tris = new List<int>();
    Mesh mesh;
    MeshRenderer meshRenderer;
    float emitCarry;
    System.Random rng = new System.Random(4321);

    float R() => (float)rng.NextDouble();

    void Awake()
    {
        var go = new GameObject("SilkMotes");
        go.transform.SetParent(transform, false);
        mesh = new Mesh { name = "SilkMotes" };
        mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        meshRenderer = go.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = material;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }

    void LateUpdate()
    {
        if (threads == null) threads = GetComponent<HandThreads>();
        var mat = TextStyle ? textMaterial : material;
        if (threads == null || mat == null) return;
        meshRenderer.sharedMaterial = mat;
        if (textMaterial != null && textMaterial.HasProperty("_Mode"))
            textMaterial.SetFloat("_Mode", settings.style == "ink" ? 1f : 0f);

        float dt = Time.deltaTime;
        float k = Mathf.Clamp01(Intensity);
        bool toObject = threads.SilkBundleVisible(1);   // 有束 B = 正在控制物件：兩束都往物件流
        Emit(dt, k, toObject);
        Simulate(dt, k);
        Draw(k);
    }

    bool TextStyle => settings.style == "paper" || settings.style == "ink";

    void Emit(float dt, float k, bool toObject)
    {
        if (!Active || k < settings.minIntensity || !threads.SilkBundleVisible(0))
        {
            emitCarry = 0f;
            return;
        }

        float countScale = TextStyle ? settings.textCountScale : 1f;
        emitCarry += settings.maxRatePerSecond * countScale * k * dt;
        float reveal = threads.SilkReveal;
        int cap = Mathf.RoundToInt(settings.maxParticles * countScale * Mathf.Lerp(settings.minCountFraction, 1f, k));
        while (emitCarry >= 1f && motes.Count < cap)
        {
            emitCarry -= 1f;
            int bundle = toObject && R() < 0.5f ? 1 : 0;
            float dir = toObject || R() < 0.5f ? 1f : -1f;
            float start = dir > 0f ? R() * 0.08f : reveal - R() * 0.08f;
            float r = Mathf.Sqrt(R()) * settings.spread;
            float a = R() * Mathf.PI * 2f;
            motes.Add(new Mote
            {
                bundle = bundle,
                u = start,
                dir = dir,
                speed = Mathf.Lerp(settings.speedMin, settings.speedMax, k) * Mathf.Lerp(0.6f, 1.3f, R()),
                size = TextStyle ? Mathf.Lerp(settings.textSizeMin, settings.textSizeMax, R())
                                 : Mathf.Lerp(settings.sizeMin, settings.sizeMax, R()),
                texUv = new Vector2(R(), R()),
                angle = (R() * 2f - 1f) * settings.textTiltDegrees,
                spin = (R() * 2f - 1f) * settings.textSpinDegreesPerSecond,
                alpha = Mathf.Lerp(0.5f, 1f, R()),
                life = 4f,
                seed = R() * 100f,
                offset = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r,
            });
        }
        if (motes.Count >= cap) emitCarry = 0f;
    }

    void Simulate(float dt, float k)
    {
        float reveal = threads.SilkReveal;
        for (int i = motes.Count - 1; i >= 0; i--)
        {
            var m = motes[i];
            float len = Mathf.Max(threads.SilkBundleLength(m.bundle), 0.05f);
            m.u += m.dir * m.speed * dt / len;
            m.age += dt;
            if (!threads.SilkBundleVisible(m.bundle) || m.u < 0f || m.u > reveal || m.age > m.life)
            {
                motes.RemoveAt(i);
                continue;
            }
            motes[i] = m;
        }
    }

    void Draw(float k)
    {
        verts.Clear(); colors.Clear(); uvs.Clear(); texUvs.Clear(); seeds.Clear(); tris.Clear();
        bool text = TextStyle;
        // 文字碎片在貼圖上取的範圍：高度 textUvSize，寬度依貼圖長寬比換算，字才不會被拉扁
        Vector2 uvSize = new Vector2(settings.textUvSize, settings.textUvSize);
        var tex = textMaterial != null && textMaterial.HasProperty("_MainTex") ? textMaterial.mainTexture : null;
        if (tex != null && tex.width > 0) uvSize.x = settings.textUvSize * tex.height / tex.width;
        var cam = HandThreads.ViewOverride != null ? HandThreads.ViewOverride : Camera.main;
        if (cam == null || motes.Count == 0)
        {
            mesh.Clear();
            meshRenderer.enabled = false;
            return;
        }

        // 網格用世界座標，所在物件必須在原點、不旋轉
        meshRenderer.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Vector3 right = cam.transform.right, up = cam.transform.up;
        float time = Time.time;
        float brightness = Mathf.Lerp(settings.alphaMin, settings.alphaMax, k);
        float fade = Mathf.Max(settings.fadeSeconds, 1e-3f);

        foreach (var m in motes)
        {
            if (!threads.TrySampleSilkCore(m.bundle, m.u, out var p)) continue;
            threads.TrySampleSilkCore(m.bundle, Mathf.Min(m.u + 0.02f, 1f), out var p2);
            threads.TrySampleSilkCore(m.bundle, Mathf.Max(m.u - 0.02f, 0f), out var p1);
            Vector3 t = p2 - p1;
            if (t.sqrMagnitude < 1e-10f) t = Vector3.right;
            t.Normalize();
            Vector3 n1 = Vector3.Cross(t, Vector3.up);
            if (n1.sqrMagnitude < 1e-4f) n1 = Vector3.Cross(t, Vector3.right);
            n1.Normalize();
            Vector3 n2 = Vector3.Cross(t, n1);

            float w = time * settings.wobbleSpeed + m.seed;
            Vector2 o = m.offset + new Vector2(Mathf.Sin(w * 1.3f), Mathf.Cos(w * 0.9f)) * settings.wobble;
            Vector3 c = p + n1 * o.x + n2 * o.y;

            // 淡入淡出：剛出生、快到終點都淡掉
            float edgeU = m.dir > 0f ? 1f - m.u : m.u;
            float a = m.alpha * brightness * Mathf.Clamp01(m.age / fade) * Mathf.Clamp01(edgeU / 0.08f);
            var col = new Color(settings.color.r, settings.color.g, settings.color.b, settings.color.a * a);

            float h = m.size * 0.5f;
            Vector3 r = right, u = up;
            if (text)
            {
                // 文字碎片：傾斜＋慢慢旋轉（繞視線方向）
                float ang = (m.angle + m.spin * m.age) * Mathf.Deg2Rad;
                float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                r = right * cs + up * sn;
                u = -right * sn + up * cs;
            }
            int b = verts.Count;
            verts.Add(c + (-r - u) * h);
            verts.Add(c + (r - u) * h);
            verts.Add(c + (r + u) * h);
            verts.Add(c + (-r + u) * h);
            colors.Add(col); colors.Add(col); colors.Add(col); colors.Add(col);
            uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
            Vector2 t0 = new Vector2(m.texUv.x * (1f - uvSize.x), m.texUv.y * (1f - uvSize.y));
            texUvs.Add(t0); texUvs.Add(t0 + new Vector2(uvSize.x, 0)); texUvs.Add(t0 + uvSize); texUvs.Add(t0 + new Vector2(0, uvSize.y));
            var sd = new Vector2(m.seed / 100f, 0f);
            seeds.Add(sd); seeds.Add(sd); seeds.Add(sd); seeds.Add(sd);
            tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
            tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
        }

        mesh.Clear();
        mesh.SetVertices(verts);
        mesh.SetColors(colors);
        mesh.SetUVs(0, uvs);
        mesh.SetUVs(1, texUvs);
        mesh.SetUVs(2, seeds);
        mesh.SetTriangles(tris, 0, false);
        mesh.RecalculateBounds();
        meshRenderer.enabled = verts.Count > 0;
    }
}
