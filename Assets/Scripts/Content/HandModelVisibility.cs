using System;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class HandModelVisibilityConfig
    {
        // 手部模型只在「有偵測到、而且追蹤可信度高」時顯示（使用者回報：手一沒偵測到，模型就停在奇怪的地方）
        public bool requireHighConfidence = true;

        // CUE0–2（暖身、SCENE1、混合段）手部模型不顯示、只顯示手上的標記；到這個 CUE 才溶解出現（使用者指示）。
        // 從第幾秒開始、花幾秒溶解出現。演出開始前（還沒有 CUE，校準時）照常顯示
        public int showFromCue = 3;
        public float revealStartSeconds = 0f;
        public float revealSeconds = 3f;
        public float revealNoiseScale = 25f;

        // 分身出現後手部模型關掉（使用者指示）：在這個 CUE 裡分身出現到這個程度時關掉，之後的 CUE 都不顯示
        public int hideFromCue = 4;
        public float hideAtAvatarVisibility = 0.5f;

        // 這些角色演出中（CUE0–8）完全不顯示手部模型（使用者指示：體驗者從頭到尾都不用出現，CUE3 也不出現）。
        // 演出開始前（校準時）照常顯示，手動兩點校準時看得到手；hideBeforeShowToo = true 連校準時也不顯示
        public string[] neverShowRoles = { "experiencer" };
        public bool hideBeforeShowToo = false;
    }

    /// <summary>
    /// 自己的手部模型（Meta OVRCustomSkeleton 手的 SkinnedMeshRenderer）要不要顯示。體驗者演出中完全不顯示（neverShowRoles），以下是表演者的規則。
    /// CUE0–2 不顯示（只有手上標記）；CUE3 溶解出現；分身出現後由分身的手取代，手部模型關掉。
    /// 溶解時暫時換成 NTT/Dissolve 材質（執行時複製，沿用原本顏色與貼圖），出現完換回原本材質。
    /// </summary>
    public sealed class HandModelVisibility : MonoBehaviour
    {
        public const string ConfigFileName = "hand_model_visibility_config.json";

        [SerializeField] private CueClock cueClock;
        [SerializeField] private AvatarReveal avatarReveal;

        [Tooltip("用來判斷這台是哪個角色；沒指定就在場景裡找。")]
        [SerializeField] private NetworkClient networkClient;

        [Tooltip("自己的左右手（OVRHand，底下的 Renderer 就是手部模型）。")]
        [SerializeField] private OVRHand[] hands;

        [Tooltip("溶解出現用的材質樣板（NTT/Dissolve，已設好噪聲貼圖）。")]
        [SerializeField] private Material dissolveTemplate;

        /// <summary>手部模型的出現程度 0–1（CUE3 溶解出現的進度）。</summary>
        public float Reveal { get; private set; }

        /// <summary>分身出現後是否已經關掉手部模型。</summary>
        public bool HiddenByAvatar { get; private set; }

        private HandModelVisibilityConfig _config;
        private Renderer[][] _renderers;
        private Material[][][] _originals;
        private Material[][][] _dissolves;
        private bool _usingDissolve;
        private static readonly int RevealId = Shader.PropertyToID("_Reveal");

        private void Start()
        {
            _config = ContentConfigLoader.Load<HandModelVisibilityConfig>(ConfigFileName);
            if (networkClient == null)
            {
                networkClient = FindFirstObjectByType<NetworkClient>();
            }

            _renderers = new Renderer[hands.Length][];
            for (var i = 0; i < hands.Length; i++)
            {
                _renderers[i] = hands[i] != null ? hands[i].GetComponentsInChildren<Renderer>(true) : Array.Empty<Renderer>();
            }

            BuildDissolveMaterials();
        }

        private void OnDestroy()
        {
            if (_dissolves == null)
            {
                return;
            }

            foreach (var perHand in _dissolves)
            {
                foreach (var mats in perHand)
                {
                    foreach (var m in mats)
                    {
                        if (m != null)
                        {
                            Destroy(m);
                        }
                    }
                }
            }
        }

        private void BuildDissolveMaterials()
        {
            _originals = new Material[hands.Length][][];
            _dissolves = new Material[hands.Length][][];
            for (var i = 0; i < hands.Length; i++)
            {
                _originals[i] = new Material[_renderers[i].Length][];
                _dissolves[i] = new Material[_renderers[i].Length][];
                for (var j = 0; j < _renderers[i].Length; j++)
                {
                    var originals = _renderers[i][j].sharedMaterials;
                    _originals[i][j] = originals;
                    _dissolves[i][j] = new Material[originals.Length];
                    for (var k = 0; k < originals.Length; k++)
                    {
                        if (dissolveTemplate == null || originals[k] == null)
                        {
                            continue;
                        }

                        var m = new Material(dissolveTemplate) { name = originals[k].name + "_Dissolve" };
                        if (originals[k].HasProperty("_BaseColor"))
                        {
                            m.SetColor("_BaseColor", originals[k].GetColor("_BaseColor"));
                        }

                        if (originals[k].HasProperty("_BaseMap"))
                        {
                            m.SetTexture("_BaseMap", originals[k].GetTexture("_BaseMap"));
                        }

                        m.SetFloat("_RadialWeight", 0f);
                        m.SetFloat("_NoiseScale", _config.revealNoiseScale);
                        m.SetFloat("_LightingAmount", 1f);
                        m.SetFloat("_Cutoff", 0f);
                        _dissolves[i][j][k] = m;
                    }
                }
            }
        }

        private void SetDissolve(bool use)
        {
            if (use == _usingDissolve || dissolveTemplate == null)
            {
                return;
            }

            _usingDissolve = use;
            for (var i = 0; i < hands.Length; i++)
            {
                for (var j = 0; j < _renderers[i].Length; j++)
                {
                    _renderers[i][j].sharedMaterials = use ? _dissolves[i][j] : _originals[i][j];
                }
            }
        }

        private void LateUpdate()
        {
            HiddenByAvatar = IsHiddenByAvatar();
            Reveal = !cueClock.HasCue ? 1f
                : cueClock.CurrentCue < _config.showFromCue ? 0f
                : cueClock.CurrentCue == _config.showFromCue ? cueClock.Progress(_config.revealStartSeconds, _config.revealSeconds)
                : 1f;

            // 溶解出現中用溶解材質，出現完換回原本材質
            SetDissolve(Reveal > 0f && Reveal < 1f);
            if (_usingDissolve)
            {
                foreach (var perHand in _dissolves)
                {
                    foreach (var mats in perHand)
                    {
                        foreach (var m in mats)
                        {
                            if (m != null)
                            {
                                m.SetFloat(RevealId, Reveal);
                            }
                        }
                    }
                }
            }

            var roleHidden = IsHiddenForRole();
            for (var i = 0; i < hands.Length; i++)
            {
                var hand = hands[i];
                var show = !roleHidden && !HiddenByAvatar && Reveal > 0f && hand != null && hand.IsTracked &&
                    (!_config.requireHighConfidence || hand.IsDataHighConfidence);
                foreach (var r in _renderers[i])
                {
                    if (r.enabled != show)
                    {
                        r.enabled = show;
                    }
                }
            }
        }

        private bool IsHiddenForRole()
        {
            if (networkClient == null || !networkClient.HasStarted || _config.neverShowRoles == null ||
                Array.IndexOf(_config.neverShowRoles, networkClient.LocalRole.ToWireString()) < 0)
            {
                return false;
            }

            return cueClock.HasCue || _config.hideBeforeShowToo;
        }

        private bool IsHiddenByAvatar()
        {
            if (!cueClock.HasCue || cueClock.CurrentCue < _config.hideFromCue)
            {
                return false;
            }

            if (cueClock.CurrentCue == _config.hideFromCue)
            {
                return avatarReveal != null && avatarReveal.Visibility >= _config.hideAtAvatarVisibility;
            }

            return true;
        }
    }
}
