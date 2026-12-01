using UnityEngine;

namespace TextCocoon1109
{
    [DisallowMultipleComponent]
    public sealed class CocoonPlayback : MonoBehaviour
    {
        [SerializeField] private bool playOnAwake = true;
        [SerializeField, Min(0)] private float playbackSpeed = 1f;
        private Animator[] animators;
        private bool initialized;
        private bool paused;
        private static readonly int State = Animator.StringToHash("Base Layer.CocoonGrowth");
        public bool IsPaused => paused;
        public float PlaybackSpeed => playbackSpeed;
        public float Progress => animators == null || animators.Length==0 ? 0f : Mathf.Clamp01(animators[0].GetCurrentAnimatorStateInfo(0).normalizedTime);

        private void Awake() { Initialize(); }
        private bool Initialize()
        {
            if (initialized) return true;
            animators = GetComponentsInChildren<Animator>(true);
            if (animators.Length==0)
            {
                Debug.LogError("CocoonPlayback requires the supplied animation groups.", this);
                return false;
            }
            foreach(var animator in animators)
            if (animator.runtimeAnimatorController == null || !animator.HasState(0, State))
            {
                Debug.LogError("CocoonPlayback requires the supplied CocoonGrowth Animator Controller.", this);
                return false;
            }
            initialized = true;
            paused = !playOnAwake;
            foreach(var animator in animators){animator.Play(State, 0, 0f);animator.Update(0f);}
            ApplySpeed();
            return true;
        }
        private void ApplySpeed() { foreach(var animator in animators)animator.speed = paused ? 0f : playbackSpeed; }
        public void PlayFromStart()
        {
            if (!Initialize()) return;
            paused = false;
            foreach(var animator in animators){animator.Play(State, 0, 0f);animator.Update(0f);}
            ApplySpeed();
        }
        public void Pause() { if (!Initialize()) return; paused = true; ApplySpeed(); }
        public void Resume() { if (!Initialize()) return; paused = false; ApplySpeed(); }
        public void Stop() { if (!Initialize()) return; paused = true; SeekNormalized(0f); ApplySpeed(); }
        public void SetSpeed(float multiplier)
        {
            if (float.IsNaN(multiplier) || float.IsInfinity(multiplier) || multiplier < 0f) return;
            if (!Initialize()) return;
            playbackSpeed = multiplier;
            ApplySpeed();
        }
        public void SeekNormalized(float progress)
        {
            if (float.IsNaN(progress) || float.IsInfinity(progress) || !Initialize()) return;
            foreach(var animator in animators){animator.Play(State, 0, Mathf.Clamp01(progress));animator.Update(0f);}
        }
        private void OnValidate()
        {
            if (float.IsNaN(playbackSpeed) || float.IsInfinity(playbackSpeed) || playbackSpeed < 0) playbackSpeed = 1f;
        }
    }
}

