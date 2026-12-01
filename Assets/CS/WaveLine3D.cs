using UnityEngine;

[RequireComponent(typeof(LineRenderer))]
public class WaveLine3D : MonoBehaviour
{
    [Header("波形設定")]
    public int pointCount = 40;      // 這條線由幾個點組成,越多越平滑
    public float length = 0.4f;      // 線在 X 方向的總長度
    public float frequency = 5f;     // 彎曲的密集程度
    public float phaseOffset = 0f;   // 讓每條線波峰位置錯開
    public float speed = 1.5f;       // 波形流動速度
    public float depthWobble = 0.4f; // 控制 Z 方向抖動的比例,這是立體感的關鍵

     [HideInInspector]
    //public float amplitude = 0f; // 這個由手部距離控制器在外部即時寫入//

    public float amplitude = 0f;

    LineRenderer lr;
    Vector3[] points;

    void Awake()
    {
        lr = GetComponent<LineRenderer>();
        lr.positionCount = pointCount;
        points = new Vector3[pointCount];
    }

    void Update()
    {
        // 保護:如果 pointCount 被改過,重新配置陣列大小
        if (points == null || points.Length != pointCount)
        {
            points = new Vector3[pointCount];
            lr.positionCount = pointCount;
        }

        float t = Time.time * speed;
        for (int i = 0; i < pointCount; i++)
        {
            float x = ((float)i / (pointCount - 1) - 0.5f) * length;
            float phase = x * frequency + phaseOffset + t;

            float y = Mathf.Sin(phase) * amplitude;
            float z = Mathf.Sin(phase * 0.6f + 2f) * amplitude * depthWobble;

            points[i] = new Vector3(x, y, z);
        }
        lr.SetPositions(points);
    }
}