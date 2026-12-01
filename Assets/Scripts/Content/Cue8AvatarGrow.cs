using System;
using NTT.Body;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class Cue8AvatarGrowConfig
    {
        // 使用者指示 2026-11-23：CUE7 合掌進 CUE8 後，表演者分身先慢慢變大到撐滿空間，之後才接原本的溶解
        // （繭、分身、雙手連線溶解 → 黑 → 真實空間浮現 → credit 全部往後延 growSeconds 秒）。
        public int cue = 8;
        public float growStartSeconds = 0f;
        public float growSeconds = 10f;

        // 放大到幾倍（以腳下為中心）：分身約 1.7m 高，15 倍 ≈ 25m，遠超過繭（直徑約 4.9m），整個視野都是分身
        public float targetScale = 15f;

        // 放大曲線：0 = 線性倍率，1 = 等比（每秒放大同樣比例，越後面長得越快、看起來比較平均）
        public float exponentialAmount = 1f;
    }

    /// <summary>CUE8 的時間表：其他內容（繭／分身溶解、Passthrough、雙手連線）在 CUE8 要往後延多久。</summary>
    public static class Cue8Timing
    {
        private static Cue8AvatarGrowConfig _config;

        public static Cue8AvatarGrowConfig Config =>
            _config ??= ContentConfigLoader.Load<Cue8AvatarGrowConfig>(Cue8AvatarGrow.ConfigFileName);

        /// <summary>在這個 CUE 原本從第 0 秒開始的東西要延後幾秒（只有 CUE8 有延後）。</summary>
        public static float DelayFor(int cue) => cue == Config.cue ? Mathf.Max(0f, Config.growStartSeconds + Config.growSeconds) : 0f;
    }

    /// <summary>
    /// CUE8 開頭表演者分身放大（兩台頭盔一致）。Movement SDK 每幀寫骨頭的相對位置／旋轉、不寫骨架根節點的縮放，
    /// 所以在它之後（PerformerAvatarOffset、AvatarReveal 之後）把根節點（骨盆上一層）放大，
    /// 再把根節點移回來讓「骨盆正下方的地板點」不動（根節點不一定在腳下）。根節點沒被 SDK 重寫時先扣掉上一幀的位移，不會累加。
    /// </summary>
    [DefaultExecutionOrder(10003)]
    public sealed class Cue8AvatarGrow : MonoBehaviour
    {
        public const string ConfigFileName = "cue8_grow_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private BodyTrackingSync bodySync;

        /// <summary>目前的放大倍率（1 = 原大）。</summary>
        public float CurrentScale { get; private set; } = 1f;

        private Cue8AvatarGrowConfig _config;
        private GameObject _character;
        private Transform _hips;
        private Transform _rootJoint;
        private Vector3 _baseScale = Vector3.one;
        private bool _scaled;
        private bool _moved;
        private Vector3 _appliedLocalPosition;
        private Vector3 _appliedLocalDelta;

        private void Start()
        {
            _config = Cue8Timing.Config;
        }

        private void LateUpdate()
        {
            UndoPreviousMoveIfNotRewritten();
            var active = _config != null && networkClient.HasStarted && bodySync != null && cueClock.HasCue &&
                         cueClock.CurrentCue == _config.cue;
            if (!active)
            {
                Restore();
                return;
            }

            var character = networkClient.LocalRole == Role.Performer ? bodySync.LocalCharacter : bodySync.RemoteCharacter;
            if (character != _character)
            {
                Restore();
                _character = character;
                FindJoints();
            }

            if (_hips == null || _rootJoint == null)
            {
                return;
            }

            var p = cueClock.Progress(_config.growStartSeconds, _config.growSeconds);
            p = p * p * (3f - 2f * p);
            var target = Mathf.Max(0.01f, _config.targetScale);
            var linear = Mathf.Lerp(1f, target, p);
            var exponential = Mathf.Pow(target, p);
            var s = Mathf.Lerp(linear, exponential, Mathf.Clamp01(_config.exponentialAmount));
            CurrentScale = s;

            if (!_scaled)
            {
                _baseScale = _rootJoint.localScale;
            }
            else
            {
                // 先還原成原大再量骨盆：縮放會留到下一幀（SDK 不寫根節點縮放），不還原的話量到的是「放大過的骨盆」，
                // 放大中心每幀往外跑，表演者離追蹤原點越遠偏越多（2026-11-24 真機：放大時整個人往旁邊偏）
                _rootJoint.localScale = _baseScale;
            }

            // 骨盆正下方的地板點（根節點的高度當地板）在放大前後不動
            var root = _rootJoint.position;
            var pivot = new Vector3(_hips.position.x, root.y, _hips.position.z);
            _rootJoint.localScale = _baseScale * s;
            _scaled = true;
            var worldDelta = (1f - s) * (pivot - root);
            _appliedLocalDelta = _rootJoint.parent != null ? _rootJoint.parent.InverseTransformVector(worldDelta) : worldDelta;
            _rootJoint.localPosition += _appliedLocalDelta;
            _appliedLocalPosition = _rootJoint.localPosition;
            _moved = true;
        }

        private void FindJoints()
        {
            _hips = null;
            _rootJoint = null;
            if (_character == null)
            {
                return;
            }

            foreach (var t in _character.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.EndsWith("Hips", StringComparison.Ordinal))
                {
                    _hips = t;
                    break;
                }
            }

            _rootJoint = _hips != null ? _hips.parent : null;
        }

        /// <summary>SDK 這一幀沒有重寫根節點位置（還停在上一幀移過的地方）時，先把上一幀的位移扣掉。</summary>
        private void UndoPreviousMoveIfNotRewritten()
        {
            if (_moved && _rootJoint != null && (_rootJoint.localPosition - _appliedLocalPosition).sqrMagnitude < 1e-10f)
            {
                _rootJoint.localPosition -= _appliedLocalDelta;
            }

            _moved = false;
        }

        private void Restore()
        {
            CurrentScale = 1f;
            if (_scaled && _rootJoint != null)
            {
                _rootJoint.localScale = _baseScale;
            }

            _scaled = false;
        }
    }
}
