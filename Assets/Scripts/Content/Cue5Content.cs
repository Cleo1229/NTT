using System;
using System.Collections.Generic;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class Cue5Config
    {
        // 繭縮小：從 CUE5 第幾秒開始、花幾秒縮完（跟 CUE5 長度一樣；2026-11-23 CUE5 41 → 20 秒，
        // 欄位改名 shrinkSeconds → shrinkDurationSeconds，頭盔上舊設定檔的 41 不會蓋過來），縮到水平寬度幾公尺（doc/06：2×2m）。
        // 長滿時的水平寬度（實測約 4.85m），用來換算縮放比例。以繭底部中心為基準縮，繭留在原地。
        public float shrinkStartSeconds = 0f;
        public float shrinkDurationSeconds = 20f;
        public float targetFootprintMeters = 2f;
        public float fullFootprintMeters = 4.91f;

        // 溶出破洞：從第幾秒開始、花幾秒，最後停在多少可見度（1 = 沒有洞，越小洞越多；0.4–0.7 之間洞最明顯）
        public float holesStartSeconds = 5f;
        public float holesSeconds = 25f;
        // 破洞時間跟著 CUE5 長度等比例縮（2026-11-23：CUE5 縮成 20 秒，原本 5＋25 秒是照 41 秒排的）：
        // 實際用的秒數＝上面兩個 × holesTimeScale（新欄位，舊設定檔沒有就用預設）
        public float holesTimeScale = 20f / 41f;
        public float holesFinalReveal = 0.4f; // 使用者指示（2026-11-15）：破大一點（原本 0.55）
        public float holesNoiseScale = 1.5f;
        // 換成水波紋噪聲貼圖（Cue5Content.holesNoiseTexture 有指定）時改用這個重複次數（每公尺；0.3 ≈ 一個波紋約 20cm，
        // 繭有很多層布條，洞太小從外面看不出來）。holesNoiseScale 只在沒指定貼圖時用
        public float holesNoiseTextureScale = 0.3f;
        public float holesEdgeWidth = 0.03f;
        public Color holesEdgeColor = new(1.5f, 1.5f, 1.5f, 1f);

        // 繭在這些 CUE 換成 NTT/Dissolve 材質（波動、破洞、溶解消失都靠它），其他時候用回美術原本的 URP/Lit 材質
        public int[] dissolveMaterialCues = { 2, 3, 4, 5, 6, 7, 8 };

        // 繭受光照影響的程度（0 = 不受光照、只顯示文字貼圖本身的顏色，使用者指示；1 = 完整打光）
        public float lightingAmount = 1f; // 使用者指示（2026-11-15）：繭受光照（原本 0 = 不受光）

        // 文字繭表面的波動（頂點沿法線做會移動的正弦波）：只在 CUE2 生長時，CUE3 開頭慢慢淡掉（使用者指示：
        // CUE2→3 之後不要再波動，也不要直接切掉）。振幅（公尺，0 = 不波動）、每公尺幾個波、速度
        public int[] fullWaveCues = { 2 };
        public int waveFadeOutCue = 3;
        public float waveFadeOutSeconds = 6f;
        public float waveAmplitude = 0.04f;
        public float waveFrequency = 2.5f;
        public float waveSpeed = 1.2f;

        // 波動淡掉後，整個繭像呼吸一樣慢慢放大縮小（使用者指示）：這些 CUE 呼吸，
        // 在 breathFadeInCue 開頭跟著波動淡出同時慢慢加入。幅度（比例，0.03 = 大小 ±3%）、一次呼吸幾秒
        public int[] breathCues = { 3, 4, 5, 6, 7, 8 };
        public int breathFadeInCue = 3;
        public float breathFadeInSeconds = 6f;
        public float breathAmplitude = 0.03f;
        public float breathPeriodSeconds = 12f; // 使用者指示：原本 6 秒太快，改成 0.5 倍速

        // 這些 CUE 維持縮小、有洞的最終狀態（CUE6→7 SCENE3 的小繭、CUE7→8 關掉一切）
        public int[] heldCues = { 6, 7 };

        // 合掌後繭溶解消失：體驗者合掌 = Server 推進到 CUE8，所以在 CUE8 開頭溶解（doc/06 CUE7→8）。
        // 從第幾秒開始、花幾秒從有洞的狀態溶到完全消失
        public int fadeOutCue = 8;
        public float fadeOutStartSeconds = 0f;
        public float fadeOutSeconds = 4f;
    }

    /// <summary>
    /// CUE5→6 繭溶解（doc/06 第三節）：文字繭縮小到水平寬 2m（盤點確認），並用 NTT/Dissolve 溶出破洞，
    /// CUE6、CUE7 維持縮小有洞的小繭；CUE8 開頭（體驗者合掌後）溶解消失。兩種角色都看得到。CUE5 沒有聲音。
    /// 破洞用的溶解材質是執行時依繭原本每個材質的文字貼圖複製出來的（不動材質檔）。
    /// 同一份材質也負責繭的波動，所以從 CUE2 繭開始生長就換上（dissolveMaterialCues），其他時候用回美術原本的 URP/Lit 材質。
    /// 波動只在 CUE2，CUE3 開頭淡掉，同時整個繭開始「呼吸」（整體緩慢放大縮小，疊在縮小動畫上）。
    /// </summary>
    public sealed class Cue5Content : MonoBehaviour
    {
        public const string ConfigFileName = "cue5_config.json";
        private const int Cue = 5;

        [SerializeField] private CueClock cueClock;
        [SerializeField] private Cue2Content cocoonOwner;

        [Tooltip("繭用的溶解材質樣板（NTT/Dissolve，已設好噪聲貼圖）。")]
        [SerializeField] private Material dissolveTemplate;

        [Tooltip("繭溶解（破洞、CUE8 消失）用的噪聲貼圖（使用者指示：有漸層的水波紋，Assets/Content/Textures/Cocoon_Ripple_Noise.png）；空的話用樣板材質原本的噪聲。樣板材質手部模型也在用，所以只在這裡換。")]
        [SerializeField] private Texture2D holesNoiseTexture;

        /// <summary>目前的縮小進度 0–1、破洞進度 0–1、消失進度 0–1（給之後美術綁其他效果用）。</summary>
        public float ShrinkProgress { get; private set; }
        public float HolesProgress { get; private set; }
        public float FadeOutProgress { get; private set; }

        /// <summary>CUE8 的溶解消失是否完成（Passthrough 要等這個完成才回來）。</summary>
        public bool FadeOutComplete => FadeOutProgress >= 1f;

        /// <summary>繭在 CUE8 第幾秒溶解完（設定檔還沒讀到前用預設值）。</summary>
        public float FadeOutEndSeconds => FadeOutStartSeconds + (_config ?? new Cue5Config()).fadeOutSeconds;

        /// <summary>繭在 CUE8 第幾秒開始溶解（含 CUE8 開頭分身放大的延後，Cue8Timing）。</summary>
        public float FadeOutStartSeconds
        {
            get
            {
                var c = _config ?? new Cue5Config();
                return c.fadeOutStartSeconds + Cue8Timing.DelayFor(c.fadeOutCue);
            }
        }

        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int WaveAmplitudeId = Shader.PropertyToID("_WaveAmplitude");

        /// <summary>目前表面波動強度 0–1、呼吸強度 0–1。</summary>
        public float WaveWeight { get; private set; }
        public float BreathWeight { get; private set; }

        private Cue5Config _config;
        private Renderer[] _renderers;
        private Material[][] _originalMaterials;
        private Material[][] _dissolveMaterials;
        private readonly List<Material> _createdMaterials = new();
        private bool _usingDissolve;

        private void Start()
        {
            _config = ContentConfigLoader.Load<Cue5Config>(ConfigFileName);
        }

        private void OnDestroy()
        {
            foreach (var m in _createdMaterials)
            {
                Destroy(m);
            }
        }

        private void Update()
        {
            if (cocoonOwner == null || cocoonOwner.Cocoon == null)
            {
                return;
            }

            var cue = cueClock.CurrentCue;
            var active = cueClock.HasCue && cue == Cue;
            var held = cueClock.HasCue && Array.IndexOf(_config.heldCues, cue) >= 0;
            var fadingOut = cueClock.HasCue && cue == _config.fadeOutCue;
            FadeOutProgress = fadingOut ? cueClock.Progress(FadeOutStartSeconds, _config.fadeOutSeconds) : 0f;

            if (active)
            {
                ShrinkProgress = cueClock.Progress(_config.shrinkStartSeconds, _config.shrinkDurationSeconds);
                HolesProgress = cueClock.Progress(_config.holesStartSeconds * _config.holesTimeScale,
                    _config.holesSeconds * _config.holesTimeScale);
            }
            else if (held || fadingOut)
            {
                ShrinkProgress = 1f;
                HolesProgress = 1f;
            }
            else
            {
                ShrinkProgress = 0f;
                HolesProgress = 0f;
            }

            var targetScale = _config.fullFootprintMeters > 0f ? _config.targetFootprintMeters / _config.fullFootprintMeters : 1f;
            // 表面波動：CUE2 全開，CUE3 開頭淡掉；呼吸：CUE3 開頭跟著淡入（中途跳段時依 CUE 已過時間算，不會突然跳）
            WaveWeight = !cueClock.HasCue ? 0f
                : Array.IndexOf(_config.fullWaveCues, cue) >= 0 ? 1f
                : cue == _config.waveFadeOutCue ? 1f - Smooth(cueClock.Progress(0f, _config.waveFadeOutSeconds))
                : 0f;
            BreathWeight = !cueClock.HasCue || Array.IndexOf(_config.breathCues, cue) < 0 ? 0f
                : cue == _config.breathFadeInCue ? Smooth(cueClock.Progress(0f, _config.breathFadeInSeconds))
                : 1f;

            // 呼吸用連續的時間當相位，換 CUE 時不會跳
            var breath = _config.breathPeriodSeconds > 0f
                ? 1f + BreathWeight * _config.breathAmplitude * Mathf.Sin(Time.time * 2f * Mathf.PI / _config.breathPeriodSeconds)
                : 1f;
            cocoonOwner.ScaleMultiplier = Mathf.Lerp(1f, targetScale, Smooth(ShrinkProgress)) * breath;

            var useDissolve = cueClock.HasCue && Array.IndexOf(_config.dissolveMaterialCues, cue) >= 0;
            SetDissolveMaterials(active || held || fadingOut || useDissolve);
            if (_usingDissolve)
            {
                var reveal = Mathf.Lerp(1f, _config.holesFinalReveal, Smooth(HolesProgress));
                reveal = Mathf.Lerp(reveal, 0f, Smooth(FadeOutProgress));
                var amplitude = _config.waveAmplitude * WaveWeight;
                foreach (var mats in _dissolveMaterials)
                {
                    foreach (var m in mats)
                    {
                        m.SetFloat(RevealId, reveal);
                        m.SetFloat(WaveAmplitudeId, amplitude);
                    }
                }
            }
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);

        private void SetDissolveMaterials(bool useDissolve)
        {
            if (useDissolve == _usingDissolve)
            {
                return;
            }

            if (_renderers == null)
            {
                BuildMaterials();
            }

            for (var i = 0; i < _renderers.Length; i++)
            {
                _renderers[i].sharedMaterials = useDissolve ? _dissolveMaterials[i] : _originalMaterials[i];
            }

            _usingDissolve = useDissolve;
        }

        private void BuildMaterials()
        {
            _renderers = cocoonOwner.Cocoon.GetComponentsInChildren<Renderer>(true);
            _originalMaterials = new Material[_renderers.Length][];
            _dissolveMaterials = new Material[_renderers.Length][];
            var cache = new Dictionary<Material, Material>();

            for (var i = 0; i < _renderers.Length; i++)
            {
                var originals = _renderers[i].sharedMaterials;
                _originalMaterials[i] = originals;
                _dissolveMaterials[i] = new Material[originals.Length];
                for (var j = 0; j < originals.Length; j++)
                {
                    var original = originals[j];
                    if (original == null)
                    {
                        continue;
                    }

                    if (!cache.TryGetValue(original, out var dissolve))
                    {
                        dissolve = CreateDissolveMaterial(original);
                        cache[original] = dissolve;
                        _createdMaterials.Add(dissolve);
                    }

                    _dissolveMaterials[i][j] = dissolve;
                }
            }
        }

        private Material CreateDissolveMaterial(Material original)
        {
            var m = new Material(dissolveTemplate) { name = original.name + "_Dissolve" };
            if (original.HasProperty("_BaseMap"))
            {
                m.SetTexture("_BaseMap", original.GetTexture("_BaseMap"));
                m.SetTextureScale("_BaseMap", original.GetTextureScale("_BaseMap"));
                m.SetTextureOffset("_BaseMap", original.GetTextureOffset("_BaseMap"));
            }

            if (original.HasProperty("_BaseColor"))
            {
                m.SetColor("_BaseColor", original.GetColor("_BaseColor"));
            }

            // 原本是不透明、沒開 alpha 裁切、雙面（Cull Off）
            m.SetFloat("_Cutoff", 0f);
            m.SetFloat("_Cull", 0f);
            m.SetFloat("_RadialWeight", 0f);
            if (holesNoiseTexture != null)
            {
                m.SetTexture("_NoiseTex", holesNoiseTexture);
            }

            m.SetFloat("_NoiseScale", holesNoiseTexture != null ? _config.holesNoiseTextureScale : _config.holesNoiseScale);
            m.SetFloat("_EdgeWidth", _config.holesEdgeWidth);
            m.SetColor("_EdgeColor", _config.holesEdgeColor);
            m.SetFloat("_Reveal", 1f);
            m.SetFloat("_LightingAmount", _config.lightingAmount);
            m.SetFloat("_WaveAmplitude", _config.waveAmplitude);
            m.SetFloat("_WaveFrequency", _config.waveFrequency);
            m.SetFloat("_WaveSpeed", _config.waveSpeed);
            return m;
        }
    }
}
