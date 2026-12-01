using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 雙手指尖之間的絲線(拇指到小指各一條)。
/// - 距離改變 → 絲線鬆垂/拉直
/// - 開合度 → 波動幅度與速度(合掌平靜、開掌強烈波動)
/// - 雙手同時靠近 ModulatableObject → 每條線分成兩條,10 條分別連到物件
/// </summary>
public class HandThreads : MonoBehaviour
{
    [Header("來源")]
    public HandJoints joints;
    public HandOpenness openness;

    [Header("外觀")]
    public Material threadMaterial;
    [Tooltip("絲線粗細(公尺)")]
    public float thickness = 0.004f;
    [Tooltip("沿線的粗細變化(0=起點, 1=終點)")]
    public AnimationCurve widthProfile = new AnimationCurve(
        new Keyframe(0f, 0.45f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.45f));
    [Range(8, 96)] public int segments = 40;
    public bool useThumb = true;

    [Header("鬆垂與長度")]
    [Tooltip("絲線的自然長度。雙手距離小於此值時,絲線會下垂")]
    public float restLength = 0.7f;
    [Range(0f, 1f)] public float sagScale = 0.35f;
    public float maxSag = 0.25f;

    [Header("波動(依開合度)")]
    public float maxAmplitude = 0.10f;
    public AnimationCurve amplitudeByOpen = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    public float waveCount = 3f;
    public Vector2 waveSpeedRange = new Vector2(0.6f, 5f);
    [Range(0f, 1f)] public float noiseAmount = 0.5f;
    public float noiseFrequency = 2f;

    [Header("出現/消失(吐絲)")]
    public bool showThreads = true;
    public float revealDuration = 1.2f;

    [Header("吸附")]
    [Tooltip("雙手掌心都在此距離內才吸附(物件上的 attachDistance > 0 時以物件為準)")]
    public float attachDistance = 0.5f;
    [Tooltip("離開距離 = 吸附距離 × 此倍率,避免邊界閃爍")]
    public float releaseMultiplier = 1.2f;
    public float attachDuration = 0.6f;
    public float fingerStagger = 0.05f;

    [Header("外部控制(NTT HandThreadsBridge 設定)")]
    [Tooltip("勾選後不自己找最近的物件,改吸附到 externalTarget(null = 不吸附)")]
    public bool useExternalTarget = false;
    public ModulatableObject externalTarget;
    [Tooltip("整體粗細倍率 0~1(溶解消失用)")]
    [Range(0f, 1f)] public float fade = 1f;

    [Header("蜘蛛絲模式(NTT 加,使用者指示:很多細絲聚成一束,兩端在手指散開)")]
    [Tooltip("勾選後改畫絲束(SilkBundle),原本的五條線不畫")]
    public bool silk = true;
    public Material silkMaterial;
    public SilkSettings silkSettings = new SilkSettings();

    /// <summary>
    /// 絲與光點朝向的相機（null = Camera.main，也就是頭盔相機）。開發用：從別的角度截圖時設成截圖相機，
    /// 不然看到的是朝向頭盔攤開的細條側邊。
    /// </summary>
    public static Camera ViewOverride;

    public ModulatableObject CurrentObject => current;

    LineRenderer[] lines = new LineRenderer[10];
    Vector3[] pts;
    readonly float[] blend = new float[5];
    ModulatableObject current;
    float attachStartTime;
    float reveal;
    float phase;

    // 蜘蛛絲:A = 左手 → 右手(吸附時 → 物件),B = 右手 → 物件(吸附時才有)
    SilkBundle silkA, silkB;
    Mesh silkMesh;
    MeshRenderer silkRenderer;
    readonly Vector3[] tipsL = new Vector3[5], tipsR = new Vector3[5], endsA = new Vector3[5], anchors = new Vector3[5];
    readonly System.Collections.Generic.List<Vector3> silkVerts = new System.Collections.Generic.List<Vector3>();
    readonly System.Collections.Generic.List<Vector3> silkSides = new System.Collections.Generic.List<Vector3>();
    readonly System.Collections.Generic.List<Vector2> silkHalfWidths = new System.Collections.Generic.List<Vector2>();
    readonly System.Collections.Generic.List<Color> silkColors = new System.Collections.Generic.List<Color>();
    readonly System.Collections.Generic.List<Vector2> silkUvs = new System.Collections.Generic.List<Vector2>();
    readonly System.Collections.Generic.List<int> silkTris = new System.Collections.Generic.List<int>();

