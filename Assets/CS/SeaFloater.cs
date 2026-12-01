using UnityEngine;

// 讓物件跟著 SeaWave 海面(Custom/SeaWaveShader_Patched 或 Custom/SeaWaveGrid)載浮載沉。
// 波浪公式必須與 Shader 頂點階段完全相同。
public class SeaFloater : MonoBehaviour
{
    [Header("海面(留空會自動尋找使用 SeaWave Shader 的 Renderer)")]
    public Renderer seaRenderer;

    [Header("漂浮")]
    public float heightOffset = 0f;     // 相對波面的高度,浮在水面上方就加正值
    public bool tilt = true;            // 是否跟著波面傾斜
    [Range(0f, 1f)] public float tiltAmount = 1f;
    public float followSpeed = 10f;     // 跟隨平滑度

    Material mat;
    Transform sea;
    Quaternion baseLocalRotation;

    static readonly int pFreq   = Shader.PropertyToID("_WaveFrequency");
    static readonly int pHeight = Shader.PropertyToID("_WaveHeight");
    static readonly int pLevel  = Shader.PropertyToID("_SeaLevel");
    static readonly int pGen    = Shader.PropertyToID("_GeneralWaveSpeed");
    static readonly int pA      = Shader.PropertyToID("_WaveSpeedA");
    static readonly int pB      = Shader.PropertyToID("_WaveSpeedB");

    float F, H, L, G, A, B;

    void Start()
    {
        baseLocalRotation = transform.localRotation;
        FindSea();
    }

    void FindSea()
    {
        if (seaRenderer == null)
        {
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                var m = r.sharedMaterial;
                if (m != null && m.shader != null && m.shader.name.Contains("SeaWave"))
                {
                    seaRenderer = r;
                    break;
                }
            }
        }
        if (seaRenderer != null)
        {
            sea = seaRenderer.transform;
            mat = seaRenderer.sharedMaterial;
        }
    }

    // 與 Shader 完全相同的公式(x, z 為海面的本地座標)。NTT 改:改用共用的 SeaWaveMath(5 道多方向波)
    float WaveY(float x, float z, float t)
    {
        return SeaWaveMath.Height(x, z, t, F, H, A, B) + L;
    }

    void LateUpdate()
    {
        if (mat == null || sea == null) { FindSea(); if (mat == null) return; }

        F = mat.GetFloat(pFreq);
        H = mat.GetFloat(pHeight);
        L = mat.GetFloat(pLevel);
        G = mat.GetFloat(pGen);
        A = mat.GetFloat(pA);
        B = mat.GetFloat(pB);

        float t = Time.timeSinceLevelLoad * G;   // 對應 Shader 的 Time × GeneralWaveSpeed
        float k = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);

        Vector3 local = sea.InverseTransformPoint(transform.position);
        float y = WaveY(local.x, local.z, t);
        Vector3 targetPos = sea.TransformPoint(new Vector3(local.x, y, local.z)) + Vector3.up * heightOffset;
        transform.position = Vector3.Lerp(transform.position, targetPos, k);

        if (tilt)
        {
            const float e = 0.1f;
            float dx = WaveY(local.x + e, local.z, t) - WaveY(local.x - e, local.z, t);
            float dz = WaveY(local.x, local.z + e, t) - WaveY(local.x, local.z - e, t);
            Vector3 nWorld = sea.TransformDirection(new Vector3(-dx, 2f * e, -dz)).normalized;

            // 在原本的朝向上疊加波面的傾斜,不會破壞模型原本的旋轉
            Quaternion baseWorld = transform.parent != null
                ? transform.parent.rotation * baseLocalRotation
                : baseLocalRotation;
            Quaternion slope = Quaternion.Slerp(Quaternion.identity,
                                                Quaternion.FromToRotation(Vector3.up, nWorld), tiltAmount);
            transform.rotation = Quaternion.Slerp(transform.rotation, slope * baseWorld, k);
        }
    }
}
