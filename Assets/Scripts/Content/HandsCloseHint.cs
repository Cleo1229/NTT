using System;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class HandsCloseHintConfig
    {
        // 提示動畫顯示的 CUE（doc/06：CUE7→8 體驗者手上的「閉合手心」提示）
        public int[] visibleCues = { 7 };

        // 從 CUE 開始後幾秒才出現提示（先讓體驗者聽對話）
        public float startDelaySeconds = 3f;

        // 小光球從手移到兩手中間一趟的秒數、光球直徑（公尺）
        public float cycleSeconds = 1.6f;
        public float orbDiameterMeters = 0.025f;
    }

    /// <summary>
    /// CUE7→8 體驗者手上的「閉合手心」提示動畫（doc/06 第三節）。
    /// PLACEHOLDER: 手部提示動畫（素材還沒有）——目前用兩顆小光球反覆從左右手往兩手中間靠攏、
    /// 到中間時縮小消失，暗示「把手合起來」。之後美術的動畫直接替換這支的視覺。
    /// 只在體驗者頭盔顯示；合起的判定仍是系統的 HandsOpenClose。
    /// </summary>
    public sealed class HandsCloseHint : MonoBehaviour
    {
        public const string ConfigFileName = "hands_close_hint_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;

        [Tooltip("OVRCameraRig 的 LeftHandAnchorDetached。")]
        [SerializeField] private Transform leftHandAnchor;

        [Tooltip("OVRCameraRig 的 RightHandAnchorDetached。")]
        [SerializeField] private Transform rightHandAnchor;

        [Tooltip("光球用的發光材質（Assets/ART/Materials/Twinkle.mat），共用不複製。")]
        [SerializeField] private Material glowMaterial;

        private HandsCloseHintConfig _config;
        private Transform _leftOrb;
        private Transform _rightOrb;

        private void Start()
        {
            _config = ContentConfigLoader.Load<HandsCloseHintConfig>(ConfigFileName);
            _leftOrb = CreateOrb("HintOrbLeft");
            _rightOrb = CreateOrb("HintOrbRight");
        }

        private void Update()
        {
            var show = networkClient.HasStarted && networkClient.LocalRole == Role.Experiencer &&
                cueClock.HasCue && Array.IndexOf(_config.visibleCues, cueClock.CurrentCue) >= 0 &&
                cueClock.Elapsed >= _config.startDelaySeconds;

            SetActive(_leftOrb, show);
            SetActive(_rightOrb, show);
            if (!show)
            {
                return;
            }

            var phase = Mathf.Repeat(Time.time / Mathf.Max(_config.cycleSeconds, 0.1f), 1f);
            var eased = phase * phase * (3f - 2f * phase);
            var middle = (leftHandAnchor.position + rightHandAnchor.position) * 0.5f;
            var size = _config.orbDiameterMeters * Mathf.Sin(Mathf.PI * Mathf.Min(phase * 1.2f, 1f));

            _leftOrb.position = Vector3.Lerp(leftHandAnchor.position, middle, eased);
            _rightOrb.position = Vector3.Lerp(rightHandAnchor.position, middle, eased);
            _leftOrb.localScale = Vector3.one * size;
            _rightOrb.localScale = Vector3.one * size;
        }

        private Transform CreateOrb(string orbName)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = orbName;
            go.transform.SetParent(transform, false);
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            if (glowMaterial != null)
            {
                r.sharedMaterial = glowMaterial;
            }

            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return go.transform;
        }

        private static void SetActive(Transform t, bool active)
        {
            if (t.gameObject.activeSelf != active)
            {
                t.gameObject.SetActive(active);
            }
        }
    }
}
