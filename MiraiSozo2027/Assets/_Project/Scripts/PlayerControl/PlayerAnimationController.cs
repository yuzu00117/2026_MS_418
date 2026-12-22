using Aura.Kinesis;
using Aura.Wave;
using UnityEngine;

namespace Aura.PlayerControl
{
    /// <summary>
    /// プレイヤーの移動・ジャンプ・波攻撃・フォノンキネシスの状態を監視し、
    /// 子モデルの Animator（AC_Player）のパラメータへ同期するコンポーネント。
    /// </summary>
    public class PlayerAnimationController : MonoBehaviour
    {
        private const float DefaultSpeedDampTime = 0.1f;
        private const int InactiveKinesisStateValue = 0;

        private static readonly int AnimParamSpeed = Animator.StringToHash("Speed");
        private static readonly int AnimParamVerticalVelocity = Animator.StringToHash("VerticalVelocity");
        private static readonly int AnimParamIsGrounded = Animator.StringToHash("IsGrounded");
        private static readonly int AnimParamJump = Animator.StringToHash("Jump");
        private static readonly int AnimParamIsAttacking = Animator.StringToHash("IsAttacking");
        private static readonly int AnimParamKinesisState = Animator.StringToHash("KinesisState");

        [Header("Animation Settings")]
        [Tooltip("Speed パラメータ変化のスムージング時間（秒）")]
        [SerializeField, Min(0f)] private float _speedDampTime = DefaultSpeedDampTime;

        [Header("References (未設定時は自動取得)")]
        [SerializeField] private Animator _animator;
        [SerializeField] private PlayerController _playerController;
        [SerializeField] private Rigidbody _rb;
        [SerializeField] private GroundChecker _groundChecker;
        [SerializeField] private WaveEmitter _waveEmitter;
        [SerializeField] private Phononkinesis _phononkinesis;
        [SerializeField] private NewPhononkinesis _newPhononkinesis;

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            if (_playerController != null)
            {
                _playerController.OnJumpStarted += HandleJumpStarted;
            }
        }

        private void OnDisable()
        {
            if (_playerController != null)
            {
                _playerController.OnJumpStarted -= HandleJumpStarted;
            }
        }

        private void LateUpdate()
        {
            if (!CanUpdateAnimator())
            {
                return;
            }

            float normalizedSpeed = _playerController != null ? _playerController.NormalizedMoveSpeed : 0f;
            _animator.SetFloat(AnimParamSpeed, normalizedSpeed, _speedDampTime, Time.deltaTime);

            float verticalVelocity = _rb != null ? _rb.linearVelocity.y : 0f;
            _animator.SetFloat(AnimParamVerticalVelocity, verticalVelocity);

            _animator.SetBool(AnimParamIsGrounded, ResolveIsGrounded());

            bool isAttacking = _waveEmitter != null && _waveEmitter.IsFiring;
            _animator.SetBool(AnimParamIsAttacking, isAttacking);

            int kinesisState = _phononkinesis != null
                ? (int)_phononkinesis.CurrentState
                : InactiveKinesisStateValue;
            // 新版は掴んでいる間だけ、旧版と同じ「保持中」の動きにする
            if (_newPhononkinesis != null && _newPhononkinesis.IsHolding)
            {
                kinesisState = (int)Phononkinesis.State.Holding;
            }
            _animator.SetInteger(AnimParamKinesisState, kinesisState);
        }

        private void ResolveReferences()
        {
            if (_animator == null) _animator = GetComponentInChildren<Animator>();
            if (_playerController == null) _playerController = GetComponent<PlayerController>();
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            if (_groundChecker == null) _groundChecker = GetComponentInChildren<GroundChecker>();
            if (_waveEmitter == null) _waveEmitter = GetComponent<WaveEmitter>();
            if (_phononkinesis == null) _phononkinesis = GetComponent<Phononkinesis>();
            if (_newPhononkinesis == null) _newPhononkinesis = GetComponent<NewPhononkinesis>();

            if (_animator == null)
            {
                Debug.LogWarning($"[PlayerAnimationController] Animator が見つかりません: {name}", this);
            }
        }

        private bool CanUpdateAnimator()
        {
            return _animator != null && _animator.isActiveAndEnabled;
        }

        private bool ResolveIsGrounded()
        {
            if (_groundChecker != null)
            {
                return _groundChecker.IsGrounded;
            }

            return _playerController != null && _playerController.IsGrounded;
        }

        private void HandleJumpStarted()
        {
            if (!CanUpdateAnimator())
            {
                return;
            }

            _animator.SetTrigger(AnimParamJump);
        }
    }
}
