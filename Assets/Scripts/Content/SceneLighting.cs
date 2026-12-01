using System;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class SceneLightingConfig
    {
        // 使用者指示（2026-11-15）：CUE2→3 平行光直接關掉（這時亮的是聲音物件下面的點光源，SoundObjectsController），
        // CUE5 開頭平行光淡入回原本亮度。offCue 到 fadeInCue 之前都是關的；CUE0–2 與 CUE5 之後是原本亮度
        public int offCue = 3;
        public int fadeInCue = 5;
        public float fadeInStartSeconds = 0f;
        public float fadeInSeconds = 8f;

        // 使用者指示（2026-11-15）：平行光變暗時整個環境（Lighting 設定的環境光＋反射）也一起壓暗。
        // 平行光全關時環境光剩這個比例（1 = 不壓暗），中間跟著平行光的淡入一起變
        public float ambientWhenOff = 0.25f;
        public float reflectionWhenOff = 0.25f;
    }

    /// <summary>
    /// 平行光（場景的 DirectionalLight）依 CUE 開關／淡入。每幀依目前 CUE＋已過時間重算，跳段、重置都對。
    /// 原本亮度取場景裡設定的值（啟動時記下）。
    /// </summary>
    public sealed class SceneLighting : MonoBehaviour
    {
        public const string ConfigFileName = "scene_lighting_config.json";

        [SerializeField] private CueClock cueClock;

        [Tooltip("要控制的平行光（Show 場景的 DirectionalLight）。")]
        [SerializeField] private Light directionalLight;

        /// <summary>目前平行光亮度比例 0–1（給之後美術綁其他效果用）。</summary>
        public float Weight { get; private set; } = 1f;

        private SceneLightingConfig _config;
        private float _baseIntensity;
        private UnityEngine.Rendering.SphericalHarmonicsL2 _baseAmbientProbe;
        private float _baseReflection;
        private float _appliedAmbient = -1f;

        private void Start()
        {
            _config = ContentConfigLoader.Load<SceneLightingConfig>(ConfigFileName);
            if (directionalLight != null)
            {
                _baseIntensity = directionalLight.intensity;
            }

            // 環境光（Skybox 模式）實際用的是 ambientProbe，直接縮放它才會在執行時生效
            _baseAmbientProbe = RenderSettings.ambientProbe;
            _baseReflection = RenderSettings.reflectionIntensity;
        }

        private void OnDestroy()
        {
            // Editor 結束 Play Mode 時還原（RenderSettings 是場景設定，不還原會留在編輯器裡）
            if (_appliedAmbient >= 0f)
            {
                RenderSettings.ambientProbe = _baseAmbientProbe;
                RenderSettings.reflectionIntensity = _baseReflection;
            }
        }

        private void Update()
        {
            if (directionalLight == null || _config == null)
            {
                return;
            }

            var cue = cueClock != null && cueClock.HasCue ? cueClock.CurrentCue : -1;
            float weight;
            if (cue < _config.offCue)
            {
                weight = 1f;
            }
            else if (cue < _config.fadeInCue)
            {
                weight = 0f;
            }
            else if (cue == _config.fadeInCue)
            {
                weight = Mathf.SmoothStep(0f, 1f, cueClock.Progress(_config.fadeInStartSeconds, _config.fadeInSeconds));
            }
            else
            {
                weight = 1f;
            }

            Weight = weight;
            directionalLight.intensity = _baseIntensity * weight;
            var ambient = Mathf.Lerp(_config.ambientWhenOff, 1f, weight);
            if (!Mathf.Approximately(ambient, _appliedAmbient))
            {
                _appliedAmbient = ambient;
                RenderSettings.ambientProbe = _baseAmbientProbe * ambient;
                RenderSettings.reflectionIntensity = _baseReflection * Mathf.Lerp(_config.reflectionWhenOff, 1f, weight);
            }

            var on = weight > 0.001f;
            if (directionalLight.enabled != on)
            {
                directionalLight.enabled = on;
            }
        }
    }
}
