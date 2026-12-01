using System;
using NTT.Common;
using NTT.Network;
using TMPro;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class RoleBadgeConfig
    {
        public bool enabled = true;
        public float textHeight = 0.07f;
    }

    /// <summary>
    /// 演出開始前在視線前方大字顯示「體驗者頭盔／表演者頭盔」，避免現場戴錯（doc/09 現場卡片第一步）。
    /// 第二行寫角色是從哪裡決定的；不在內建清單裡時附上裝置 ID 前 8 碼，方便遠端對照 device_id.txt。
    /// 演出開始（ShowStartUiGate）後隱藏，重置回演出前再出現；兩種角色都顯示。
    /// </summary>
    public sealed class RoleBadge : MonoBehaviour
    {
        public const string ConfigFileName = "role_badge_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private RoleSelector roleSelector;
        [SerializeField] private ShowStartUiGate showStartUiGate;

        [Tooltip("文字掛在哪個攝影機下面，通常是 CenterEyeAnchor。")]
        [SerializeField] private Transform cameraTransform;

        private static readonly Color ExperiencerColor = new(0.15f, 0.59f, 1f);
        private static readonly Color PerformerColor = new(1f, 0.55f, 0.1f);

        private RoleBadgeConfig _config;
        private TextMeshPro _text;

        private void Start()
        {
            _config = ContentConfigLoader.Load<RoleBadgeConfig>(ConfigFileName);
        }

        private void Update()
        {
            if (_config == null || !_config.enabled || !networkClient.HasStarted)
            {
                return;
            }

            if (_text == null)
            {
                Create();
            }

            _text.gameObject.SetActive(!showStartUiGate.StartUiHidden);
        }

        private void Create()
        {
            var role = networkClient.LocalRole;
            var title = role == Role.Experiencer ? "體驗者頭盔" : "表演者頭盔";
            var source = roleSelector.Source switch
            {
                RoleSelector.RoleSource.BuiltInList => "角色來自內建清單",
                RoleSelector.RoleSource.ConfigFile => $"角色來自設定檔（這台不在內建清單，ID {ShortId()}）",
                RoleSelector.RoleSource.Menu => $"角色來自選單（這台不在內建清單，ID {ShortId()}）",
                _ => "",
            };

            _text = HudTextFactory.Create(
                cameraTransform,
                $"{title}\n<size=40%>{source}</size>",
                HudLayout.RoleBadge, _config.textHeight,
                role == Role.Experiencer ? ExperiencerColor : PerformerColor);
        }

        private static string ShortId()
        {
            var id = DeviceRoleMap.DeviceId;
            return id.Length > 8 ? id.Substring(0, 8) : id;
        }
    }
}
