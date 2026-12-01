using System;
using System.IO;
using UnityEngine;

namespace NTT.Network
{
    [Serializable]
    public class DeviceRoleEntry
    {
        // SystemInfo.deviceUniqueIdentifier（Android 上是 ANDROID_ID，同一台頭盔＋同一把簽章 keystore 永遠一樣）
        public string id = "";
        public string role = "";
        public string note = ""; // 給人看的備註（頭盔序號、貼紙編號），程式不讀
    }

    [Serializable]
    public class DeviceRoleList
    {
        public DeviceRoleEntry[] devices = Array.Empty<DeviceRoleEntry>();
    }

    /// <summary>
    /// 內建在 build 裡的「哪台頭盔是哪個角色」清單（Assets/Resources/device_roles.json），
    /// 讓頭盔重裝、設定檔被刪掉也不會拿錯角色或跳出選單。
    /// Quest 不開放 App 讀頭盔序號，所以用 deviceUniqueIdentifier：啟動時寫到
    /// persistentDataPath/device_id.txt，抓下來貼進清單。換了簽章 keystore 這個值會變（doc/07）。
    /// </summary>
    public static class DeviceRoleMap
    {
        private const string ResourceName = "device_roles";
        private const string DeviceIdFileName = "device_id.txt";

        public static string DeviceId => SystemInfo.deviceUniqueIdentifier;

        public static bool TryGetRole(out Role role)
        {
            role = default;
            var asset = Resources.Load<TextAsset>(ResourceName);
            if (asset == null)
            {
                return false;
            }

            DeviceRoleList list;
            try
            {
                list = JsonUtility.FromJson<DeviceRoleList>(asset.text);
            }
            catch (Exception e)
            {
                Debug.LogError($"讀取內建角色清單失敗（Resources/{ResourceName}.json）：{e.Message}");
                return false;
            }

            if (list?.devices == null)
            {
                return false;
            }

            var id = DeviceId;
            foreach (var entry in list.devices)
            {
                if (entry != null && entry.id == id && RoleExtensions.TryParse(entry.role, out role))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>把這台的 ID 寫成檔案，讓人用 Developer Hub／adb 抓下來填進清單。</summary>
        public static void WriteDeviceIdFile()
        {
            try
            {
                File.WriteAllText(Path.Combine(Application.persistentDataPath, DeviceIdFileName), DeviceId);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"寫入 {DeviceIdFileName} 失敗：{e.Message}");
            }
        }
    }
}
