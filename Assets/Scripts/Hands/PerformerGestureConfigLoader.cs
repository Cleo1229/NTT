using System;
using System.IO;
using UnityEngine;

namespace NTT.Hands
{
    /// <summary>設定檔放在 persistentDataPath，跟專案其他 *ConfigLoader 同一套做法。</summary>
    public static class PerformerGestureConfigLoader
    {
        private const string FileName = "performer_gesture_config.json";

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static PerformerGestureConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var config = JsonUtility.FromJson<PerformerGestureConfig>(json);
                    if (config != null)
                    {
                        return config;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"讀取表演者手勢設定檔失敗（{FilePath}），改用預設值：{e.Message}");
            }

            var defaultConfig = new PerformerGestureConfig();
            Save(defaultConfig);
            return defaultConfig;
        }

        public static void Save(PerformerGestureConfig config)
        {
            try
            {
                var json = JsonUtility.ToJson(config, true);
                File.WriteAllText(FilePath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"寫入表演者手勢設定檔失敗（{FilePath}）：{e.Message}");
            }
        }
    }
}
