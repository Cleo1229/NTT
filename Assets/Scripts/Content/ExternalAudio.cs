using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace NTT.Content
{
    /// <summary>
    /// 現場換聲音不用重新 build：頭盔 persistentDataPath/audio/ 裡有「指定檔名.wav／.ogg／.mp3」，
    /// 啟動時就載入並取代 build 裡內建的那一軌；沒有就照用內建的。檔名在各內容模組的設定檔（doc/07）。
    /// 載入結果寫到 audio/_status.txt（長度、聲道），遠端也能確認有沒有換成功。
    /// </summary>
    public static class ExternalAudio
    {
        public const string FolderName = "audio";
        private const string StatusFileName = "_status.txt";
        private const string ReadmeFileName = "README.txt";

        private static readonly (string Extension, AudioType Type)[] Formats =
        {
            (".wav", AudioType.WAV),
            (".ogg", AudioType.OGGVORBIS),
            (".mp3", AudioType.MPEG),
        };

        private static bool _statusStarted;

        public static string FolderPath => Path.Combine(Application.persistentDataPath, FolderName);

        /// <summary>找到 audio/&lt;baseName&gt;.(wav|ogg|mp3) 就非同步載入，載完換掉 target 的聲音。</summary>
        public static void TryOverride(MonoBehaviour host, CueSyncedAudio target, string baseName) =>
            TryOverride(host, baseName, target.ReplaceClip);

        /// <summary>找到 audio/&lt;baseName&gt;.(wav|ogg|mp3) 就非同步載入，載完把聲音交給 onLoaded。</summary>
        public static void TryOverride(MonoBehaviour host, string baseName, Action<AudioClip> onLoaded)
        {
            if (string.IsNullOrWhiteSpace(baseName))
            {
                return;
            }

            EnsureFolder();
            foreach (var (extension, type) in Formats)
            {
                var path = Path.Combine(FolderPath, baseName + extension);
                if (File.Exists(path))
                {
                    host.StartCoroutine(Load(path, type, baseName, onLoaded));
                    return;
                }
            }

            WriteStatus($"{baseName}：沒有外部檔案，用 build 內建的");
        }

        private static IEnumerator Load(string path, AudioType type, string baseName, Action<AudioClip> onLoaded)
        {
            using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type);
            // wav 直接解成 PCM（跳段對時最穩）；ogg/mp3 保持壓縮在記憶體裡，長音檔才不會吃掉太多記憶體
            ((DownloadHandlerAudioClip)request.downloadHandler).compressed = type != AudioType.WAV;
            yield return request.SendWebRequest();

            var fileName = Path.GetFileName(path);
            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"外部聲音 {fileName} 載入失敗：{request.error}");
                WriteStatus($"{baseName}：{fileName} 載入失敗（{request.error}），改用 build 內建的");
                yield break;
            }

            var clip = DownloadHandlerAudioClip.GetContent(request);
            if (clip == null || clip.length <= 0f)
            {
                WriteStatus($"{baseName}：{fileName} 讀不出聲音（格式不支援？），改用 build 內建的");
                yield break;
            }

            clip.name = fileName;
            onLoaded(clip);
            Debug.Log($"外部聲音 {fileName} 已載入（{clip.length:F1} 秒、{clip.channels} 聲道）");
            WriteStatus($"{baseName}：已換成 {fileName}（{clip.length:F1} 秒、{clip.channels} 聲道、{clip.frequency} Hz）");
        }

        private static void EnsureFolder()
        {
            try
            {
                Directory.CreateDirectory(FolderPath);
                var readme = Path.Combine(FolderPath, ReadmeFileName);
                if (!File.Exists(readme))
                {
                    File.WriteAllText(readme,
                        "把要換的聲音放在這個資料夾，檔名照下面取（.wav／.ogg／.mp3 都可以），App 完全關掉再開就會換上。\n" +
                        "刪掉檔案 = 回到 build 內建的聲音。換完看 _status.txt 確認有沒有載入成功。\n\n" +
                        "cue0_amb_crowd       CUE0 人群說話聲（跟體驗者雙手開合）\n" +
                        "cue1_ambient_head    CUE1 表演者身上的聲音：頭\n" +
                        "cue1_ambient_waist   CUE1 表演者身上的聲音：腰\n" +
                        "cue1_ambient_feet    CUE1 表演者身上的聲音：腳\n" +
                        "cue1_amb_womb        CUE1–2 amb\n" +
                        "scene2_01～scene2_12 CUE3 物件輪替聲音（兩位數編號）\n" +
                        "cue3_amb_underwater  CUE3–5 amb（頭在海面下）\n" +
                        "cue3_amb_raindrop    CUE3–5 amb（頭在海面上）\n" +
                        "cue4_boss            CUE4 Boss\n\n" +
                        "聲音長度跟 CUE 長度要對得上：CUE 長度在 Server 的 config.json → cues → duration。\n");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"建立外部聲音資料夾失敗：{e.Message}");
            }
        }

        private static void WriteStatus(string line)
        {
            try
            {
                var path = Path.Combine(FolderPath, StatusFileName);
                var text = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {line}\n";
                // 每次 App 啟動重寫一次，只留這次的結果
                if (_statusStarted)
                {
                    File.AppendAllText(path, text);
                }
                else
                {
                    File.WriteAllText(path, text);
                    _statusStarted = true;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"寫入 {StatusFileName} 失敗：{e.Message}");
            }
        }
    }
}