    // 每束絲這一幀的中心線（給 SilkMotes 粒子沿著流動）；0 = 束 A，1 = 束 B
    const int CoreSamples = 24;
    readonly Vector3[][] silkCore = { new Vector3[CoreSamples], new Vector3[CoreSamples] };
    readonly bool[] silkCoreValid = new bool[2];
    readonly float[] silkCoreLength = new float[2];

    /// <summary>這一幀第 bundle 束（0 = 左手 → 右手／物件，1 = 右手 → 物件）有沒有畫出來。</summary>
    public bool SilkBundleVisible(int bundle) => bundle >= 0 && bundle < 2 && silkCoreValid[bundle];

    /// <summary>第 bundle 束的長度（公尺）。</summary>
    public float SilkBundleLength(int bundle) => SilkBundleVisible(bundle) ? silkCoreLength[bundle] : 0f;

    /// <summary>吐絲進度 0–1（絲目前長到哪裡）。</summary>
    public float SilkReveal => reveal;

    /// <summary>第 bundle 束中心線上 u（0 = 起點手，1 = 終點）的位置；這束沒畫出來時回傳 false。</summary>
    public bool TrySampleSilkCore(int bundle, float u, out Vector3 position)
    {
        position = Vector3.zero;
        if (!SilkBundleVisible(bundle)) return false;
        float x = Mathf.Clamp01(u) * (CoreSamples - 1);
        int i = Mathf.Min((int)x, CoreSamples - 2);
        position = Vector3.Lerp(silkCore[bundle][i], silkCore[bundle][i + 1], x - i);
        return true;
    }

    void Awake()
    {
        Build();
        RebuildSilk();
    }

    /// <summary>重新產生絲束(改了 silkSettings 之後呼叫)。</summary>
    public void RebuildSilk()
    {
        if (silkRenderer == null)
        {
            var go = new GameObject("Silk");
            go.transform.SetParent(transform, false);
            silkMesh = new Mesh { name = "SilkThreads" };
            silkMesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = silkMesh;
            silkRenderer = go.AddComponent<MeshRenderer>();
            silkRenderer.shadowCastingMode = ShadowCastingMode.Off;
            silkRenderer.receiveShadows = false;
            silkRenderer.lightProbeUsage = LightProbeUsage.Off;
            silkRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            silkRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }
        silkRenderer.sharedMaterial = silkMaterial;
        silkA = new SilkBundle(silkSettings, 1234);
        silkB = new SilkBundle(silkSettings, 5678);
    }

    [ContextMenu("Rebuild Lines")]
    public void Build()
    {
        for (int i = 0; i < lines.Length; i++)
            if (lines[i] != null) Destroy(lines[i].gameObject);

        pts = new Vector3[segments];
        for (int i = 0; i < lines.Length; i++)
        {
            var go = new GameObject("Thread_" + i);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = false;
            lr.positionCount = segments;
            lr.numCapVertices = 4;
            lr.alignment = LineAlignment.View;
            lr.textureMode = LineTextureMode.Stretch;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.lightProbeUsage = LightProbeUsage.Off;
            lr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            lr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            lr.generateLightingData = false;
            lr.widthCurve = widthProfile;
            lr.widthMultiplier = thickness;
            lr.sharedMaterial = threadMaterial;
            lr.enabled = false;
            lines[i] = lr;
        }
    }

    void LateUpdate()
    {
        if (joints == null) joints = HandJoints.Instance;
        if (openness == null) openness = HandOpenness.Instance;
        if (joints == null) return;

        float dt = Time.deltaTime;
        UpdateAttachment(dt);

        float targetReveal = (showThreads && joints.BothTracked) ? 1f : 0f;
        reveal = Mathf.MoveTowards(reveal, targetReveal, dt / Mathf.Max(0.01f, revealDuration));

        float open = openness != null ? openness.Value : 0f;
        float amp = maxAmplitude * Mathf.Clamp01(amplitudeByOpen.Evaluate(open));
        phase += Mathf.Lerp(waveSpeedRange.x, waveSpeedRange.y, open) * dt;

        if (silk && silkMaterial != null)
        {
            for (int i = 0; i < lines.Length; i++) lines[i].enabled = false;
            DrawSilk(amp);
            return;
        }
        if (silkRenderer != null) silkRenderer.enabled = false;

        for (int f = 0; f < 5; f++)
        {
            var a = lines[f];
            var b = lines[5 + f];
            if (!useThumb && f == 0) { a.enabled = false; b.enabled = false; continue; }

            Vector3 tipL = joints.Tip(HandJoints.Left, f);
            Vector3 tipR = joints.Tip(HandJoints.Right, f);
            float e = Ease(blend[f]);

            Vector3 anchor = current != null ? current.GetAnchor(f) : tipR;
            Vector3 endA = current != null ? Vector3.Lerp(tipR, anchor, e) : tipR;

            // 線 A:左手指 → (右手指 → 物件落點)
            DrawThread(a, f, tipL, endA, 1f, amp);
            // 線 B:右手指 → 物件落點(吸附時才長出來)
            DrawThread(b, f + 5, tipR, anchor, current != null ? e : 0f, amp);
        }
    }

