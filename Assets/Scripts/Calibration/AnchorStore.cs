using System;
using System.IO;
using UnityEngine;

namespace NTT.Calibration
{
    /// <summary>
    /// 對應模式 B：「啟動時先嘗試載入上次存的本機錨點」。
    /// 這裡只存程式自己寫的狀態（上次校準成功的錨點 UUID），不是給人改的設定檔。
    /// </summary>
    public static class AnchorStore
    {
        [Serializable]
        private class Payload
        {
            public string uuid;
        }

        private const string FileName = "calibration_anchor.json";

        private static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static bool TryLoad(out Guid uuid)
        {
            uuid = Guid.Empty;

            try
            {
                if (!File.Exists(FilePath))
                {
                    return false;
                }

                var json = File.ReadAllText(FilePath);
                var payload = JsonUtility.FromJson<Payload>(json);
                if (payload == null || string.IsNullOrEmpty(payload.uuid))
                {
                    return false;
                }

                return Guid.TryParse(payload.uuid, out uuid);
            }
            catch (Exception e)
            {
                Debug.LogError($"讀取已存錨點失敗（{FilePath}）：{e.Message}");
                return false;
            }
        }

        public static void Save(Guid uuid)
        {
            try
            {
                var json = JsonUtility.ToJson(new Payload { uuid = uuid.ToString() });
                File.WriteAllText(FilePath, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"寫入已存錨點失敗（{FilePath}）：{e.Message}");
            }
        }

        public static void Clear()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    File.Delete(FilePath);
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"清除已存錨點失敗（{FilePath}）：{e.Message}");
            }
        }
    }
}
