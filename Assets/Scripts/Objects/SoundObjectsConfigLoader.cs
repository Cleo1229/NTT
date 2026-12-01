using System;
using System.IO;
using UnityEngine;

namespace NTT.Objects
{
    /// <summary>設定檔放在 persistentDataPath，跟專案其他 *ConfigLoader 同一套做法。</summary>
    public static class SoundObjectsConfigLoader
    {
        private const string FileName = "sound_objects_config.json";

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static SoundObjectsConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var config = JsonUtility.FromJson<SoundObjectsConfig>(json);
                    if (config != null)
                    {
                        return config;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"讀取聲音物件設定檔失敗（{FilePath}），改用預設值：{e.Message}");
            }

            var defaultConfig = new SoundObjectsConfig();
            Save(defaultConfig);
            return defaultConfig;
        }

        public static void Save(SoundObjectsConfig config)
        {
            try
            {
                var json = JsonUtility.ToJson(config, true);
                File.WriteAllText(FilePath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"寫入聲音物件設定檔失敗（{FilePath}）：{e.Message}");
            }
        }
    }
}
