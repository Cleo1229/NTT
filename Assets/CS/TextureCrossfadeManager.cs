using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>
/// 場景中放一個空物件掛這個腳本。用一個 UI Slider 統一驅動所有登記進來的
/// TextureCrossfadeTarget,適合「大量物件同時做同一種過渡」的情境。
/// 如果每個物件要各自獨立的時間點或速度,改用每個物件自己的 blendOffset,
/// 或另外寫個人的 Timeline/Tween 驅動,呼叫個別物件的 SetBlendDirect。
/// </summary>
public class TextureCrossfadeManager : MonoBehaviour
{
    [Tooltip("拖進 Inspector 的 Slider,拖動時會即時更新所有物件的過渡進度")]
    public Slider blendSlider;

    [Tooltip("場景中所有要被這個 Slider 統一控制的過渡物件")]
    public List<TextureCrossfadeTarget> targets = new List<TextureCrossfadeTarget>();

    private void Start()
    {
        if (blendSlider != null)
        {
            blendSlider.onValueChanged.AddListener(OnSliderChanged);
            // 啟動時先套用一次 Slider 目前的值,避免畫面初始狀態跟 Slider 不同步
            OnSliderChanged(blendSlider.value);
        }
    }

    private void OnDestroy()
    {
        if (blendSlider != null)
            blendSlider.onValueChanged.RemoveListener(OnSliderChanged);
    }

    private void OnSliderChanged(float value)
    {
        foreach (var target in targets)
        {
            if (target != null)
                target.SetBlend(value);
        }
    }

    /// <summary>
    /// 場景中有大量同類物件、懶得手動一個個拖進 targets 列表時可以呼叫這個,
    /// 自動抓取指定父物件底下所有的 TextureCrossfadeTarget。
    /// </summary>
    [ContextMenu("Auto Collect Children Targets")]
    public void AutoCollectChildren()
    {
        targets.Clear();
        targets.AddRange(GetComponentsInChildren<TextureCrossfadeTarget>(true));
        Debug.Log($"自動收集到 {targets.Count} 個過渡物件");
    }
}