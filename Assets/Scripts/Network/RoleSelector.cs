using System.Collections;
using NTT.Common;
using TMPro;
using UnityEngine;

namespace NTT.Network
{
    /// <summary>
    /// 對應 docs/04 第一節：啟動時決定角色。設定檔裡 role 不是 "ask" 就直接用那個角色；
    /// 是 "ask"（開發期）才跳出選單，捏右手食指 = 體驗者、捏左手食指 = 表演者。
    /// 這個選單只是開發用的,演出前把設定檔的 role 固定下來就不會出現。
    /// </summary>
    public sealed class RoleSelector : MonoBehaviour
    {
        [Tooltip("選完角色後呼叫 StartWithRole 的對象。")]
        [SerializeField] private NetworkClient networkClient;

        [Tooltip("選單文字要掛在哪個攝影機下面，通常是 CenterEyeAnchor。")]
        [SerializeField] private Transform cameraTransform;

        [Tooltip("捏合判定用的右手 OVRHand（捏右手食指 = 體驗者）。")]
        [SerializeField] private OVRHand rightHand;

        [Tooltip("捏合判定用的左手 OVRHand（捏左手食指 = 表演者）。")]
        [SerializeField] private OVRHand leftHand;

        [Tooltip("食指要捏著不放幾秒才算選定。")]
        [SerializeField] private float pinchHoldSeconds = 0.3f;

        [Tooltip("捏合中途短暫斷開（手指互相遮擋造成的追蹤雜訊）可以容忍幾秒不整個重算，提升觸發穩定度。")]
        [SerializeField] private float pinchGraceSeconds = 0.15f;

        [Tooltip("選單文字每一行的世界座標高度（公尺）。")]
        [SerializeField] private float hudTextHeight = 0.04f;

        public enum RoleSource
        {
            None,
            BuiltInList, // Resources/device_roles.json（依這台頭盔的裝置 ID）
            ConfigFile,  // network_config.json 的 role
            Menu,        // 開發用選單
        }

        /// <summary>角色是從哪裡決定的（給演出前的角色大字顯示用）。</summary>
        public RoleSource Source { get; private set; }

        private TextMeshPro _instructionText;

        private void Start()
        {
            var config = NetworkConfigLoader.Load();
            DeviceRoleMap.WriteDeviceIdFile();

            // 內建清單優先：頭盔重裝、設定檔被刪掉也不會拿錯角色；不在清單裡的頭盔（開發機、備用機）才看設定檔
            if (DeviceRoleMap.TryGetRole(out var listedRole))
            {
                Source = RoleSource.BuiltInList;
                Begin(config, listedRole);
                return;
            }

            if (RoleExtensions.TryParse(config.role, out var fixedRole))
            {
                Source = RoleSource.ConfigFile;
                Begin(config, fixedRole);
                return;
            }

            ShowMenu(config);
        }

        private void ShowMenu(NetworkConfig config)
        {
            _instructionText = HudTextFactory.Create(
                cameraTransform,
                "選擇角色\n捏右手食指 = 體驗者\n捏左手食指 = 表演者",
                HudLayout.RoleMenu, hudTextHeight, Color.white);

            StartCoroutine(WaitForPinch(config));
        }

        private IEnumerator WaitForPinch(NetworkConfig config)
        {
            var rightTracker = new PinchHoldTracker(pinchHoldSeconds, pinchGraceSeconds);
            var leftTracker = new PinchHoldTracker(pinchHoldSeconds, pinchGraceSeconds);

            while (true)
            {
                // 手勢追蹤的捏合要讀 OVRHand.GetFingerIsPinching，不是 OVRInput 的按鍵 API——
                // 後者是給控制器用的，純手勢模式下不會對應到食指捏合，之前這裡用錯了。
                var rightPinch = rightHand != null && rightHand.GetFingerIsPinching(OVRHand.HandFinger.Index);
                var leftPinch = leftHand != null && leftHand.GetFingerIsPinching(OVRHand.HandFinger.Index);

                if (rightTracker.Update(rightPinch, Time.unscaledDeltaTime))
                {
                    Commit(config, Role.Experiencer);
                    yield break;
                }

                if (leftTracker.Update(leftPinch, Time.unscaledDeltaTime))
                {
                    Commit(config, Role.Performer);
                    yield break;
                }

                yield return null;
            }
        }

        private void Commit(NetworkConfig config, Role role)
        {
            if (_instructionText != null)
            {
                Destroy(_instructionText.gameObject);
            }

            Source = RoleSource.Menu;
            Begin(config, role);
        }

        private void Begin(NetworkConfig config, Role role)
        {
            networkClient.StartWithRole(config, role);
        }
    }
}