    void DrawSilk(float amp)
    {
        float eSum = 0f;
        for (int f = 0; f < 5; f++)
        {
            tipsL[f] = joints.Tip(HandJoints.Left, f);
            tipsR[f] = joints.Tip(HandJoints.Right, f);
            float e = Ease(blend[f]);
            anchors[f] = current != null ? current.GetAnchor(f) : tipsR[f];
            endsA[f] = current != null ? Vector3.Lerp(tipsR[f], anchors[f], e) : tipsR[f];
            eSum += e;
        }
        float eAvg = current != null ? eSum / 5f : 0f;

        silkCoreValid[0] = silkCoreValid[1] = false;
        silkVerts.Clear(); silkSides.Clear(); silkColors.Clear(); silkUvs.Clear(); silkHalfWidths.Clear(); silkTris.Clear();
        // 絲的網格直接用世界座標，所在物件必須在原點、不旋轉
        silkRenderer.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        if (silkMaterial.HasProperty("_MinPixelWidth")) silkMaterial.SetFloat("_MinPixelWidth", silkSettings.minPixelWidth);
        var cam = ViewOverride != null ? ViewOverride : Camera.main;
        Vector3 camPos = cam != null ? cam.transform.position : Vector3.zero;
        float time = Time.time;

        // 絲束 A:左手 → 右手(或物件);B:右手 → 物件
        AppendSilk(silkA, 0, tipsL, endsA, 0, amp, 1f, fade, camPos, time);
        if (eAvg > 0.001f) AppendSilk(silkB, 1, tipsR, anchors, 5, amp, eAvg, fade * eAvg, camPos, time);

        silkMesh.Clear();
        silkMesh.SetVertices(silkVerts);
        silkMesh.SetNormals(silkSides);
        silkMesh.SetColors(silkColors);
        silkMesh.SetUVs(0, silkUvs);
        silkMesh.SetUVs(1, silkHalfWidths);
        silkMesh.SetTriangles(silkTris, 0, false);
        silkMesh.RecalculateBounds();
        silkRenderer.enabled = silkVerts.Count > 0;
    }

    void AppendSilk(SilkBundle bundle, int index, Vector3[] from, Vector3[] to, int seed, float amp, float widthScale, float alphaScale,
                    Vector3 camPos, float time)
    {
        Vector3 cS = (from[0] + from[1] + from[2] + from[3] + from[4]) / 5f;
        Vector3 cE = (to[0] + to[1] + to[2] + to[3] + to[4]) / 5f;
        Vector3 d = cE - cS;
        float dist = d.magnitude;
        if (dist < 1e-4f) return;
        Vector3 T = d / dist;
        Vector3 N1 = Vector3.Cross(T, Vector3.up);
        if (N1.sqrMagnitude < 1e-4f) N1 = Vector3.Cross(T, Vector3.right);
        N1.Normalize();
        Vector3 N2 = Vector3.Cross(T, N1);
        float sag = Mathf.Min(maxSag, Mathf.Sqrt(Mathf.Max(0f, restLength * restLength - dist * dist)) * sagScale);

        // 絲束中心線的下垂與波動(跟原本單條線同一套,整束一起擺)
        System.Func<float, Vector3> coreOffset = u =>
        {
            Vector3 off = Vector3.down * (sag * 4f * u * (1f - u));
            float env = Mathf.Sin(Mathf.PI * u);
            float w1 = Mathf.Sin(2f * Mathf.PI * (waveCount * u - phase) + seed);
            float w2 = Mathf.Sin(2f * Mathf.PI * (waveCount * 0.7f * u - phase * 1.3f) + seed * 1.9f + 1.3f);
            float n1 = (Mathf.PerlinNoise(u * noiseFrequency + seed * 7.1f, time * 0.6f) - 0.5f) * 2f;
            float n2 = (Mathf.PerlinNoise(u * noiseFrequency + seed * 3.3f + 50f, time * 0.6f + 17f) - 0.5f) * 2f;
            return off + (N1 * Mathf.Lerp(w1, n1, noiseAmount) + N2 * Mathf.Lerp(w2, n2, noiseAmount)) * (amp * env);
        };
        bundle.Append(from, to, coreOffset, reveal, widthScale, alphaScale, camPos, time,
                      silkVerts, silkSides, silkColors, silkUvs, silkHalfWidths, silkTris);

        if (reveal > 0.001f && alphaScale > 0.001f)
        {
            var core = silkCore[index];
            for (int k = 0; k < CoreSamples; k++)
            {
                float u = k / (float)(CoreSamples - 1);
                core[k] = cS + d * u + coreOffset(u);
            }
            silkCoreLength[index] = dist;
            silkCoreValid[index] = true;
        }
    }

