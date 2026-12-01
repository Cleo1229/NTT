using System;
using System.Reflection;
using NTT.Calibration;
using UnityEditor;
using UnityEngine;

namespace NTT.EditorTools
{
    /// <summary>
    /// 開發用：只有一台頭盔時，讓 Unity Editor（Play Mode）假裝成另一台頭盔看對方。
    /// Editor 沒辦法掃 QR code 校準，這個選單直接把校準標成完成、錨點放在世界原點，
    /// 收到的 /remote/pose、/remote/body 才會顯示（系統模組在校準完成前不顯示對方）。
    /// 只在 Editor 存在，不會進 build；不改 CalibrationService 本身。
    /// </summary>
    public static class DevFakeCalibration
    {
        [MenuItem("NTT/開發/假校準（錨點＝世界原點，Play Mode 用）")]
        private static void FakeCalibrate()
        {
            if (!Application.isPlaying)
            {
                EditorUtility.DisplayDialog("假校準", "請先進入 Play Mode。", "OK");
                return;
            }

            var calibration = UnityEngine.Object.FindFirstObjectByType<CalibrationService>();
            if (calibration == null)
            {
                Debug.LogError("場景裡找不到 CalibrationService。");
                return;
            }

            var type = typeof(CalibrationService);
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var stateField = type.GetField("_state", flags);
            stateField.SetValue(calibration, Enum.Parse(stateField.FieldType, "Done"));
            var anchor = new GameObject("DevFakeAnchor").transform;
            type.GetProperty("AnchorTransform").SetValue(calibration, anchor);
            Debug.Log("[DevFakeCalibration] 已標成校準完成，錨點在世界原點。");
        }
    }
}
