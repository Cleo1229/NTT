# Organic Wave 動畫控制元件

## 在目前專案使用

1. 在 Hierarchy 選擇 OrganicWave_Unity（有 Animator 的那一層）。
2. Add Component → Organic Wave Controller。
3. Animator 的 Controller 保持 OrganicWave_Unity；State Name 保持 Base Layer.OrganicWave_Export，Layer Index 為 0。
4. 預設 Play On Awake 關閉：進入 Play Mode 後先停在第 1 幀。
5. 用此元件 Inspector 下方的 Play From Start、Pause、Resume、Stop 按鈕測試；Playback Speed 可以即時調整。

也可以直接使用 OrganicWave_Controlled.prefab；它已接好 Animator 和控制元件。請避免同時留下兩顆重疊的球。

## 提供給其他腳本的介面

```csharp
using OrganicWave;
using UnityEngine;

public class ShowDirector : MonoBehaviour
{
    [SerializeField] private OrganicWaveController wave;

    public void StartWave() => wave.PlayFromStart();
    public void PauseWave() => wave.Pause();
    public void ContinueWave() => wave.Resume();
    public void StopWave() => wave.Stop();
    public void ChangeWaveSpeed(float speed) => wave.SetSpeed(speed);
}
```

把場景中的球拖到 ShowDirector 的 Wave 欄位。呼叫範例：

| 呼叫 | 行為 |
| --- | --- |
| `wave.PlayFromStart()` | 每次都從開頭播放，使用目前設定速度 |
| `wave.Pause()` | 保留姿勢和播放進度，暫停 |
| `wave.Resume()` | 從暫停處繼續，不會倒回開頭 |
| `wave.Stop()` | 立即回到第 1 幀並暫停 |
| `wave.SetSpeed(0.5f)` | 半速 |
| `wave.SetSpeed(1f)` | 正常速度 |
| `wave.SetSpeed(2f)` | 兩倍速 |
| `wave.SetSpeed(0f)` | 保持姿勢；改回正數才會移動（若明確暫停，還需 Resume） |

暫停中 SetSpeed 只更新預定速度，不會恢復播放。負數、NaN、Infinity 會被拒絕。
`PlaybackSpeed` 是預定倍率，`IsPaused` 是明確暫停／停止旗標，不表示動畫是否已自然播放完畢。
非循環動畫播放完後，Resume 不會重播，請呼叫 PlayFromStart。

## UI 按鈕、Slider 與其他事件

- Button → On Click：拖入球物件，選 OrganicWaveController → PlayFromStart / Pause / Resume / Stop。
- Slider → On Value Changed：拖入球物件，選 Dynamic float 區的 SetSpeed。建議 Slider 範圍 0～3，初始 1。
- 不依賴鍵盤、新舊 Input System 或外部套件；UnityEvent、Visual Scripting 或其他 MonoBehaviour 都能呼叫。
- 請在 Unity 主執行緒呼叫。網路／OSC 等背景執行緒應先把指令轉交主執行緒。

## 移交合作夥伴

匯入 OrganicWave_Controlled.unitypackage，然後把 OrganicWave_Controlled.prefab 拖進場景。
或選取 prefab，以 Assets → Export Package 並勾 Include dependencies 匯出；另附本說明。
只移交程式時，複製整個 OrganicWaveControl 資料夾即可。Editor 子資料夾只提供編輯器按鈕，不會進入正式執行檔。
若換 Animator Controller，更新 State Name（完整圖層＋狀態路徑）和 Layer Index。

## 控制範圍

- 只改這顆球的 Animator，不修改全場景 Time.timeScale。
- 速度會作用於同一 Animator 的所有圖層；球應使用自己的 Animator。
- 保留現有 Loop Time 設定，不會自動製造無縫循環。
- Animator 使用 Normal 更新模式時，仍會受專案 Time.timeScale 影響；若需獨立於全域時間，在 Animator 設為 Unscaled Time。
- 在物件、Animator 與元件啟用時呼叫。不要同時由 Timeline 或另一個腳本控制同一 Animator。
- 動畫控制不依賴 URP/HDRP；材質跨渲染管線可能需要重新指定。
