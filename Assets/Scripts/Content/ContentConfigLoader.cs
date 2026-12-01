using System;
using System.IO;
using UnityEngine;

namespace NTT.Content
{
    /// <summary>
    /// 內容層各模組的設定檔讀寫，做法跟系統模組的 *ConfigLoader 一樣（persistentDataPath 下的 JSON,
    /// 不存在就寫一份預設值出來，現場直接改檔案調數值），只是寫成泛型免得每個內容模組各抄一份。
    /// </summary>
    public static class ContentConfigLoader
    {
        public static string GetPath(string fileName) => Path.Combine(Application.persistentDataPath, fileName);

        public static T Load<T>(string fileName) where T : class, new()
        {
            var path = GetPath(fileName);
            try
            {
                if (File.Exists(path))
                {
                    var config = JsonUtility.FromJson<T>(File.ReadAllText(path));
                    if (config != null)
                    {
                        return config;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"讀取設定檔失敗（{path}），改用預設值：{e.Message}");
            }

            var defaultConfig = new T();
            Save(fileName, defaultConfig);
            return defaultConfig;
        }

        public static void Save<T>(string fileName, T config)
        {
            var path = GetPath(fileName);
            try
            {
                File.WriteAllText(path, JsonUtility.ToJson(config, true));
            }
            catch (Exception e)
            {
                Debug.LogError($"寫入設定檔失敗（{path}）：{e.Message}");
            }
        }
    }
}
