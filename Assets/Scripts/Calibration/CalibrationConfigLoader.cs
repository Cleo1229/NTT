using System;
using System.IO;
using UnityEngine;

namespace NTT.Calibration
{
    /// <summary>設定檔放在 persistentDataPath，跟 NetworkConfigLoader 同一套做法。</summary>
    public static class CalibrationConfigLoader
    {
        private const string FileName = "calibration_config.json";

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static CalibrationConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath);
                    var config = JsonUtility.FromJson<CalibrationConfig>(json);
                    if (config != null)
                    {
                        return config;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"讀取校準設定檔失敗（{FilePath}），改用預設值：{e.Message}");
            }

            var defaultConfig = new CalibrationConfig();
            Save(defaultConfig);
            return defaultConfig;
        }

        public static void Save(CalibrationConfig config)
        {
            try
            {
                var json = JsonUtility.ToJson(config, true);
                File.WriteAllText(FilePath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"寫入校準設定檔失敗（{FilePath}）：{e.Message}");
            }
        }
    }
}
