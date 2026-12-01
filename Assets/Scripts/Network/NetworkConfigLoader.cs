using System;
using System.IO;
using UnityEngine;

namespace NTT.Network
{
    /// <summary>
    /// 設定檔放在 persistentDataPath（裝置上可透過 adb 或檔案管理器直接改，不用重新 build）。
    /// 第一次啟動找不到檔案就建立一份預設值。
    /// </summary>
    public static class NetworkConfigLoader
    {
        private const string FileName = "network_config.json";

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static NetworkConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var config = JsonUtility.FromJson<NetworkConfig>(json);
                    if (config != null)
                    {
                        return config;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"讀取網路設定檔失敗（{FilePath}），改用預設值：{e.Message}");
            }

            var defaultConfig = new NetworkConfig();
            Save(defaultConfig);
            return defaultConfig;
        }

        public static void Save(NetworkConfig config)
        {
            try
            {
                var json = JsonUtility.ToJson(config, true);
                File.WriteAllText(FilePath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"寫入網路設定檔失敗（{FilePath}）：{e.Message}");
            }
        }
    }
}
