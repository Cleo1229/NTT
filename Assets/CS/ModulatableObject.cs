using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 可被調變聲音的物件。雙手靠近到 attachDistance 內,絲線就會吸附到這個物件上。
/// </summary>
public class ModulatableObject : MonoBehaviour
{
    public static readonly List<ModulatableObject> All = new List<ModulatableObject>();

    [Header("吸附")]
    [Tooltip("<= 0 代表使用 HandThreads 上的全域距離")]
    public float attachDistance = 0f;
    [Tooltip("距離的量測中心,留空使用物件本身的位置")]
    public Transform center;

    [Header("絲線落點(最多 5 個,對應拇指到小指)")]
    [Tooltip("留空會自動在物件周圍分佈 5 個落點")]
    public Transform[] anchors;
    public float autoAnchorRadius = 0.15f;

    [Header("聲音(選用)")]
    [Tooltip("勾選後,吸附時音量會跟開合度連動")]
    public bool driveAudioVolume = true;
    public AudioSource audioSource;
    public float volumeClosed = 0.05f;
    public float volumeOpen = 1f;
    public float volumeDetached = 0f;
    public float volumeSmooth = 8f;

    [Header("事件")]
    public UnityEvent OnAttached;
    public UnityEvent OnDetached;

    public bool IsAttached { get; internal set; }

    /// <summary>吸附時 = 手的開合度,否則 0。給聲音系統讀取。</summary>
    public float Modulation =>
        IsAttached && HandOpenness.Instance != null ? HandOpenness.Instance.Value : 0f;

    public Vector3 CenterPosition => center != null ? center.position : transform.position;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable()
    {
        All.Remove(this);
        IsAttached = false;
    }

    public Vector3 GetAnchor(int finger)
    {
        if (anchors != null && anchors.Length > 0)
        {
            var a = anchors[Mathf.Min(finger, anchors.Length - 1)];
            if (a != null) return a.position;
        }
        // 自動落點:Fibonacci 球面分佈,跟著物件旋轉
        const float golden = 2.39996323f;
        float y = 1f - (finger + 0.5f) / 5f * 2f;
        float r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
        float t = golden * finger;
        Vector3 dir = new Vector3(Mathf.Cos(t) * r, y, Mathf.Sin(t) * r);
        return CenterPosition + transform.rotation * dir * autoAnchorRadius;
    }

    void Update()
    {
        if (!driveAudioVolume || audioSource == null) return;
        float target = IsAttached
            ? Mathf.Lerp(volumeClosed, volumeOpen, Modulation)
            : volumeDetached;
        audioSource.volume = Mathf.Lerp(audioSource.volume, target, 1f - Mathf.Exp(-volumeSmooth * Time.deltaTime));
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 1f, 1f, 0.35f);
        float d = attachDistance > 0f ? attachDistance : 0.5f;
        Gizmos.DrawWireSphere(CenterPosition, d);
        Gizmos.color = Color.yellow;
        for (int f = 0; f < 5; f++) Gizmos.DrawSphere(GetAnchor(f), 0.01f);
    }
}
