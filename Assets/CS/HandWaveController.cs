using UnityEngine;

public class HandWaveController : MonoBehaviour
{
    [Header("手部 Transform")]
    public Transform leftHand;
    public Transform rightHand;

    [Header("要控制的所有波形線")]
    public WaveLine3D[] waveLines; // 把 6~8 條線上的 WaveLine3D 元件都拖進來

    [Header("距離對應範圍")]
    public float minDistance = 0.05f;
    public float maxDistance = 0.6f;
    public float maxAmplitude = 0.08f; // 波峰最大高度,依場景尺度調整

    [Header("平滑速度")]
    public float smoothSpeed = 8f;

    float currentAmplitude;

    void Update()
    {
        if (leftHand == null || rightHand == null) return;

        float distance = Vector3.Distance(leftHand.position, rightHand.position);
        float t = Mathf.Clamp01(Mathf.InverseLerp(minDistance, maxDistance, distance));
        float targetAmplitude = t * maxAmplitude;

        currentAmplitude = Mathf.Lerp(currentAmplitude, targetAmplitude, Time.deltaTime * smoothSpeed);

        foreach (var line in waveLines)
        {
            if (line != null) line.amplitude = currentAmplitude;
        }

        transform.position = (leftHand.position + rightHand.position) * 0.5f;
    }
}