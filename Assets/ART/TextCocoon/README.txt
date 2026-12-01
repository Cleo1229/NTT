絲帶文字繭 / TextCocoon

將 Prefabs/TextCocoon.prefab 拖入場景，Play 後自動由下往上生長，完成後停在最終形狀。
Prefab 在編輯模式顯示完整外形，進入 Play 才從頭開始。
來源為最終已儲存的 textcocoon_textured.blend，0～1060幀，24 fps，44.1667秒。
包含18條絲帶、10組文字貼圖材質、厚度、第一組UV與逐幀烘焙的FBX Blend Shapes動畫。

串接控制：Prefab根物件的CocoonPlayback，可直接由UnityEvent呼叫：
PlayFromStart() 從頭播放
Pause() 暫停
Resume() 接續播放
Stop() 回到起點並暫停
SetSpeed(float) 設定速度；1正常、0.5半速、2兩倍速、0停住
SeekNormalized(float) 指定進度；0起點、1完成
要等外部訊號啟動，可取消Inspector的Play On Awake。
只影響自己的Animator，不修改Time.timeScale。

給其他夥伴：匯入專案根目錄的 TextCocoon_Unity.unitypackage。
本版材質使用 URP/Lit；Built-in或HDRP專案需轉換材質Shader。
TextCocoon.fbx包含動畫與UV；貼圖位於Textures，Unity材質位於Materials。
Blend Shapes已逐幀取樣，檔案與記憶體用量較大；請避免不必要的大量複製。
來源曲線與Geometry Nodes保留在原始blend中，Unity版為烘焙結果。