    void DrawThread(LineRenderer lr, int seed, Vector3 start, Vector3 end, float widthScale, float amp)
    {
        Vector3 d = end - start;
        float dist = d.magnitude;
        widthScale *= fade;
        if (dist < 1e-4f || reveal <= 0.001f || widthScale <= 0.001f)
        {
            lr.enabled = false;
            return;
        }
        lr.enabled = true;

        Vector3 T = d / dist;
        Vector3 N1 = Vector3.Cross(T, Vector3.up);
        if (N1.sqrMagnitude < 1e-4f) N1 = Vector3.Cross(T, Vector3.right);
        N1.Normalize();
        Vector3 N2 = Vector3.Cross(T, N1);

        float sag = Mathf.Min(maxSag,
            Mathf.Sqrt(Mathf.Max(0f, restLength * restLength - dist * dist)) * sagScale);

        float s0 = seed * 0.9f;
        float time = Time.time;
        float inv = 1f / (segments - 1);

        for (int s = 0; s < segments; s++)
        {
            float u = s * inv * reveal;           // 吐絲:終點隨 reveal 從起點長出去
            Vector3 p = start + d * u;
            p += Vector3.down * (sag * 4f * u * (1f - u));

            float env = Mathf.Sin(Mathf.PI * u);  // 兩端固定在指尖
            float w1 = Mathf.Sin(2f * Mathf.PI * (waveCount * u - phase) + s0);
            float w2 = Mathf.Sin(2f * Mathf.PI * (waveCount * 0.7f * u - phase * 1.3f) + s0 * 1.9f + 1.3f);
            float n1 = (Mathf.PerlinNoise(u * noiseFrequency + seed * 7.1f, time * 0.6f) - 0.5f) * 2f;
            float n2 = (Mathf.PerlinNoise(u * noiseFrequency + seed * 3.3f + 50f, time * 0.6f + 17f) - 0.5f) * 2f;

            p += (N1 * Mathf.Lerp(w1, n1, noiseAmount) + N2 * Mathf.Lerp(w2, n2, noiseAmount)) * (amp * env);
            pts[s] = p;
        }

        lr.SetPositions(pts);
        lr.widthMultiplier = thickness * widthScale;
    }

    // ───────── 吸附邏輯 ─────────
    void UpdateAttachment(float dt)
    {
        ModulatableObject desired = null;
        if (useExternalTarget)
        {
            if (joints.BothTracked && externalTarget != null && externalTarget.isActiveAndEnabled) desired = externalTarget;
        }
        else if (joints.BothTracked)
        {
            float best = float.MaxValue;
            for (int i = 0; i < ModulatableObject.All.Count; i++)
            {
                var o = ModulatableObject.All[i];
                if (o == null || !o.isActiveAndEnabled) continue;
                float range = o.attachDistance > 0f ? o.attachDistance : attachDistance;
                if (o == current) range *= releaseMultiplier;

                Vector3 c = o.CenterPosition;
                float far = Mathf.Max(Vector3.Distance(joints.Palm(HandJoints.Left), c),
                                      Vector3.Distance(joints.Palm(HandJoints.Right), c));   // 雙手都要在範圍內
                if (far <= range && far < best) { best = far; desired = o; }
            }
        }

        bool allReleased = true;
        for (int f = 0; f < 5; f++) if (blend[f] > 0.001f) { allReleased = false; break; }

        if (current != desired && allReleased)
        {
            SetCurrent(desired);
        }

        bool attaching = current != null && current == desired;
        if (current != null) SetAttachedFlag(current, attaching);

        for (int f = 0; f < 5; f++)
        {
            bool go = attaching && (Time.time - attachStartTime >= f * fingerStagger);
            blend[f] = Mathf.MoveTowards(blend[f], go ? 1f : 0f, dt / Mathf.Max(0.01f, attachDuration));
        }
    }

    void SetCurrent(ModulatableObject o)
    {
        if (current != null) SetAttachedFlag(current, false);
        current = o;
        attachStartTime = Time.time;
    }

    static void SetAttachedFlag(ModulatableObject o, bool attached)
    {
        if (o.IsAttached == attached) return;
        o.IsAttached = attached;
        if (attached) o.OnAttached?.Invoke(); else o.OnDetached?.Invoke();
    }

    static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
}
