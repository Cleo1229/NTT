using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 把「碰到海面的物件」資訊送給 Custom/SeaLitGlow shader,讓海面在物件周圍出現藍眼淚光暈。
/// 浪的公式與 SeaFloater / shader 相同。放在任何物件上,指定 Sea Renderer 與要發光的物件即可。
/// </summary>
[DefaultExecutionOrder(100)]
[ExecuteAlways]
public class SeaGlowController : MonoBehaviour
{
    public const int MaxSources = 32;

    [Header("海面")]
    [Tooltip("使用 Custom/SeaLitGlow 的海面 Renderer。留空會自動尋找。")]
    public Renderer seaRenderer;

    [Header("會讓海面發光的物件")]
    public List<Renderer> sources = new List<Renderer>();
    [Tooltip("自動收集這些 Layer 的所有 Renderer(海面自己除外)。0 = 不自動收集。")]
    public LayerMask autoCollectLayers = 0;
    [Tooltip("自動收集的重新掃描間隔(秒)")]
    public float rescanInterval = 1f;

    [Header("判定「碰到」")]
    [Tooltip("物件底部離海面多高以內仍算碰到(讓浮在浪上的物件也會發光)")]
    public float touchMargin = 0.4f;
    [Tooltip("物件完全沉入海面下多深之後光暈淡出")]
    public float submergeFade = 1.0f;
    [Tooltip("接近判定的緩衝距離(越大光暈漸強越柔和)")]
    public float touchSoftness = 0.3f;

    [Header("強度 / 範圍")]
    public float radiusScale = 1f;
    public float minRadius = 0.1f;
    public float maxRadius = 3f;
    [Range(0f, 1f)] public float baseStrength = 0.7f;
    [Tooltip("物件移動越快,光暈越強(像擾動海水一樣)")]
    public float moveBoost = 0.6f;
    [Tooltip("光暈強弱變化的平滑速度")]
    public float smooth = 4f;

    readonly List<Renderer> auto = new List<Renderer>();
    readonly Dictionary<Renderer, State> states = new Dictionary<Renderer, State>();
    readonly Vector4[] data = new Vector4[MaxSources];
    float nextScan;

    struct State { public float strength; public Vector3 lastPos; public bool hasLast; }

    static readonly int IdA = Shader.PropertyToID("_SeaGlowA");
    static readonly int IdCount = Shader.PropertyToID("_SeaGlowCount");

    void OnDisable() { Shader.SetGlobalFloat(IdCount, 0f); }

    void LateUpdate()
    {
        if (seaRenderer == null) seaRenderer = FindSea();
        if (seaRenderer == null) { Shader.SetGlobalFloat(IdCount, 0f); return; }
        var mat = seaRenderer.sharedMaterial;
        if (mat == null || !mat.HasProperty("_WaveHeight")) { Shader.SetGlobalFloat(IdCount, 0f); return; }

        if (autoCollectLayers.value != 0 && Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + Mathf.Max(0.1f, rescanInterval);
            auto.Clear();
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r != seaRenderer && r.enabled && r.gameObject.activeInHierarchy &&
                    ((1 << r.gameObject.layer) & autoCollectLayers.value) != 0 &&
                    !(r is TrailRenderer) && !(r is LineRenderer))
                    auto.Add(r);
        }

        float G = mat.GetFloat("_GeneralWaveSpeed"), A = mat.GetFloat("_WaveSpeedA"), B = mat.GetFloat("_WaveSpeedB");
        float H = mat.GetFloat("_WaveHeight"), F = mat.GetFloat("_WaveFrequency"), L = mat.GetFloat("_SeaLevel");
        float t = (Application.isPlaying ? Time.timeSinceLevelLoad : (float)UnityEditor_Time()) * G;
        Transform sea = seaRenderer.transform;
        float dt = Application.isPlaying ? Time.deltaTime : 0.016f;
        float k = 1f - Mathf.Exp(-smooth * dt);

        int n = 0;
        n = Collect(sources, n, sea, t, A, B, H, F, L, dt, k);
        n = Collect(auto, n, sea, t, A, B, H, F, L, dt, k);

        for (int i = n; i < MaxSources; i++) data[i] = Vector4.zero;
        Shader.SetGlobalVectorArray(IdA, data);
        Shader.SetGlobalFloat(IdCount, n);
    }

    static double UnityEditor_Time()
    {
#if UNITY_EDITOR
        return UnityEditor.EditorApplication.timeSinceStartup;
#else
        return 0;
#endif
    }

    int Collect(List<Renderer> list, int n, Transform sea, float t, float A, float B, float H, float F, float L, float dt, float k)
    {
        for (int i = 0; i < list.Count && n < MaxSources; i++)
        {
            var r = list[i];
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;

            Bounds b = r.bounds;
            Vector3 c = b.center;
            Vector3 local = sea.InverseTransformPoint(c);
            float y = SeaWaveMath.Height(local.x, local.z, t, F, H, A, B) + L;   // NTT 改:共用公式
            float waterY = sea.TransformPoint(new Vector3(local.x, y, local.z)).y;

            // 底部低於 (水面 + touchMargin) 才算碰到,逐漸增強
            float touch = Mathf.Clamp01((waterY + touchMargin - b.min.y) / Mathf.Max(0.001f, touchSoftness));
            // 整個沉入水下太深就淡出
            float sunk = Mathf.Clamp01(1f - (waterY - b.max.y) / Mathf.Max(0.001f, submergeFade));
            float target = touch * sunk;

            State st;
            states.TryGetValue(r, out st);
            float speed = 0f;
            if (st.hasLast && dt > 0f) speed = (c - st.lastPos).magnitude / dt;
            st.lastPos = c; st.hasLast = true;
            float want = target * Mathf.Clamp01(baseStrength + moveBoost * Mathf.Min(speed, 3f) * 0.33f);
            st.strength = Mathf.Lerp(st.strength, want, k);
            states[r] = st;

            if (st.strength < 0.003f) continue;

            float radius = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z) * radiusScale, minRadius, maxRadius);
            data[n++] = new Vector4(c.x, c.z, radius, st.strength);
        }
        return n;
    }

    Renderer FindSea()
    {
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            var m = r.sharedMaterial;
            if (m != null && m.shader != null && m.shader.name == "Custom/SeaLitGlow") return r;
        }
        return null;
    }
}
