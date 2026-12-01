using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace NTT.Dissolve
{
    /// <summary>
    /// CUE0 的「Passthrough → 溶解成有機白色空間」效果(doc/01 第五節、doc/04 第二節第 6 小節)，
    /// 只在體驗者頭盔發生。這支是先驗證「noise dissolve shader 貼到 Meta 房間掃描網格上能不能用」
    /// 的最小測試——真正接到 CueDirector 的 CUE0 事件、體驗者限定顯示、跟美術最終效果都還沒做，
    /// 先用 <see cref="autoAnimateForTesting"/> 自己來回跑一次確認貼上去會動、不會整個不見/全黑。
    ///
    /// EffectMesh 怎麼找到房間掃描網格：Labels 設成 GLOBAL_MESH（對應 doc 說的「房間掃描」,
    /// 不是牆面/家具的簡化幾何),EffectMesh 自己的 Start() 會處理等 MRUK 房間資料準備好的時機,
    /// 這裡不用自己等。
    /// </summary>
    public sealed class RoomDissolveTest : MonoBehaviour
    {
        [Tooltip("指到 Assets/Shaders/Dissolve/dither.shadergraph 建出來的 Material。")]
        [SerializeField] private Material dissolveMaterial;

        [Tooltip("材質上控制溶解程度的屬性名稱,對應 dither.shadergraph 的 blackboard 曝露名稱。")]
        [SerializeField] private string thresholdPropertyName = "_Dither";

        [Tooltip("開發用：不接 CueDirector,自己來回跑一次溶解動畫方便肉眼確認效果有沒有用。" +
                 "正式接上 CUE0 之後這個開關應該關掉,改由 SetThreshold() 外部驅動。")]
        [SerializeField] private bool autoAnimateForTesting = true;

        [Tooltip("自動測試模式下,0→1→0 跑一次要多少秒。")]
        [SerializeField] private float autoAnimateSeconds = 4f;

        private EffectMesh _effectMesh;
        private int _thresholdPropertyId;
        private float _autoAnimateTime;

        private void Awake()
        {
            _thresholdPropertyId = Shader.PropertyToID(thresholdPropertyName);

            _effectMesh = GetComponent<EffectMesh>();
            if (_effectMesh == null)
            {
                _effectMesh = gameObject.AddComponent<EffectMesh>();
            }

            _effectMesh.Labels = MRUKAnchor.SceneLabels.GLOBAL_MESH;
            _effectMesh.MeshMaterial = dissolveMaterial;
            _effectMesh.SpawnOnStart = MRUK.RoomFilter.CurrentRoomOnly;
        }

        private void Update()
        {
            if (!autoAnimateForTesting)
            {
                return;
            }

            _autoAnimateTime += Time.deltaTime;
            var t = Mathf.PingPong(_autoAnimateTime / autoAnimateSeconds, 1f);
            SetThreshold(t);
        }

        /// <summary>
        /// 之後接 CueDirector 的 CUE0 進入事件時,從外部呼叫這個,取代 autoAnimateForTesting。
        /// value 0 = 完全不溶解（維持 Passthrough）,1 = 完全溶解。
        /// </summary>
        public void SetThreshold(float value)
        {
            if (dissolveMaterial != null)
            {
                dissolveMaterial.SetFloat(_thresholdPropertyId, value);
            }
        }
    }
}
