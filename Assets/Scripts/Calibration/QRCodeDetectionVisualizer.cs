using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using TMPro;
using UnityEngine;

namespace NTT.Calibration
{
    /// <summary>
    /// 模組 2（錨點校準）第一步的測試腳本：開啟 MRUK QR code 追蹤，偵測到時在 QR code 上
    /// 疊一個框與解碼出的文字內容。先用來確認 Meta 官方 QR Code Detection 能在專案裡跑起來，
    /// 不是最終校準流程（校準流程要用兩點算方向、取樣平均、逾時改模式 C，之後再做）。
    /// </summary>
    public class QRCodeDetectionVisualizer : MonoBehaviour
    {
        [Header("偵測不到 PlaneRect 時的備用框尺寸（公尺）")]
        [Tooltip("QR code trackable 沒有 PlaneRect 資料時，框要畫多大（正方形邊長，公尺）。")]
        [SerializeField] private float fallbackFrameSize = 0.15f;

        [Header("外觀（之後美術可直接換掉這裡產生的物件）")]
        [Tooltip("QR code 外框的線條顏色。")]
        [SerializeField] private Color frameColor = Color.green;

        [Tooltip("QR code 外框的線條粗細（公尺）。")]
        [SerializeField] private float frameLineWidth = 0.005f;

        [Tooltip("解碼文字的世界座標高度（公尺）。")]
        [SerializeField] private float textWorldHeight = 0.03f;

        [Tooltip("解碼文字跟框上緣之間的間距（公尺）。")]
        [SerializeField] private float textGapAboveFrame = 0.02f;

        private readonly Dictionary<MRUKTrackable, GameObject> _visuals = new();

        // 用 Start 而不是 OnEnable：MRUK 自己的 Awake/OnEnable 不保證比這個元件早執行，
        // Start 則保證在場景內所有物件的 Awake/OnEnable 都跑完之後才執行。
        private void Start()
        {
            if (MRUK.Instance == null)
            {
                Debug.LogWarning($"{nameof(QRCodeDetectionVisualizer)}: 場景中找不到 MRUK.Instance，請確認已放入 MRUK prefab。");
                return;
            }

            MRUK.Instance.SceneSettings.TrackableAdded.AddListener(OnTrackableAdded);
            MRUK.Instance.SceneSettings.TrackableRemoved.AddListener(OnTrackableRemoved);

            var config = MRUK.Instance.SceneSettings.TrackerConfiguration;
            config.QRCodeTrackingEnabled = true;
            MRUK.Instance.SceneSettings.TrackerConfiguration = config;
        }

        private void OnDisable()
        {
            if (MRUK.Instance == null)
            {
                return;
            }

            MRUK.Instance.SceneSettings.TrackableAdded.RemoveListener(OnTrackableAdded);
            MRUK.Instance.SceneSettings.TrackableRemoved.RemoveListener(OnTrackableRemoved);

            var config = MRUK.Instance.SceneSettings.TrackerConfiguration;
            config.QRCodeTrackingEnabled = false;
            MRUK.Instance.SceneSettings.TrackerConfiguration = config;
        }

        private void OnTrackableAdded(MRUKTrackable trackable)
        {
            if (trackable.TrackableType != OVRAnchor.TrackableType.QRCode)
            {
                return;
            }

            if (_visuals.ContainsKey(trackable))
            {
                return;
            }

            var size = trackable.PlaneRect.HasValue
                ? trackable.PlaneRect.Value.size
                : new Vector2(fallbackFrameSize, fallbackFrameSize);

            var visual = BuildVisual(size, trackable.MarkerPayloadString);
            visual.transform.SetParent(trackable.transform, false);
            _visuals[trackable] = visual;
        }

        private void OnTrackableRemoved(MRUKTrackable trackable)
        {
            if (!_visuals.TryGetValue(trackable, out var visual))
            {
                return;
            }

            if (visual != null)
            {
                Destroy(visual);
            }

            _visuals.Remove(trackable);
        }

        // QR 平面的本地座標假設跟 MRUK 其他 Plane 一致：XY 為平面、+Z 為法線方向朝外。
        private GameObject BuildVisual(Vector2 size, string payload)
        {
            var root = new GameObject("QRCodeVisual");

            var frameGo = new GameObject("Frame");
            frameGo.transform.SetParent(root.transform, false);
            var lineRenderer = frameGo.AddComponent<LineRenderer>();
            lineRenderer.useWorldSpace = false;
            lineRenderer.loop = true;
            lineRenderer.positionCount = 4;
            lineRenderer.startWidth = frameLineWidth;
            lineRenderer.endWidth = frameLineWidth;
            lineRenderer.material = new Material(Shader.Find("Sprites/Default"));
            lineRenderer.startColor = frameColor;
            lineRenderer.endColor = frameColor;

            var halfX = size.x * 0.5f;
            var halfY = size.y * 0.5f;
            lineRenderer.SetPositions(new[]
            {
                new Vector3(-halfX, -halfY, 0f),
                new Vector3(halfX, -halfY, 0f),
                new Vector3(halfX, halfY, 0f),
                new Vector3(-halfX, halfY, 0f),
            });

            var textGo = new GameObject("PayloadText");
            textGo.transform.SetParent(root.transform, false);
            textGo.transform.localPosition = new Vector3(0f, halfY + textGapAboveFrame, 0f);

            var tmp = textGo.AddComponent<TextMeshPro>();
            tmp.text = string.IsNullOrEmpty(payload) ? "(no payload)" : payload;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;

            // fontSize 的世界單位大小跟字型素材有關，猜數字容易出現肉眼看不到的大小。
            // 改成先用預設 fontSize 排版一次，量出實際渲染高度，再反推 localScale 校正成
            // 剛好 textWorldHeight 公尺高，不受字型素材影響。
            tmp.fontSize = 36f;
            tmp.ForceMeshUpdate();
            var lineCount = Mathf.Max(1, tmp.textInfo.lineCount);
            var renderedHeight = tmp.textBounds.size.y / lineCount;
            if (renderedHeight > 0.0001f)
            {
                var scale = textWorldHeight / renderedHeight;
                // QR 平面的本地 +X 跟「從使用者視角看過去的右方」是相反的，直接套用會左右鏡像，
                // 所以 X 軸用負的校正過來；框是對稱的矩形，鏡像看不出來，所以不用管它。
                textGo.transform.localScale = new Vector3(-scale, scale, scale);
            }

            return root;
        }
    }
}
