using System;
using System.IO;
using UnityEngine;

namespace NTT.Hands
{
    /// <summary>設定檔放在 persistentDataPath，跟 NetworkConfigLoader/CalibrationConfigLoader 同一套做法。</summary>
    public static class HandsOpenCloseConfigLoader
    {
        private const string FileName = "hands_open_close_config.json";

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static HandsOpenCloseConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var config = JsonUtility.FromJson<HandsOpenCloseConfig>(json);
                    if (config != null)
                    {
                        return config;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"讀取雙手開合設定檔失敗（{FilePath}），改用預設值：{e.Message}");
            }

            var defaultConfig = new HandsOpenCloseConfig();
            Save(defaultConfig);
            return defaultConfig;
        }

        public static void Save(HandsOpenCloseConfig config)
        {
            try
            {
                var json = JsonUtility.ToJson(config, true);
                File.WriteAllText(FilePath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"寫入雙手開合設定檔失敗（{FilePath}）：{e.Message}");
            }
        }
    }
}
