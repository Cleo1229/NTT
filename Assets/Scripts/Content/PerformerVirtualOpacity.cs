using System;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class PerformerVirtualOpacityConfig
    {
        // 表演者頭盔上所有虛擬物件的不透明度（盤點確認：剩一半），1 = 不改
        public float performerVirtualOpacity = 0.5f;
    }

    /// <summary>
    /// 表演者頭盔上所有虛擬物件一律半透明，讓表演者始終看得到真實空間（盤點確認）。
    /// 不逐一改材質，而是在合成器那一層把整個虛擬畫面（eye layer）的像素乘上比例
    /// （OVRManager.SetColorScaleAndOffset，只作用在 eye layer、不影響底下的 Passthrough）。
    /// Passthrough 是 underlay，eye layer 的 alpha 變小，底下的真實影像就會透出來。
    ///
    /// 依 eye layer 是否為 premultiplied alpha 決定怎麼乘：premultiplied 時 RGBA 都乘，否則只乘 A。
    /// 這只能在真機上驗證（Editor 沒有 Quest 合成器）。
    /// </summary>
    public sealed class PerformerVirtualOpacity : MonoBehaviour
    {
        public const string ConfigFileName = "performer_virtual_opacity_config.json";

        [SerializeField] private NetworkClient networkClient;

        private PerformerVirtualOpacityConfig _config;
        private bool _applied;

        private void Start()
        {
            _config = ContentConfigLoader.Load<PerformerVirtualOpacityConfig>(ConfigFileName);
        }

        private void Update()
        {
            // 角色在啟動時決定、之後不會變，所以決定後套用一次
            if (_applied || !networkClient.HasStarted)
            {
                return;
            }

            _applied = true;
            if (networkClient.LocalRole == Role.Performer)
            {
                Apply(Mathf.Clamp01(_config.performerVirtualOpacity));
            }
        }

        private void OnDisable()
        {
            if (_applied && networkClient != null && networkClient.LocalRole == Role.Performer)
            {
                Apply(1f);
            }

            _applied = false;
        }

        private static void Apply(float opacity)
        {
            var scale = OVRManager.eyeFovPremultipliedAlphaModeEnabled
                ? new Vector4(opacity, opacity, opacity, opacity)
                : new Vector4(1f, 1f, 1f, opacity);
            OVRManager.SetColorScaleAndOffset(scale, Vector4.zero, false);
        }
    }
}
