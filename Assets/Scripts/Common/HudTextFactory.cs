using TMPro;
using UnityEngine;

namespace NTT.Common
{
    /// <summary>
    /// 建立一塊跟著頭盔視角走的文字（開發用 HUD，不是最終美術）。
    /// 字掛在攝影機下面、本地位置用呼叫端傳進來的座標（見 <see cref="HudLayout"/>，
    /// 避免各自猜版位疊在一起）、本地旋轉用 identity——子物件繼承攝影機的旋轉，
    /// 跟攝影機面向同一個方向，文字才不會變成鏡像。
    ///
    /// 文字後面會墊一塊半透明深色背板（掛在同一個 GameObject 下面當子物件，
    /// Destroy 回傳的 TextMeshPro 的 gameObject 時會一起消失），不然白字疊在
    /// Passthrough 畫面上常常看不清楚。
    /// </summary>
    public static class HudTextFactory
    {
        private const float BackdropPadding = 0.3f; // 背板比文字本身大一圈的比例
        private static readonly Color BackdropColor = new(0f, 0f, 0f, 0.55f);

        public static TextMeshPro Create(
            Transform cameraTransform, string text, Vector3 localPosition, float worldHeight, Color color)
        {
            var go = new GameObject("HudText");
            go.transform.SetParent(cameraTransform, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;

            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;

            // 跟 QRCodeDetectionVisualizer 一樣：先用預設 fontSize 排版一次量實際高度，
            // 再反推 localScale，避免字型素材的度量差異讓字變得肉眼看不到。
            // textBounds 量的是整個文字區塊的高度，多行文字要先除以行數。
            tmp.fontSize = 36f;
            tmp.ForceMeshUpdate();
            var lineCount = Mathf.Max(1, tmp.textInfo.lineCount);
            var renderedLineHeight = tmp.textBounds.size.y / lineCount;
            var scale = renderedLineHeight > 0.0001f ? worldHeight / renderedLineHeight : 1f;
            go.transform.localScale = new Vector3(scale, scale, scale);

            // 背板尺寸要用「縮放前」的 textBounds，因為它掛在跟文字同一個會被 scale 的 transform 下面，
            // 本地座標再乘一次 scale 的話尺寸就重複放大了。
            CreateBackdrop(go.transform, tmp.textBounds.size);

            return tmp;
        }

        /// <summary>整塊文字（字＋背板）乘上一個透明度（1 = 原本）。</summary>
        public static void SetAlpha(TextMeshPro text, float alpha)
        {
            if (text == null)
            {
                return;
            }

            var c = text.color;
            text.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(alpha));
            var backdrop = text.transform.Find("Backdrop");
            if (backdrop != null && backdrop.TryGetComponent<MeshRenderer>(out var r))
            {
                r.material.color = new Color(BackdropColor.r, BackdropColor.g, BackdropColor.b, Mathf.Clamp01(BackdropColor.a * alpha));
            }
        }

        private static void CreateBackdrop(Transform parent, Vector2 textLocalSize)
        {
            var backdropGo = new GameObject("Backdrop");
            backdropGo.transform.SetParent(parent, false);
            // 背板放在文字正後方一點點，避免跟文字本身 z-fighting。
            backdropGo.transform.localPosition = new Vector3(0f, 0f, 0.001f);

            var width = textLocalSize.x * (1f + BackdropPadding);
            var height = textLocalSize.y * (1f + BackdropPadding);

            var meshFilter = backdropGo.AddComponent<MeshFilter>();
            meshFilter.mesh = BuildDoubleSidedQuad(width, height);

            var meshRenderer = backdropGo.AddComponent<MeshRenderer>();
            // 背板一定要比字先畫：字和背板都在透明佇列、距離幾乎一樣，照距離排序時常常背板蓋在字上
            //（背板半透明時看起來只是字變暗，背板不透明時字會整個不見）
            meshRenderer.material = new Material(Shader.Find("Sprites/Default")) { color = BackdropColor, renderQueue = 2990 };
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
        }

        // 手動做正反兩面，背板不管從哪個角度看都在，不用猜這個 shader 會不會背面剔除。
        private static Mesh BuildDoubleSidedQuad(float width, float height)
        {
            var halfWidth = width * 0.5f;
            var halfHeight = height * 0.5f;

            var mesh = new Mesh
            {
                vertices = new[]
                {
                    new Vector3(-halfWidth, -halfHeight, 0f),
                    new Vector3(halfWidth, -halfHeight, 0f),
                    new Vector3(halfWidth, halfHeight, 0f),
                    new Vector3(-halfWidth, halfHeight, 0f),
                },
                triangles = new[]
                {
                    0, 2, 1, 0, 3, 2, // 正面
                    0, 1, 2, 0, 2, 3, // 背面
                },
            };
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
