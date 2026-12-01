using UnityEngine;

/// <summary>
/// 開合度 0~1:依「左右掌心距離」計算。0 = 合掌, 1 = 開掌。
/// 絲線的波動和聲音大小都讀這個數值,視覺與聲音自然同步。
/// </summary>
[DefaultExecutionOrder(-90)]
public class HandOpenness : MonoBehaviour
{
    public static HandOpenness Instance { get; private set; }

    public HandJoints joints;

    [Header("距離範圍(公尺)")]
    public float closedDistance = 0.10f;   // 小於等於此距離視為合掌
    public float openDistance = 0.70f;     // 大於等於此距離視為全開

    [Header("平滑")]
    public float smoothTime = 0.08f;
    public AnimationCurve response = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    [Header("唯讀(除錯用)")]
    [SerializeField] float palmDistance;
    [SerializeField] float value;

    float velocity;

    public float PalmDistance => palmDistance;
    /// <summary>0 = 合掌, 1 = 開掌</summary>
    public float Value => value;

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; }

    void Update()
    {
        if (joints == null) joints = HandJoints.Instance;
        if (joints == null || !joints.BothTracked) return;   // 追蹤中斷時維持上一個值

        palmDistance = Vector3.Distance(joints.Palm(HandJoints.Left), joints.Palm(HandJoints.Right));
        float raw = Mathf.InverseLerp(closedDistance, openDistance, palmDistance);
        raw = Mathf.Clamp01(response.Evaluate(raw));
        value = Mathf.SmoothDamp(value, raw, ref velocity, Mathf.Max(0.0001f, smoothTime));
    }
}
