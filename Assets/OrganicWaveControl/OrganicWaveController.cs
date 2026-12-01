using UnityEngine;

namespace OrganicWave
{
    /// <summary>Controls only this object's Animator. Public methods also work with UnityEvents.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    [AddComponentMenu("Organic Wave/Organic Wave Controller")]
    public sealed class OrganicWaveController : MonoBehaviour
    {
        [SerializeField, Tooltip("Start automatically; otherwise hold the first frame until PlayFromStart or Resume.")]
        private bool playOnAwake;

        [SerializeField, Tooltip("Full Animator state path, including its layer name.")]
        private string stateName = "Base Layer.OrganicWave_Export";

        [SerializeField, Min(0)] private int layerIndex;
        [SerializeField, Min(0), Tooltip("1 = normal, 0.5 = half speed, 2 = double speed, 0 = hold.")]
        private float playbackSpeed = 1f;

        private Animator targetAnimator;
        private int stateHash;
        private bool initialized;
        private bool paused = true;

        /// <summary>Requested speed, retained while paused. A speed of zero holds the pose.</summary>
        public float PlaybackSpeed => playbackSpeed;
        /// <summary>Explicit pause/stop flag. Speed zero is a separate hold condition.</summary>
        public bool IsPaused => paused;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnValidate()
        {
            if (!IsValidSpeed(playbackSpeed)) playbackSpeed = 1f;
            layerIndex = Mathf.Max(0, layerIndex);
        }

        private static bool IsValidSpeed(float value)
        {
            return value >= 0f && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private bool EnsureInitialized()
        {
            if (targetAnimator == null) targetAnimator = GetComponent<Animator>();
            if (!isActiveAndEnabled || targetAnimator == null || !targetAnimator.isActiveAndEnabled)
            {
                Debug.LogWarning("OrganicWave: enable the object, controller and Animator before calling playback methods.", this);
                return false;
            }
            if (targetAnimator.runtimeAnimatorController == null)
            {
                Debug.LogError("OrganicWave: assign an Animator Controller to this object's Animator.", this);
                return false;
            }
            int requestedHash = Animator.StringToHash(stateName ?? string.Empty);
            if (layerIndex >= targetAnimator.layerCount || string.IsNullOrWhiteSpace(stateName)
                || !targetAnimator.HasState(layerIndex, requestedHash))
            {
                Debug.LogError("OrganicWave: Animator state not found: " + stateName + ". Check State Name and Layer Index.", this);
                return false;
            }
            stateHash = requestedHash;
            if (initialized) return true;

            if (!IsValidSpeed(playbackSpeed)) playbackSpeed = 1f;
            initialized = true;
            paused = !playOnAwake;
            targetAnimator.speed = 0f;
            targetAnimator.Play(stateHash, layerIndex, 0f);
            targetAnimator.Update(0f);
            ApplySpeed();
            return true;
        }

        private void ApplySpeed()
        {
            targetAnimator.speed = paused ? 0f : playbackSpeed;
        }

        /// <summary>Restart at the beginning using the requested speed.</summary>
        public void PlayFromStart()
        {
            if (!EnsureInitialized()) return;
            paused = false;
            targetAnimator.Play(stateHash, layerIndex, 0f);
            targetAnimator.Update(0f);
            ApplySpeed();
        }

        /// <summary>Freeze the current pose without losing the requested speed.</summary>
        public void Pause()
        {
            if (!EnsureInitialized()) return;
            paused = true;
            ApplySpeed();
        }

        /// <summary>Continue at the current position. After completion use PlayFromStart to replay.</summary>
        public void Resume()
        {
            if (!EnsureInitialized()) return;
            paused = false;
            ApplySpeed();
        }

        /// <summary>Return immediately to the first frame and remain paused.</summary>
        public void Stop()
        {
            if (!EnsureInitialized()) return;
            paused = true;
            ApplySpeed();
            targetAnimator.Play(stateHash, layerIndex, 0f);
            targetAnimator.Update(0f);
        }

        /// <summary>Change speed without changing the explicit pause state. Rejects negative/non-finite values.</summary>
        public void SetSpeed(float multiplier)
        {
            if (!IsValidSpeed(multiplier))
            {
                Debug.LogWarning("OrganicWave: speed must be finite and at least zero.", this);
                return;
            }
            if (!EnsureInitialized()) return;
            playbackSpeed = multiplier;
            ApplySpeed();
        }
    }
}
