using UnityEngine;
using UnityEngine.AI;

namespace Aura.EnemyAI
{
    /// <summary>
    /// 敵の移動速度とAIステート・攻撃遷移時間を監視し、
    /// 子モデルの Animator（AC_Enemy_01 等）のパラメータへ同期するコンポーネント。
    /// </summary>
    public class EnemyAnimationController : MonoBehaviour
    {
        private const float DefaultSpeedDampTime = 0.1f;
        private const float DefaultFallbackMaxMoveSpeed = 4.5f;
        private const float DefaultAttackClipLength = 2.1333334f;
        private const float DefaultAttackSpeedMultiplier = 1f;
        private const float MinValidDuration = 0.05f;
        private const float MinAttackSpeedMultiplier = 0.25f;
        private const float MaxAttackSpeedMultiplier = 5f;

        private static readonly int AnimParamSpeed = Animator.StringToHash("Speed");
        private static readonly int AnimParamIsAttacking = Animator.StringToHash("IsAttacking");
        private static readonly int AnimParamAttack = Animator.StringToHash("Attack");
        private static readonly int AnimParamAttackSpeed = Animator.StringToHash("AttackSpeed");

        [Header("Locomotion Animation")]
        [Tooltip("Speed パラメータ変化のスムージング時間（秒）")]
        [SerializeField, Min(0f)] private float _speedDampTime = DefaultSpeedDampTime;

        [Tooltip("EnemyAIController 未設定時に使用する正規化用の最大移動速度（m/s）")]
        [SerializeField, Min(0.1f)] private float _fallbackMaxMoveSpeed = DefaultFallbackMaxMoveSpeed;

        [Header("Attack Animation Sync")]
        [Tooltip("攻撃モーション長を自動取得するためのクリップ参照（未設定時は _fallbackAttackClipLength を使用）")]
        [SerializeField] private AnimationClip _attackClip;

        [Tooltip("_attackClip 未設定時に使用する攻撃モーションの基準長（秒）")]
        [SerializeField, Min(0.05f)] private float _fallbackAttackClipLength = DefaultAttackClipLength;

        [Tooltip("攻撃の遷移時間（TotalAttackDuration）に合わせて AttackSpeed 倍率を自動計算するか")]
        [SerializeField] private bool _isAutoAttackSpeedSyncEnabled = true;

        [Header("References (未設定時は自動取得)")]
        [SerializeField] private Animator _animator;
        [SerializeField] private EnemyAIController _aiController;
        [SerializeField] private EnemyMover _mover;
        [SerializeField] private EnemyAttackBase _attack;

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            if (_aiController != null)
            {
                _aiController.OnStateChanged += HandleStateChanged;
            }
        }

        private void OnDisable()
        {
            if (_aiController != null)
            {
                _aiController.OnStateChanged -= HandleStateChanged;
            }
        }

        private void LateUpdate()
        {
            if (!CanUpdateAnimator())
            {
                return;
            }

            float normalizedSpeed = ComputeNormalizedMoveSpeed();
            _animator.SetFloat(AnimParamSpeed, normalizedSpeed, _speedDampTime, Time.deltaTime);

            bool isAttacking = ResolveIsAttacking();
            _animator.SetBool(AnimParamIsAttacking, isAttacking);
            _animator.SetFloat(AnimParamAttackSpeed, ComputeAttackSpeedMultiplier());
        }

        private void ResolveReferences()
        {
            if (_animator == null) _animator = GetComponentInChildren<Animator>();
            if (_aiController == null) _aiController = GetComponent<EnemyAIController>();
            if (_mover == null) _mover = GetComponent<EnemyMover>();
            if (_attack == null) _attack = GetComponent<EnemyAttackBase>();

            if (_animator == null)
            {
                Debug.LogWarning($"[EnemyAnimationController] Animator が見つかりません: {name}", this);
            }
        }

        private bool CanUpdateAnimator()
        {
            return _animator != null && _animator.isActiveAndEnabled;
        }

        private float ComputeNormalizedMoveSpeed()
        {
            NavMeshAgent agent = _mover != null ? _mover.Agent : null;
            if (agent == null || !agent.enabled)
            {
                return 0f;
            }

            Vector3 velocity = agent.velocity;
            velocity.y = 0f;

            float maxSpeed = (_aiController != null && _aiController.ChaseSpeed > 0f)
                ? _aiController.ChaseSpeed
                : _fallbackMaxMoveSpeed;

            return Mathf.Clamp01(velocity.magnitude / maxSpeed);
        }

        private bool ResolveIsAttacking()
        {
            if (_attack != null)
            {
                return _attack.IsAttacking;
            }

            return _aiController != null && _aiController.CurrentStateId == EnemyStateId.Attack;
        }

        private float ComputeAttackSpeedMultiplier()
        {
            if (!_isAutoAttackSpeedSyncEnabled || _attack == null)
            {
                return DefaultAttackSpeedMultiplier;
            }

            float targetDuration = _attack.TotalAttackDuration;
            if (targetDuration < MinValidDuration)
            {
                return DefaultAttackSpeedMultiplier;
            }

            float clipLength = _attackClip != null ? _attackClip.length : _fallbackAttackClipLength;
            if (clipLength < MinValidDuration)
            {
                return DefaultAttackSpeedMultiplier;
            }

            return Mathf.Clamp(clipLength / targetDuration, MinAttackSpeedMultiplier, MaxAttackSpeedMultiplier);
        }

        private void HandleStateChanged(EnemyStateId previous, EnemyStateId current)
        {
            if (!CanUpdateAnimator())
            {
                return;
            }

            if (current == EnemyStateId.Attack)
            {
                _animator.SetFloat(AnimParamAttackSpeed, ComputeAttackSpeedMultiplier());
                _animator.ResetTrigger(AnimParamAttack);
                _animator.SetTrigger(AnimParamAttack);
            }
            else if (previous == EnemyStateId.Attack)
            {
                _animator.ResetTrigger(AnimParamAttack);
            }
        }
    }
}
