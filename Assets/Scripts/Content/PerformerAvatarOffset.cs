using System;
using NTT.Body;
using NTT.Network;
using UnityEngine;

namespace NTT.Content
{
    [Serializable]
    public class PerformerAvatarOffsetConfig
    {
        // 表演者的分身往表演者身體面向的前方偏移幾公尺（使用者指示 2026-11-14：先不偏移，原本 1m → 0.5m → 0；體驗者的分身維持在本人身上）
        public float forwardOffsetMeters = 0f;

        // 這些 CUE 才偏移（CUE4→5 分身顯現之後；SCENE1 的波形 avatar 不偏移，聲音綁在表演者本人身上）
        public int[] offsetCues = { 4, 5, 6, 7, 8 };

        // 面向方向的平滑（每秒往最新方向靠多少；0 = 不平滑），避免表演者轉身時分身瞬間甩過去
        public float directionSmoothing = 4f;
    }

    /// <summary>
    /// 表演者分身的前方偏移（兩台頭盔一致：表演者頭盔上是自己的身體、體驗者頭盔上是對方的身體）。
    /// Movement SDK 在 LateUpdate 寫入骨架姿勢，這支在它之後（晚執行）把骨架根節點往前移。
    /// 根節點若沒被 SDK 重寫（依關節對應設定），先扣掉上一幀加的偏移再加新的，不會累加。
    /// 方向取骨盆的水平面向（不用頭，避免轉頭看東西時分身跟著甩）。
    /// </summary>
    [DefaultExecutionOrder(10001)]
    public sealed class PerformerAvatarOffset : MonoBehaviour
    {
        public const string ConfigFileName = "performer_avatar_offset_config.json";

        [SerializeField] private NetworkClient networkClient;
        [SerializeField] private CueClock cueClock;
        [SerializeField] private BodyTrackingSync bodySync;

        /// <summary>這一幀實際套用的偏移（世界座標）。</summary>
        public Vector3 CurrentOffset { get; private set; }

        /// <summary>目前套用偏移的角色（表演者的身體）。</summary>
        public GameObject Character => _character;

        private PerformerAvatarOffsetConfig _config;
        private GameObject _character;
        private Transform _hips;
        private Transform _rootJoint;
        private Vector3 _direction;
        private bool _applied;
        private Vector3 _appliedLocalPosition;
        private Vector3 _appliedLocalOffset;

        private void Start()
        {
            _config = ContentConfigLoader.Load<PerformerAvatarOffsetConfig>(ConfigFileName);
        }

        private void LateUpdate()
        {
            CurrentOffset = Vector3.zero;
            UndoPreviousIfNotRewritten();
            if (!networkClient.HasStarted || bodySync == null || !cueClock.HasCue ||
                Array.IndexOf(_config.offsetCues, cueClock.CurrentCue) < 0)
            {
                _direction = Vector3.zero;
                return;
            }

            // 表演者的身體：表演者頭盔上是「自己」，體驗者頭盔上是「對方」
            var character = networkClient.LocalRole == Role.Performer ? bodySync.LocalCharacter : bodySync.RemoteCharacter;
            if (character == null)
            {
                return;
            }

            if (character != _character)
            {
                _applied = false;
                _character = character;
                _hips = null;
                foreach (var t in character.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.EndsWith("Hips", StringComparison.Ordinal))
                    {
                        _hips = t;
                        break;
                    }
                }

                // 骨架根節點（重定向設定的 root joint）＝骨盆的上一層
                _rootJoint = _hips != null ? _hips.parent : null;
            }

            if (_hips == null || _rootJoint == null)
            {
                return;
            }

            var facing = Vector3.ProjectOnPlane(_hips.forward, Vector3.up);
            if (facing.sqrMagnitude < 1e-4f)
            {
                return;
            }

            facing.Normalize();
            _direction = _direction == Vector3.zero || _config.directionSmoothing <= 0f
                ? facing
                : Vector3.Slerp(_direction, facing, 1f - Mathf.Exp(-_config.directionSmoothing * Time.deltaTime)).normalized;

            CurrentOffset = _direction * _config.forwardOffsetMeters;
            _appliedLocalOffset = _rootJoint.parent != null ? _rootJoint.parent.InverseTransformVector(CurrentOffset) : CurrentOffset;
            _rootJoint.localPosition += _appliedLocalOffset;
            _appliedLocalPosition = _rootJoint.localPosition;
            _applied = true;
        }

        /// <summary>SDK 這一幀沒有重寫根節點（還停在上一幀加過偏移的位置）時，先把上一幀的偏移扣掉。</summary>
        private void UndoPreviousIfNotRewritten()
        {
            if (!_applied || _rootJoint == null)
            {
                _applied = false;
                return;
            }

            if ((_rootJoint.localPosition - _appliedLocalPosition).sqrMagnitude < 1e-10f)
            {
                _rootJoint.localPosition -= _appliedLocalOffset;
            }

            _applied = false;
        }
    }
}
