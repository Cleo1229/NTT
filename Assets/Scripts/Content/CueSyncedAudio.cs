using System;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    /// <summary>有聲音在播的內容模組（給 OrganicWaveDriver 判斷「有聲音時空間蠕動」用）。</summary>
    public interface IContentSound
    {
        bool IsSoundPlaying { get; }
    }

    [Serializable]
    public class CueAudioConfig
    {
        // 聲音播放位置（doc/06 第五節第 1 點，待確認）："headset" = 頭盔本機播；"speaker" = 由 Max 送喇叭，頭盔不播
        public string playbackLocation = "headset";

        // 在哪些角色的頭盔上播（playbackLocation = "headset" 時才有用）。
        // 盤點確認：體驗者聽得到的聲音表演者也要聽到；兩台都依 CUE 時間對齊播放，所以是同步的
        public string[] playOnRoles = { "experiencer", "performer" };

        public float volume = 1f;

        // 現場換聲音（不用重新 build）：頭盔 audio/ 資料夾裡這個檔名（.wav／.ogg／.mp3）存在就用它（ExternalAudio）。空字串 = 只用內建的
        public string overrideFile = "";

        // 播放位置跟 CUE 時間差超過這麼多秒就跳過去對齊（中途跳段、卡頓）
        public float resyncThresholdSeconds = 0.3f;

        public bool PlaysOn(Role role) =>
            playbackLocation == "headset" && Array.IndexOf(playOnRoles, role.ToWireString()) >= 0;
    }

    /// <summary>跟 Unity AudioSource 一樣的距離衰減，給「照體驗者聽到的音量播」的表演者頭盔自己算。</summary>
    public static class AudioRolloff
    {
        // minDistance 以內 1；logarithmic = minDistance / 距離；linear = min→max 從 1 線性降到 0；max 以外不再變化
        public static float Attenuation(string rolloff, float minDistance, float maxDistance, float distance)
        {
            var min = Mathf.Max(minDistance, 0.01f);
            var max = Mathf.Max(maxDistance, min);
            var d = Mathf.Clamp(distance, min, max);
            return rolloff == "linear" ? 1f - Mathf.InverseLerp(min, max, d) : min / d;
        }
    }

    /// <summary>
    /// 跟 CUE 時間對齊播放的一個 AudioSource：給定「現在應該播到第幾秒」，
    /// 沒在播就從那裡開始、偏差太大就跳過去、超出長度或不該播就停。中途進入/跳段都從正確位置開始。
    /// </summary>
    public sealed class CueSyncedAudio
    {
        public AudioSource Source { get; }

        private readonly float _resyncThreshold;

        public CueSyncedAudio(Transform parent, string name, AudioClip clip, float resyncThresholdSeconds, float spatialBlend = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Source = go.AddComponent<AudioSource>();
            Source.clip = clip;
            Source.playOnAwake = false;
            Source.loop = false;
            Source.spatialBlend = spatialBlend;
            _resyncThreshold = resyncThresholdSeconds;
        }

        public bool IsPlaying => Source.isPlaying;

        /// <summary>換成另一軌聲音（ExternalAudio 載入外部檔案後呼叫）；下一次 Update 會從正確的 CUE 時間重新開始播。</summary>
        public void ReplaceClip(AudioClip clip)
        {
            Source.Stop();
            Source.clip = clip;
        }

        /// <summary>循環播放：clipTime 超過長度就從頭接（AudioSource 本身 loop，接縫不會有空隙）。</summary>
        public bool Loop
        {
            get => Source.loop;
            set => Source.loop = value;
        }

        public void Update(bool shouldPlay, float clipTime, float volume)
        {
            Source.volume = Mathf.Clamp01(volume);
            var clip = Source.clip;
            if (Source.loop && clip != null && clip.length > 0f && clipTime >= 0f)
            {
                clipTime %= clip.length;
            }

            var inRange = clip != null && clipTime >= 0f && clipTime < clip.length;

            if (!shouldPlay || !inRange)
            {
                if (Source.isPlaying)
                {
                    Source.Stop();
                }

                return;
            }

            if (!Source.isPlaying)
            {
                Source.time = clipTime;
                Source.Play();
            }
            else if (Drift(Source.time, clipTime, clip.length) > _resyncThreshold)
            {
                Source.time = clipTime;
            }
        }

        // 循環時繞一圈算差距（接縫兩側 133.9 秒和 0.1 秒其實只差 0.2 秒）
        private float Drift(float a, float b, float length)
        {
            var d = Mathf.Abs(a - b);
            return Source.loop ? Mathf.Min(d, length - d) : d;
        }
    }
}
