using System;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class OrganicWaveDriverConfig
    {
        // 美術的蠕動動畫只有一段（約 17.5 秒、不循環）：播完時如果還有聲音，就交叉淡化接回開頭繼續播。
        // 淡化幾秒（0 = 直接跳回開頭，可能看得到接縫）
        public float loopCrossfadeSeconds = 0.5f;
    }

    /// <summary>
    /// 有機空間的蠕動動畫：空間顯示中、而且任一內容模組有聲音在播時播放，沒有聲音時暫停，
    /// 空間收起來後下次顯示從頭播（盤點確認；之後改用 FFT 驅動時換掉這支）。
    /// 聲音來源是實作 <see cref="IContentSound"/> 的內容模組（SCENE1、CUE2 混合段…）。
    /// 動畫本身不循環，播完而聲音還在時接回開頭（使用者回報：一開始有動，後面就停住、像貼在螢幕上）。
    /// </summary>
    public sealed class OrganicWaveDriver : MonoBehaviour
    {
        public const string ConfigFileName = "organic_wave_driver_config.json";

        [SerializeField] private Cue0Warmup organicSpaceOwner;

        [Tooltip("會播聲音的內容模組（實作 IContentSound）。")]
        [SerializeField] private MonoBehaviour[] soundSources;

        private OrganicWaveDriverConfig _config;
        private Animator _animator;
        private bool _started;

        private void Start()
        {
            _config = ContentConfigLoader.Load<OrganicWaveDriverConfig>(ConfigFileName);
        }

        private void Update()
        {
            var wave = organicSpaceOwner != null ? organicSpaceOwner.OrganicWave : null;
            if (wave == null)
            {
                return;
            }

            if (!organicSpaceOwner.OrganicSpaceVisible)
            {
                // 空間收起來時物件已停用，不能呼叫播放方法；下次顯示時從頭播
                _started = false;
                return;
            }

            var soundPlaying = false;
            foreach (var source in soundSources)
            {
                if (source is IContentSound sound && sound.IsSoundPlaying)
                {
                    soundPlaying = true;
                    break;
                }
            }

            if (soundPlaying)
            {
                if (!_started)
                {
                    wave.PlayFromStart();
                    _started = true;
                }
                else if (wave.IsPaused)
                {
                    wave.Resume();
                }
                else
                {
                    LoopIfFinished(wave);
                }
            }
            else if (_started && !wave.IsPaused)
            {
                wave.Pause();
            }
        }

        private void LoopIfFinished(global::OrganicWave.OrganicWaveController wave)
        {
            if (_animator == null)
            {
                _animator = wave.GetComponent<Animator>();
            }

            if (_animator == null || _animator.IsInTransition(0))
            {
                return;
            }

            var state = _animator.GetCurrentAnimatorStateInfo(0);
            if (state.normalizedTime < 1f)
            {
                return;
            }

            if (_config.loopCrossfadeSeconds > 0f)
            {
                _animator.CrossFadeInFixedTime(state.fullPathHash, _config.loopCrossfadeSeconds, 0, 0f);
            }
            else
            {
                wave.PlayFromStart();
            }
        }
    }
}
